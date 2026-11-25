using System.Collections;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Networking;
using UnityEngine.XR.Hands;

namespace Storypinner
{
    // the card ring around the player
    // - clap: cards fly out of your hands and make 3 rings (near, middle, far) that spin slowly
    // - clap again: they fly back and fade out (cards you pulled out stay where you left them)
    // - the ring is like a page: when a card goes behind you it gets the next image,
    //   if you spin the ring backwards the old ones come back
    // - point + pinch grabs a card, pinch near a card edge grabs it directly (and you can rotate it)
    // - pull your hand back to bring a card closer, let go after holding it a bit and it floats there
    // - flick (rub thumb and index, then flick) throws a card away and a new one takes its place
    // - make a fist right after a flick (within 3 s) and the flicked card comes back in front of you
    // - pinch on empty space and move your hand to spin the ring yourself
    // - floating cards are saved to disk and come back next time
    // keyboard in the editor: C = clap, S = switch source, F = flick the card in front, U = undo the flick
    public class CardBurst : MonoBehaviour
    {
        [Header("Soft Shape")]
        // tried in order at start, the first one that answers is used:
        // pc (or quest on a cable with adb reverse tcp:3456 tcp:3456), then the pc over tailscale (quest anywhere)
        public string[] servers = { "http://127.0.0.1:3456", "https://ayleth.taile86a3c.ts.net" };
        [System.NonSerialized] public string server = "http://127.0.0.1:3456";
        public int count = 60;               // how many images to ask for
        public int imageSize = 1536;         // longest side of library images (pixels)
        public int minCards = 30;            // library ring always has this many cards (images repeat)
        public int ringSize = 36;            // pinterest ring has at most this many cards
        public string source = "pinterest";  // pinterest or local

        [Header("Cards")]
        public Material cardMaterial;        // Storypinner/Card
        public Material labelMaterial;       // Storypinner/Overlay, for the title text
        public CardDetails details;          // info panels next to a tapped card
        public float cardHeight = 0.35f;
        public float[] rings = { 1.1f, 1.7f, 2.5f };   // near, middle, far
        public float spinSpeed = 6f;         // degrees per second
        public float flyTime = 1.4f;

        [Header("Hold")]
        public float pullGain = 3f;          // move your hand 10 cm closer and the card comes 30 cm closer
        public float minHoldDistance = 0.15f;
        public float nearGrab = 0.05f;       // pinch this close to a card edge grabs it without the ray
        public float tapDepth = 0.012f;      // fingertip this close to a card counts as a tap

        [Header("Clap")]
        public float touchDistance = 0.1f;   // palms closer than this = touching
        public float apartDistance = 0.25f;  // they had to be this far apart before
        public float clapTime = 0.5f;        // ...at most this long ago

        [Header("Flick")]
        public float rubDistance = 0.03f;    // thumb and index together
        public float openDistance = 0.05f;   // then apart
        public float flickSpeed = 0.8f;      // how fast thumb and index have to fly apart (m/s). moving the whole arm doesnt count
        public float aimAngle = 15f;         // how close to the ray a card has to be (degrees)
        public float maxRub = 0.75f;         // fingers held together longer than this = you were holding something, no flick
        public float viewAngle = 40f;        // hand has to be this close to where you look (the edges are tracked badly)
        public float steadyTime = 0.3f;      // ...and tracked well for this long before the rub

        [Header("Undo flick")]
        public float undoTime = 3f;          // a fist this soon after a flick brings the card back
        public float fistDistance = 0.06f;   // all four fingertips closer than this to the palm = fist
        public float fistHold = 0.25f;       // ...for this long

        [System.Serializable] public class CardInfo { public int id; public int w; public int h; public float aspect; public string title; public string image; public string pin; public string board; }
        [System.Serializable] class CardList { public CardInfo[] cards; public string bookmark; }

        class Card
        {
            public Transform t;
            public Material mat;
            public Collider col;
            public CardInfo info;
            // place in the ring
            public float angle, height, radius, sizeScale;
            public int slot, lap0;           // slot = first image index, lap0 = lap when the ring opened
            public int index = int.MinValue; // image index shown right now
            public bool waiting;             // no image yet (next page is loading)
            public bool needsFresh;          // was flicked, waits for a new image
            public bool free;                // pulled out of the ring, floats where you left it
            // animations
            public float appearAt = -10f, returnTime = -1f, thrownAt = -1f, glow;
            public Vector3 returnFrom, throwVel, baseScale;
            // holding
            public PinchRay.Hand holder, other, lastHolder;  // hand that moves it, second hand, last hand
            public float dist, reach, twoDist, grabbedAt = -10f, releasedAt = -10f;
            public Quaternion turn, nearTurn;
            public Vector3 localHit, nearOffset, twoScale;
            public bool near;                // grabbed with the fingers, not with the ray
            public Vector3 comeTo;           // brought back by undo: flies here (from returnFrom)
        }

        class FlickHand
        {
            public float rubSince = -1f, peak, goodSince = -1f;
            public float lastGap, lastGapAt = -1f;   // finger gap the last time the quest sent a new one
            public Vector3 lastTip, tipVel;
            public bool rubbing;
            public Card target;              // card you were pointing at when the rub started
        }

        readonly List<Card> cards = new List<Card>();
        readonly List<XRHandSubsystem> hands = new List<XRHandSubsystem>();
        readonly Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>();
        readonly FlickHand[] flick = { new FlickHand(), new FlickHand() };
        // undo: the last flicked card
        static readonly XRHandJointID[] FistTips = { XRHandJointID.IndexTip, XRHandJointID.MiddleTip, XRHandJointID.RingTip, XRHandJointID.LittleTip };
        readonly float[] fistSince = { -1f, -1f }, lastFist = { -10f, -10f };
        CardInfo undoInfo;
        Card undoCard;
        Vector3 undoPos, undoScale;
        float undoAt = -10f;
        readonly Card[] hovered = new Card[2];          // card each hand points at (0 left, 1 right)
        readonly float[] hoveredAt = { -10f, -10f };
        readonly bool[] tapped = new bool[2];

        // images
        readonly List<CardInfo> stack = new List<CardInfo>();   // all images we got, in order
        readonly HashSet<string> seen = new HashSet<string>();  // pins already shown, so we never get repeats
        string query, baseQuery, lastBase;   // query null = library
        string bookmark;                     // where the pinterest feed continues
        string pinsBoard;                    // board the "more like this" pins came from
        bool live, fetching;                 // live = pinterest feed, can ask for more
        int ringCount, maxShown = -1;        // cards in the ring, highest image index shown so far

        // ring state
        Camera cam;
        Transform trackingSpace;
        Light flash;
        TextMesh title;
        Material titleMat;
        Vector3 center;
        PinchRay.Hand spinner;               // hand spinning the ring
        float spin, spinFactor = 1f, spinVel, spinnerAngle, frontYaw;
        float shownAt = -10f, hiddenAt = -10f, lastApart = -10f, lastClap = -10f, lastSource = -10f;
        bool shown;

        public bool Shown => shown;

        // card shapes if the server is down (portrait, square, landscape)
        static readonly float[] FallbackAspects = { 0.67f, 0.75f, 1f, 0.56f, 1.33f, 0.8f, 0.5f, 1.5f };

        void OnEnable() => PinchRay.Moved += HoldAll;
        void OnDisable() => PinchRay.Moved -= HoldAll;

        void Start()
        {
            cam = Camera.main;
            var origin = FindAnyObjectByType<XROrigin>();
            trackingSpace = origin != null && origin.CameraFloorOffsetObject != null ? origin.CameraFloorOffsetObject.transform : null;

            flash = new GameObject("Clap Flash").AddComponent<Light>();
            flash.type = LightType.Point;
            flash.color = new Color(0.55f, 0.8f, 1f);
            flash.range = 4f;
            flash.intensity = 0f;
            flash.transform.SetParent(transform, false);

            MakeTitle();
            LoadFloating();
            StartCoroutine(Begin());
        }

        IEnumerator Begin()
        {
            yield return FindServer();
            yield return LoadCards(false);
        }

        // ---------- getting images from soft shape ----------

        // asks every address for /health, keeps the first one that answers
        IEnumerator FindServer()
        {
            foreach (var s in servers)
            {
                using (var req = UnityWebRequest.Get(s + "/api/storypinner/health"))
                {
                    req.timeout = 4;
                    yield return req.SendWebRequest();
                    if (req.result != UnityWebRequest.Result.Success) continue;
                    server = s;
                    Debug.Log("CardBurst: using " + s);
                    yield break;
                }
            }
            Debug.Log("CardBurst: no server answered, trying " + server);
        }

        IEnumerator LoadCards(bool showAfter)
        {
            stack.Clear();
            bookmark = "";
            maxShown = -1;
            // no query = the library (pinterest or local), with a query = pins of a pinterest board
            var path = query ?? $"/api/storypinner/cards?limit={count}&source={source}";
            live = query != null && query.Contains("/pinterest/");
            using (var req = UnityWebRequest.Get(server + path))
            {
                req.timeout = 90; // first call makes the jpegs on the server, can be slow
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                    Add(JsonUtility.FromJson<CardList>(req.downloadHandler.text));
                else
                    Debug.Log($"CardBurst: soft shape is not answering ({req.error}), using empty cards");
            }

            // library: always minCards (images repeat), pinterest: what we got, up to ringSize
            ringCount = live && stack.Count > 0 ? Mathf.Min(ringSize, stack.Count) : minCards;
            for (int i = 0; i < ringCount; i++)
            {
                var c = MakeCard(i, ringCount);
                c.slot = i;
                ShowIndex(c, i);
            }
            if (showAfter)
                Show(cam.transform.position + cam.transform.forward * 0.4f);
        }

        void Add(CardList list)
        {
            if (list == null) return;
            bookmark = list.bookmark ?? "";
            if (list.cards == null) return;
            foreach (var info in list.cards)
            {
                var key = string.IsNullOrEmpty(info.pin) ? "id" + info.id : info.pin;
                if (live && !seen.Add(key)) continue;
                if (live && !string.IsNullOrEmpty(pinsBoard)) info.board = pinsBoard;
                stack.Add(info);
            }
        }

        // ask for the next page of the pinterest feed (only one request at a time)
        void RequestMore()
        {
            if (live && !fetching && !string.IsNullOrEmpty(bookmark))
                StartCoroutine(FetchMore());
        }

        IEnumerator FetchMore()
        {
            fetching = true;
            using (var req = UnityWebRequest.Get(server + baseQuery + "&bookmark=" + UnityWebRequest.EscapeURL(bookmark)))
            {
                req.timeout = 60;
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                    Add(JsonUtility.FromJson<CardList>(req.downloadHandler.text));
                else
                    bookmark = ""; // failed, from now on we just loop what we have
            }
            fetching = false;
            // cards that were flicked and waited for a new image get one now
            foreach (var c in cards)
                if (c.needsFresh) Refill(c);
        }

        // image for an index. library loops around. pinterest: null means "not loaded yet, wait"
        CardInfo InfoAt(int i)
        {
            if (stack.Count == 0) return null;
            if (i >= stack.Count - ringCount / 2) RequestMore(); // load the next page early
            if (i >= 0 && i < stack.Count) return stack[i];
            if (live && !string.IsNullOrEmpty(bookmark) && i >= stack.Count) return null;
            return stack[Wrap(i)];
        }

        int Wrap(int i) => ((i % stack.Count) + stack.Count) % stack.Count;

        // put image number i on the card (or wait if it is not loaded yet)
        void ShowIndex(Card c, int i)
        {
            var info = InfoAt(i);
            if (info == null && live)
            {
                c.waiting = true;
                c.index = int.MinValue; // try again next frame
                return;
            }
            c.waiting = false;
            c.index = i;
            c.appearAt = Time.time;
            maxShown = Mathf.Max(maxShown, i);
            SetImage(c, info, i);
        }

        // flicked card: its place in the list gets a new image nobody has seen yet
        void Refill(Card c)
        {
            if (stack.Count == 0) return;
            int fresh = maxShown + 1;
            if (fresh < stack.Count && c.index != int.MinValue)
            {
                int place = Wrap(c.index);
                stack[place] = stack[fresh];
                stack.RemoveAt(fresh);
                c.needsFresh = false;
                ShowIndex(c, c.index);
            }
            else if (live && !string.IsNullOrEmpty(bookmark))
            {
                c.needsFresh = true; // wait for the next page
                c.waiting = true;
                RequestMore();
            }
            else
            {
                // nothing new left (or the library, where images repeat anyway): just move this card one image on
                c.needsFresh = false;
                if (c.index == int.MinValue) c.index = c.slot;
                c.slot++;
                ShowIndex(c, c.index + 1);
            }
        }

        void SetImage(Card c, CardInfo info, int i)
        {
            c.info = info;
            float aspect = info != null ? info.aspect : FallbackAspects[Mathf.Abs(i) % FallbackAspects.Length];
            aspect = Mathf.Clamp(aspect, 0.4f, 2.5f);
            c.baseScale = new Vector3(cardHeight * aspect, cardHeight, 1f) * c.sizeScale;
            c.t.localScale = c.baseScale;
            c.mat.SetTexture("_BaseMap", Texture2D.whiteTexture);
            if (info != null)
                StartCoroutine(LoadImage(c, info.image.StartsWith("http") ? info.image : server + info.image));
        }

        IEnumerator LoadImage(Card c, string url)
        {
            if (!textures.TryGetValue(url, out var tex))
            {
                // bigger images: library ones at 1536 (server max is 2048), pinterest at 1200 wide.
                // if pinterest has no 1200 version, try the 736 one
                string big = url.Replace("size=512", "size=" + imageSize).Replace("/236x/", "/1200x/").Replace("/474x/", "/1200x/").Replace("/736x/", "/1200x/");
                var req = UnityWebRequest.Get(big);
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success && big.Contains("/1200x/"))
                {
                    req.Dispose();
                    req = UnityWebRequest.Get(big.Replace("/1200x/", "/736x/"));
                    yield return req.SendWebRequest();
                }
                using (req)
                {
                    if (req.result != UnityWebRequest.Result.Success)
                        yield break;
                    // with mipmaps + trilinear + aniso, otherwise a big image on a small card
                    // shimmers and looks grainy on the quest (GetTexture makes no mipmaps)
                    tex = new Texture2D(2, 2, TextureFormat.RGBA32, true);
                    if (!tex.LoadImage(req.downloadHandler.data))
                    {
                        Destroy(tex);
                        yield break;
                    }
                    tex.wrapMode = TextureWrapMode.Clamp;
                    tex.filterMode = FilterMode.Trilinear;
                    tex.anisoLevel = 8;
                    if (textures.Count >= 90) DropUnused(); // ~8 MB each, the quest only has so much memory
                    textures[url] = tex;
                }
            }
            if (c.mat != null)
                c.mat.SetTexture("_BaseMap", tex);
        }

        // forget the images no card shows right now
        void DropUnused()
        {
            var used = new HashSet<Texture>();
            foreach (var c in cards)
                if (c.mat != null) used.Add(c.mat.GetTexture("_BaseMap"));
            foreach (var key in new List<string>(textures.Keys))
                if (!used.Contains(textures[key]))
                {
                    Destroy(textures[key]);
                    textures.Remove(key);
                }
        }

        Card MakeCard(int i, int n)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "Card " + i;
            go.transform.SetParent(transform, false);
            Destroy(go.GetComponent<Collider>());
            var box = go.AddComponent<BoxCollider>();
            box.size = new Vector3(1f, 1f, 0.05f);

            var c = new Card { t = go.transform, col = box, mat = new Material(cardMaterial) };
            c.mat.SetColor("_BaseColor", new Color(1f, 1f, 1f, 0f));
            go.GetComponent<MeshRenderer>().sharedMaterial = c.mat;

            // card i goes on ring i % 3, spread evenly around it, at 4 different heights.
            // each ring is turned a bit so the cards dont line up
            int ring = i % rings.Length, perRing = Mathf.Max(1, Mathf.CeilToInt((float)n / rings.Length)), k = i / rings.Length;
            c.radius = rings[ring];
            c.angle = 360f * k / perRing + ring * 20f;
            c.height = new[] { -0.35f, 0.25f, -0.05f, 0.55f }[k % 4];
            c.sizeScale = 0.8f + 0.25f * ring; // far ones a bit bigger so you can still see them

            go.SetActive(false);
            cards.Add(c);
            return c;
        }

        // ---------- source (pinterest / local) and boards ----------

        public void SetSource(string s)
        {
            if (s == source || Time.time - lastSource < 0.8f) return;
            lastSource = Time.time;
            source = s;
            query = baseQuery = lastBase = pinsBoard = null;
            seen.Clear();
            Reload(shown);
        }

        // from the boards strip: kind is "saves" or "ideas". no board = your library / your home feed
        public void LoadPins(string board, string url, string kind)
        {
            if (Time.time - lastSource < 0.5f) return;
            lastSource = Time.time;
            source = "pinterest";
            baseQuery = $"/api/storypinner/pinterest/pins?limit={count}&kind={kind}" +
                (string.IsNullOrEmpty(board) ? "" : $"&board={board}&url={UnityWebRequest.EscapeURL(url ?? "")}");
            // same board and same button again: continue the feed so you get new pins
            if (baseQuery == lastBase && !string.IsNullOrEmpty(bookmark))
                query = baseQuery + "&bookmark=" + UnityWebRequest.EscapeURL(bookmark);
            else
            {
                query = baseQuery;
                seen.Clear();
            }
            lastBase = baseQuery;
            pinsBoard = kind == "ideas" && !string.IsNullOrEmpty(board) ? board : null;
            Reload(true);
        }

        // throw away the ring (not the floating cards) and load it again
        void Reload(bool showAfter)
        {
            StopAllCoroutines();
            fetching = false;
            for (int k = cards.Count - 1; k >= 0; k--)
                if (!cards[k].free)
                {
                    if (cards[k].t != null) Destroy(cards[k].t.gameObject);
                    cards.RemoveAt(k);
                }
            shown = false;
            StartCoroutine(LoadCards(showAfter));
        }

        // ---------- every frame ----------

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.sKey.wasPressedThisFrame)
                SetSource(source == "pinterest" ? "local" : "pinterest");

            SubsystemManager.GetSubsystems(hands);
            var hs = hands.Find(s => s.running); // the real one, not an old simulated one

            bool key = kb != null && kb.cKey.wasPressedThisFrame;
            if (DetectClap(hs, out var clapPoint) || key)
            {
                if (key) clapPoint = cam.transform.position + cam.transform.forward * 0.4f;
                if (shown) Hide(); else Show(clapPoint);
            }

            foreach (var h in PinchRay.Hands)
                h.holding = false; // PinchRay resets the hover stuff itself

            Grabbing(); // also when the ring is hidden, floating cards still work
            if (hs != null)
            {
                DetectFist(hs.leftHand, 0);
                DetectFist(hs.rightHand, 1);
                DetectFlick(hs.leftHand, flick[0], true);
                DetectFlick(hs.rightHand, flick[1], false);
            }
            if (kb != null && kb.fKey.wasPressedThisFrame)
                FlickAt(cam.transform.position, cam.transform.forward, cam.transform.forward, null, null);
            if (kb != null && kb.uKey.wasPressedThisFrame && undoInfo != null)
                UndoFlick();

            flash.intensity = Mathf.MoveTowards(flash.intensity, 0f, Time.deltaTime * 8f);

            if (cards.Count > 0)
                MoveCards();
        }

        // ---------- clap ----------

        bool DetectClap(XRHandSubsystem hs, out Vector3 point)
        {
            point = Vector3.zero;
            if (hs == null || !hs.leftHand.isTracked || !hs.rightHand.isTracked) return false;
            if (!hs.leftHand.GetJoint(XRHandJointID.Palm).TryGetPose(out var left) ||
                !hs.rightHand.GetJoint(XRHandJointID.Palm).TryGetPose(out var right))
                return false;

            var a = ToWorld(left.position);
            var b = ToWorld(right.position);
            float d = Vector3.Distance(a, b);
            if (d > apartDistance) lastApart = Time.time;
            bool clap = d < touchDistance && Time.time - lastApart < clapTime && Time.time - lastClap > 1f;
            if (clap)
            {
                lastClap = Time.time;
                point = (a + b) * 0.5f;
            }
            return clap;
        }

        void Show(Vector3 from)
        {
            shown = true;
            shownAt = Time.time;
            center = cam.transform.position;
            frontYaw = Mathf.Atan2(cam.transform.forward.x, cam.transform.forward.z) * Mathf.Rad2Deg;
            flash.transform.position = from;
            flash.intensity = 5f;
            foreach (var c in cards)
            {
                if (c.free) continue; // floating cards stay where they are
                c.t.gameObject.SetActive(true);
                c.t.position = from;
                c.returnTime = c.thrownAt = -1f;
                c.holder = c.other = null;
                c.lap0 = Lap(c) - (c.index == int.MinValue ? 0 : (c.index - c.slot) / Mathf.Max(1, ringCount)); // keep the page you were on
            }
        }

        void Hide()
        {
            shown = false;
            hiddenAt = Time.time;
            foreach (var c in cards)
                if (!c.free) c.holder = c.other = null;
        }

        // how many times the card went past the spot behind you (the page it is on)
        int Lap(Card c) => Mathf.FloorToInt((c.angle + spin - frontYaw + 180f) / 360f);

        // ---------- grabbing ----------

        // first card hit by the hand ray
        Card HitCard(PinchRay.Hand h, out Vector3 point)
        {
            Card best = null;
            point = Vector3.zero;
            float bestDist = float.MaxValue;
            var ray = new Ray(h.origin, h.dir);
            foreach (var c in cards)
            {
                if (!Usable(c)) continue;
                // cant aim through a ui panel that is in front
                if (c.col.Raycast(ray, out var hit, Mathf.Min(10f, h.uiDist)) && hit.distance < bestDist)
                {
                    bestDist = hit.distance;
                    best = c;
                    point = hit.point;
                }
            }
            return best;
        }

        // can be aimed at: visible, not flying away, and when the ring is hidden only floating cards
        bool Usable(Card c) => c.t != null && c.t.gameObject.activeSelf && c.thrownAt < 0f && !c.waiting && (shown || c.free);

        void Grabbing()
        {
            for (int i = 0; i < PinchRay.Hands.Count; i++)
            {
                var h = PinchRay.Hands[i];
                if (!h.tracked)
                {
                    Release(h);
                    hovered[i] = null;
                    if (spinner == h) spinner = null;
                    continue;
                }

                var spot = Vector3.zero;
                var c = h.visible ? HitCard(h, out spot) : null;
                if (c != null)
                {
                    hovered[i] = c;
                    hoveredAt[i] = Time.time;
                    h.hovering = true;
                    h.point = spot;
                    h.length = Vector3.Distance(h.origin, spot);
                }

                // pinch right next to a card (edge or corner): grab it with the fingers, no ray needed
                if (h.pinchDown)
                {
                    var n = NearCard(h.Pinch, out var nearSpot);
                    if (n != null)
                    {
                        Grab(h, n, nearSpot);
                        n.near = true;
                        n.nearOffset = Quaternion.Inverse(h.rot) * (nearSpot - h.Pinch);
                        n.nearTurn = Quaternion.Inverse(h.rot) * n.t.rotation;
                        h.pinchDown = false;
                    }
                }

                Tap(h, i);

                if (h.pinchDown)
                {
                    if (c != null)
                        Grab(h, c, spot);
                    // the ray can slip off while you close your fingers, so a card from a moment ago counts too
                    else if (hovered[i] != null && Time.time - hoveredAt[i] < 0.3f)
                        Grab(h, hovered[i], hovered[i].t.position);
                    // pinch on nothing: spin the ring like a rotating store display
                    else if (shown && !h.hovering && spinner == null)
                    {
                        spinner = h;
                        spinnerAngle = HandAngle(h);
                    }
                }
                if (h.pinchUp)
                {
                    Release(h);
                    if (spinner == h) spinner = null;
                }
            }
        }

        // angle of the hand around the ring center, seen from above (same as the card angles)
        float HandAngle(PinchRay.Hand h)
        {
            var d = h.Pinch - center;
            return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        }

        // closest card to the pinch point: inside the card (plus a small border) and close to it
        Card NearCard(Vector3 p, out Vector3 spot)
        {
            Card best = null;
            spot = p;
            float bestDist = nearGrab;
            foreach (var c in cards)
            {
                if (!Usable(c)) continue;
                var local = c.t.InverseTransformPoint(p);
                float mx = nearGrab / Mathf.Max(0.01f, c.t.lossyScale.x), my = nearGrab / Mathf.Max(0.01f, c.t.lossyScale.y);
                if (Mathf.Abs(local.x) > 0.5f + mx || Mathf.Abs(local.y) > 0.5f + my) continue;
                var onCard = c.t.TransformPoint(new Vector3(Mathf.Clamp(local.x, -0.5f, 0.5f), Mathf.Clamp(local.y, -0.5f, 0.5f), 0f));
                float d = Vector3.Distance(p, onCard);
                if (d < bestDist) { bestDist = d; best = c; spot = onCard; }
            }
            return best;
        }

        // fingertip touches a floating card (fingers open): show or hide its details
        void Tap(PinchRay.Hand h, int i)
        {
            if (details == null || i > 1) return;
            Card touched = null;
            bool near = false;
            if (!h.pinching && Vector3.Distance(h.tip, h.thumb) > 0.04f)
                foreach (var c in cards)
                {
                    if (!c.free || c.holder != null || !Usable(c)) continue;
                    var local = c.t.InverseTransformPoint(h.tip);
                    if (Mathf.Abs(local.x) > 0.5f || Mathf.Abs(local.y) > 0.5f) continue;
                    if (Mathf.Abs(local.z) < tapDepth) touched = c;
                    if (Mathf.Abs(local.z) < 0.04f) near = true;
                }
            if (touched != null && !tapped[i])
            {
                tapped[i] = true;
                details.Toggle(touched.t, touched.info);
            }
            else if (!near)
                tapped[i] = false; // finger moved away, next touch is a new tap
        }

        void Grab(PinchRay.Hand h, Card c, Vector3 spot)
        {
            if (c.holder == h) return;
            if (c.holder != null)
            {
                // the other hand had it: keep that one as the second hand (for scaling), the new hand moves it
                c.other = c.holder;
                c.twoDist = Mathf.Max(0.05f, Vector3.Distance(h.origin, c.other.origin));
                c.twoScale = c.baseScale;
            }
            else
                c.grabbedAt = Time.time;
            c.holder = h;
            c.near = false;
            c.returnTime = -1f;
            Anchor(c, h, spot);
        }

        // remember where the card sits compared to the hand, so it doesnt jump when grabbed
        void Anchor(Card c, PinchRay.Hand h, Vector3 spot)
        {
            var toSpot = spot - h.origin;
            c.dist = toSpot.magnitude;
            c.turn = Quaternion.FromToRotation(h.dir, toSpot.normalized);
            c.reach = Reach(h);
            c.localHit = c.t.InverseTransformPoint(spot);
        }

        void Release(PinchRay.Hand h)
        {
            foreach (var c in new List<Card>(cards)) // copy, because Replace adds cards
            {
                if (c.other == h) c.other = null;
                if (c.holder != h) continue;
                c.lastHolder = h;
                c.releasedAt = Time.time;
                if (c.other != null)
                {
                    // the other hand still holds it
                    c.holder = c.other;
                    c.other = null;
                    c.near = false;
                    Anchor(c, c.holder, c.t.position);
                    continue;
                }
                c.holder = null;
                if (c.free)
                    SaveFloating(); // moved, remember the new spot
                else if (Time.time - c.grabbedAt > 0.5f)
                {
                    // held for a bit: it stays where you left it, a new card fills its place in the ring
                    c.free = true;
                    Replace(c);
                    SaveFloating();
                }
                else
                {
                    // quick pinch: back to its place
                    c.returnTime = Time.time;
                    c.returnFrom = c.t.position;
                }
            }
        }

        // new card for the empty place in the ring, with a new image
        void Replace(Card c)
        {
            var r = MakeCard(cards.Count, cards.Count + 1);
            r.angle = c.angle;
            r.height = c.height;
            r.radius = c.radius;
            r.sizeScale = c.sizeScale;
            r.slot = c.slot;
            r.lap0 = c.lap0;
            r.index = c.index;
            r.t.position = c.t.position;
            r.t.gameObject.SetActive(shown);
            Refill(r);
        }

        float Reach(PinchRay.Hand h) => Vector3.Distance(cam.transform.position, h.origin);

        // ---------- flick ----------

        // flick = thumb and index together for a moment (rub), then they open fast
        void DetectFlick(XRHand hand, FlickHand f, bool left)
        {
            if (!hand.isTracked ||
                !hand.GetJoint(XRHandJointID.ThumbTip).TryGetPose(out var thumb) ||
                !hand.GetJoint(XRHandJointID.IndexTip).TryGetPose(out var index))
            {
                f.rubbing = false;
                f.target = null;
                f.goodSince = -1f;
                return;
            }
            var tip = ToWorld(index.position);
            int i = left ? 0 : 1;
            // flicks only where the quest sees the hand well: not right in front of your face,
            // not at the edge of your view. anything else cancels the rub
            var ph = PinchRay.Hands.Count > i ? PinchRay.Hands[i] : null;
            var head = cam.transform;
            bool inView = Vector3.Angle(head.forward, tip - head.position) < viewAngle;
            // a fingertip doesnt really move faster than ~5 m/s, more than that is tracking jumping
            bool jumped = Time.deltaTime > 0f && (tip - f.lastTip).magnitude / Time.deltaTime > 5f;
            // opening a fist is not a flick
            bool fist = Time.time - lastFist[i] < 0.5f;
            if ((ph != null && ph.tooClose) || !inView || jumped || fist)
            {
                f.rubbing = false;
                f.target = null;
                f.peak = 0f;
                f.goodSince = -1f;
                f.lastGapAt = -1f;
                f.lastTip = tip;
                return;
            }
            if (f.goodSince < 0f) f.goodSince = Time.time;
            bool steady = Time.time - f.goodSince >= steadyTime;
            if (Time.deltaTime > 0f)
                f.tipVel = Vector3.Lerp(f.tipVel, (tip - f.lastTip) / Time.deltaTime, 0.5f); // only for the throw direction
            f.lastTip = tip;

            // flick speed = how fast the fingers open, not how fast the hand moves (letting go of a
            // pinch while moving the arm looked like a flick). on the quest the hand data comes less
            // often than frames, so the speed is measured between two new values, not two frames
            float d = Vector3.Distance(thumb.position, index.position);
            f.peak *= Mathf.Exp(-Time.deltaTime / 0.15f); // top speed of the last ~0.15 s
            if (d != f.lastGap)
            {
                if (f.lastGapAt >= 0f && Time.time > f.lastGapAt)
                    f.peak = Mathf.Max(f.peak, (d - f.lastGap) / (Time.time - f.lastGapAt));
                f.lastGap = d;
                f.lastGapAt = Time.time;
            }
            if (d < rubDistance)
            {
                if (!f.rubbing && !steady) return; // hand just came into view, dont trust it yet
                if (!f.rubbing) f.rubSince = Time.time;
                f.rubbing = true;
                // target = card you pointed at when the rub started (the ray moves during the flick)
                if (f.target == null && hovered[i] != null && Time.time - hoveredAt[i] < 0.3f)
                    f.target = hovered[i];
                return;
            }
            if (f.rubbing && d > openDistance)
            {
                f.rubbing = false;
                float rub = Time.time - f.rubSince;
                if (rub > 0.05f && rub <= maxRub && f.peak > flickSpeed)
                {
                    var h = PinchRay.Hands.Find(x => x.left == left);
                    if (h != null) FlickAt(h.origin, h.dir, f.tipVel, h, f.target);
                }
                f.target = null;
            }
        }

        // throws the card this hand holds (or just let go), else the rub target, else the card closest to the ray
        void FlickAt(Vector3 from, Vector3 dir, Vector3 vel, PinchRay.Hand h, Card preferred)
        {
            Card target = null;
            if (h != null)
                target = cards.Find(c => Usable(c) &&
                    (c.holder == h || c.other == h || (c.lastHolder == h && Time.time - c.releasedAt < 0.4f)));
            if (target == null && preferred != null && Usable(preferred))
                target = preferred;
            if (target == null)
            {
                float best = aimAngle;
                foreach (var c in cards)
                {
                    if (!Usable(c)) continue;
                    float a = Vector3.Angle(dir, c.t.position - from);
                    if (a < best) { best = a; target = c; }
                }
            }
            if (target == null) return;

            // ring card still held for a while: flick just puts it back in its place
            if (!target.free && target.holder != null && Time.time - target.grabbedAt > 0.6f)
            {
                target.holder = target.other = null;
                target.returnTime = Time.time;
                target.returnFrom = target.t.position;
                return;
            }
            // otherwise it flies away. ring card: a new image comes in. floating card: goes back into the stack
            target.holder = target.other = null;
            target.returnTime = -1f;
            target.thrownAt = Time.time;
            target.throwVel = vel.normalized * 4f + dir * 2f + Vector3.up * 0.5f;
            // remember it, a fist in the next few seconds brings it back
            undoInfo = target.info;
            undoCard = target;
            undoPos = target.t.position;
            undoScale = target.baseScale;
            undoAt = Time.time;
        }

        // ---------- undo flick ----------

        // fist = all four fingertips curled in to the palm, held for a moment
        void DetectFist(XRHand hand, int i)
        {
            if (!hand.isTracked || !hand.GetJoint(XRHandJointID.Palm).TryGetPose(out var palm))
            {
                fistSince[i] = -1f;
                return;
            }
            foreach (var id in FistTips)
                if (!hand.GetJoint(id).TryGetPose(out var tip) || Vector3.Distance(tip.position, palm.position) > fistDistance)
                {
                    fistSince[i] = -1f;
                    return;
                }
            lastFist[i] = Time.time;
            if (fistSince[i] < 0f) fistSince[i] = Time.time;
            if (Time.time - fistSince[i] >= fistHold && undoInfo != null && Time.time - undoAt < undoTime)
                UndoFlick();
        }

        // the flicked image comes back as a floating card in front of you
        void UndoFlick()
        {
            var info = undoInfo;
            undoInfo = null;
            var from = undoPos;
            if (undoCard != null && cards.Contains(undoCard) && undoCard.thrownAt >= 0f)
            {
                from = undoCard.t.position;
                if (undoCard.free) undoCard.info = null; // dont put it back into the stack, it comes back here
                undoCard.thrownAt = Time.time - 0.6f;    // its flight ends now
            }
            var c = MakeCard(cards.Count, cards.Count + 1);
            c.free = true;
            SetImage(c, info, 0);
            c.baseScale = undoScale;
            c.t.localScale = undoScale;
            var head = cam.transform;
            var fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (fwd.sqrMagnitude < 0.01f) fwd = head.forward;
            c.comeTo = head.position + fwd.normalized * 0.55f + Vector3.down * 0.12f;
            c.returnFrom = from;
            c.returnTime = Time.time;
            c.t.position = from;
            c.appearAt = Time.time;
            c.t.gameObject.SetActive(true);
        }

        Vector3 ToWorld(Vector3 p) => trackingSpace != null ? trackingSpace.TransformPoint(p) : p;

        // ---------- moving the cards ----------

        void MoveCards()
        {
            // the ring follows your head slowly
            var head = cam.transform.position;
            center = Vector3.Lerp(center, head, Time.deltaTime * 1.5f);
            Spin();

            // show goes 0 -> 1 when opening, 1 -> 0 when closing
            float show = shown
                ? Mathf.SmoothStep(0f, 1f, (Time.time - shownAt) / flyTime)
                : Mathf.SmoothStep(1f, 0f, (Time.time - hiddenAt) / flyTime);
            // when closing they are already faded out after a third of the way, long before reaching you
            float fade = shown ? show : Mathf.Clamp01(1f - (Time.time - hiddenAt) / (flyTime * 0.35f));

            List<Card> gone = null;
            for (int i = 0; i < cards.Count; i++)
            {
                var c = cards[i];
                if (!c.free && !shown && show <= 0f)
                {
                    c.t.gameObject.SetActive(false);
                    continue;
                }
                float alpha = c.free ? 1f : fade;

                float rad = (c.angle + spin) * Mathf.Deg2Rad;
                var slot = new Vector3(center.x + Mathf.Sin(rad) * c.radius, center.y + c.height, center.z + Mathf.Cos(rad) * c.radius);

                // page flip: a ring card that went behind you gets the image of its new page
                if (!c.free && c.holder == null && c.thrownAt < 0f && c.returnTime < 0f && !c.needsFresh && shown)
                {
                    int want = c.slot + (Lap(c) - c.lap0) * ringCount;
                    if (want != c.index) ShowIndex(c, want);
                }

                if (c.thrownAt >= 0f)
                {
                    // thrown: flies for 0.6 s and fades out
                    float k = (Time.time - c.thrownAt) / 0.6f;
                    c.t.position += c.throwVel * Time.deltaTime;
                    c.t.Rotate(0f, 0f, 300f * Time.deltaTime, Space.Self);
                    c.mat.SetColor("_BaseColor", new Color(1f, 1f, 1f, alpha * Mathf.Clamp01(1f - k)));
                    if (k < 1f) continue;
                    if (c.free)
                    {
                        // floating card: its image goes back into the stack, shows up again later
                        if (c.info != null) stack.Insert(Mathf.Min(maxShown + 1, stack.Count), c.info);
                        (gone ??= new List<Card>()).Add(c);
                        continue;
                    }
                    c.thrownAt = -1f;
                    c.t.position = slot;
                    Refill(c);
                    continue;
                }

                if (c.waiting)
                {
                    // invisible until its image arrives
                    c.mat.SetColor("_BaseColor", new Color(1f, 1f, 1f, 0f));
                    c.t.position = slot;
                    continue;
                }

                // aimed at or held: a bit bigger. while you aim at something, the others get a bit darker
                float appear = Mathf.SmoothStep(0f, 1f, (Time.time - c.appearAt) / 0.8f);
                bool lit = c.holder != null || IsHovered(c);
                c.glow = Mathf.MoveTowards(c.glow, lit ? 1f : 0f, Time.deltaTime * 8f);
                c.t.localScale = c.baseScale * (1f + 0.08f * c.glow);
                float dim = lit || !AnyTarget() ? 1f : 0.7f;
                if (c.holder != null) alpha = appear = 1f; // held card is never see-through
                c.mat.SetColor("_BaseColor", new Color(dim, dim, dim, alpha * appear));
                c.mat.renderQueue = c.holder != null ? 3500 : 3000; // held card draws over the ui

                if (c.holder != null)
                {
                    c.returnTime = -1f; // grabbed while flying back: the hand has it now
                    Hold(c, head);
                    continue;
                }
                if (c.free)
                {
                    if (c.returnTime >= 0f)
                    {
                        // brought back by undo: flies to in front of you in 0.5 s
                        float k = Mathf.SmoothStep(0f, 1f, (Time.time - c.returnTime) / 0.5f);
                        c.t.position = Vector3.Lerp(c.returnFrom, c.comeTo, k);
                        if (k >= 1f)
                        {
                            c.returnTime = -1f;
                            SaveFloating();
                        }
                    }
                    EaseToHead(c, head); // floats in place, slowly turns back to you
                    continue;
                }

                if (c.returnTime >= 0f)
                {
                    // let go: back to its place in 0.8 s
                    float k = Mathf.SmoothStep(0f, 1f, (Time.time - c.returnTime) / 0.8f);
                    c.t.position = Vector3.Lerp(c.returnFrom, slot, k);
                    if (k >= 1f) c.returnTime = -1f;
                }
                else if (shown)
                    c.t.position = Vector3.Lerp(c.t.position, slot, Mathf.Min(1f, show + Time.deltaTime * 3f)); // fly out from the clap
                else
                    c.t.position = Vector3.Lerp(Vector3.Lerp(head, slot, 0.5f), slot, show); // fly back (only halfway, already faded)

                FaceHead(c, head);
            }

            if (gone != null)
            {
                foreach (var c in gone)
                {
                    cards.Remove(c);
                    Destroy(c.t.gameObject);
                }
                SaveFloating();
            }
        }

        void Spin()
        {
            // holding a card stops the ring slowly, letting go starts it again
            bool holding = cards.Exists(c => c.holder != null);
            spinFactor = Mathf.MoveTowards(spinFactor, holding ? 0f : 1f, Time.deltaTime * 2f);
            spin += spinSpeed * spinFactor * Time.deltaTime;

            if (spinner != null && shown)
            {
                // ring follows the hand, 2.5x as much
                float a = HandAngle(spinner), delta = Mathf.DeltaAngle(spinnerAngle, a) * 2.5f;
                spinnerAngle = a;
                spin += delta;
                if (Time.deltaTime > 0f) spinVel = Mathf.Lerp(spinVel, delta / Time.deltaTime, 0.3f);
            }
            else
            {
                // after letting go it keeps spinning a bit and slows down
                spin += spinVel * Time.deltaTime;
                spinVel *= Mathf.Exp(-Time.deltaTime * 1.5f);
            }
        }

        // held card: the grabbed spot stays on the hand ray at the same distance,
        // plus how much you pulled / pushed your hand (times pullGain)
        void Hold(Card c, Vector3 head)
        {
            var h = c.holder;
            if (!h.tracked) return;
            Vector3 spot;
            if (c.near)
                spot = h.Pinch + h.rot * c.nearOffset; // grabbed with the fingers: spot stays between them
            else
            {
                float dist = Mathf.Max(minHoldDistance, c.dist + (Reach(h) - c.reach) * pullGain);
                spot = h.origin + (c.turn * h.dir) * dist;
            }

            // two hands: hands further apart = bigger card
            if (c.other != null && c.other.tracked)
            {
                float k = Vector3.Distance(h.origin, c.other.origin) / c.twoDist;
                c.baseScale = c.twoScale * Mathf.Clamp(k, 0.3f, 4f);
            }
            c.t.localScale = c.baseScale * (1f + 0.08f * c.glow);
            if (c.near)
                c.t.rotation = h.rot * c.nearTurn; // turns with your hand like a sheet of paper
            else
                FaceHead(c, head);
            c.t.position += spot - c.t.TransformPoint(c.localHit);

            h.holding = true;
            h.point = spot;
            if (c.other != null)
            {
                c.other.holding = true;
                c.other.point = spot;
            }
        }

        // runs right before drawing (hands just updated), so the held card doesnt lag behind
        void HoldAll()
        {
            if (cam == null) return;
            foreach (var c in cards)
                if (c.holder != null && c.thrownAt < 0f)
                    Hold(c, cam.transform.position);
        }

        bool IsHovered(Card c)
        {
            for (int i = 0; i < PinchRay.Hands.Count && i < 2; i++)
                if (hovered[i] == c && PinchRay.Hands[i].hovering) return true;
            return false;
        }

        bool AnyTarget()
        {
            foreach (var h in PinchRay.Hands)
                if (h.hovering || h.holding) return true;
            return false;
        }

        static void FaceHead(Card c, Vector3 head)
        {
            var look = c.t.position - head;
            look.y = 0f;
            if (look.sqrMagnitude > 0.001f)
                c.t.rotation = Quaternion.LookRotation(look);
        }

        // same as FaceHead but slowly (after you let go of a rotated card)
        static void EaseToHead(Card c, Vector3 head)
        {
            var look = c.t.position - head;
            look.y = 0f;
            if (look.sqrMagnitude > 0.001f)
                c.t.rotation = Quaternion.Slerp(c.t.rotation, Quaternion.LookRotation(look), Time.deltaTime * 6f);
        }

        // ---------- title under the card you aim at ----------

        void MakeTitle()
        {
            var go = new GameObject("Card Title");
            go.transform.SetParent(transform, false);
            title = go.AddComponent<TextMesh>();
            title.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            title.fontSize = 64;
            title.anchor = TextAnchor.UpperCenter;
            title.alignment = TextAlignment.Center;
            if (labelMaterial != null)
            {
                titleMat = new Material(labelMaterial) { renderQueue = 3300 };
                titleMat.mainTexture = title.font.material.mainTexture;
                go.GetComponent<MeshRenderer>().sharedMaterial = titleMat;
                // the font texture can be rebuilt when new letters show up
                Font.textureRebuilt += f => { if (title != null && f == title.font && titleMat != null) titleMat.mainTexture = f.material.mainTexture; };
            }
            go.SetActive(false);
        }

        void LateUpdate()
        {
            if (title == null) return;
            // held card first, else the card you point at
            Card c = cards.Find(x => x.holder != null);
            if (c == null)
                for (int i = 0; i < 2 && i < PinchRay.Hands.Count; i++)
                    if (PinchRay.Hands[i].hovering && hovered[i] != null && Time.time - hoveredAt[i] < 0.05f) { c = hovered[i]; break; }
            string text = c != null && c.info != null && (shown || c.free) ? c.info.title : "";
            title.gameObject.SetActive(!string.IsNullOrEmpty(text));
            if (string.IsNullOrEmpty(text)) return;

            title.text = text.Length > 42 ? text.Substring(0, 41).TrimEnd() + "..." : text;
            var head = cam.transform.position;
            var pos = c.t.position - Vector3.up * (c.t.lossyScale.y * 0.5f + 0.02f);
            var toHead = (head - pos).normalized;
            title.transform.position = pos + toHead * 0.02f;
            title.transform.rotation = Quaternion.LookRotation(-toHead);
            title.characterSize = 0.0022f * Mathf.Max(0.7f, Vector3.Distance(head, pos) / 1.2f); // further = bigger
            if (titleMat != null) titleMat.color = new Color(0.92f, 0.95f, 1f, 1f);
        }

        // ---------- floating cards, saved to disk ----------

        [System.Serializable] class Floating { public CardInfo info; public Vector3 pos; public Vector3 scale; }
        [System.Serializable] class FloatingList { public List<Floating> cards = new List<Floating>(); }

        static string FloatingFile => System.IO.Path.Combine(Application.persistentDataPath, "floating_cards.json");

        void SaveFloating()
        {
            var list = new FloatingList();
            foreach (var c in cards)
                if (c.free && c.info != null && c.thrownAt < 0f)
                    list.cards.Add(new Floating { info = c.info, pos = c.t.position, scale = c.baseScale });
            try { System.IO.File.WriteAllText(FloatingFile, JsonUtility.ToJson(list)); }
            catch (System.Exception e) { Debug.Log("CardBurst: cant save floating cards: " + e.Message); }
        }

        void LoadFloating()
        {
            FloatingList list;
            try
            {
                if (!System.IO.File.Exists(FloatingFile)) return;
                list = JsonUtility.FromJson<FloatingList>(System.IO.File.ReadAllText(FloatingFile));
            }
            catch (System.Exception e) { Debug.Log("CardBurst: cant read floating cards: " + e.Message); return; }
            if (list?.cards == null) return;
            foreach (var f in list.cards)
            {
                if (f.info == null || string.IsNullOrEmpty(f.info.image)) continue;
                var c = MakeCard(cards.Count, cards.Count + 1);
                c.free = true;
                SetImage(c, f.info, 0);
                if (f.scale.sqrMagnitude > 0f) c.baseScale = f.scale;
                c.t.localScale = c.baseScale;
                c.t.position = f.pos;
                c.appearAt = Time.time;
                c.t.gameObject.SetActive(true);
            }
        }
    }
}
