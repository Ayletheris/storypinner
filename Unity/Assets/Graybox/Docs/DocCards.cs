using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Networking;

namespace Storypinner
{
    // the room's cards: files from the shared folder on the pc (.txt .md .pdf, pictures) and text cards (scenes, AI answers)
    // - which cards are in the room and where is kept on the server (room.json + Room.canvas for Obsidian / the whiteboard),
    //   so moving a card in the 2D canvas moves it here too, and the other way round
    // - files come in from the file explorer (wrist button); a file changed on the pc updates its card by itself
    // - the page icon on the hand bar (D in the editor) shows / hides them
    // - point + pinch and hold: move the card, it stays where you leave it (saved)
    // - quick pinch or a fingertip tap on a card: the dropdown next to it
    //   Read (the text, page by page), Scenes (the book laid out around you as a chain of scene cards),
    //   Draw a wire, Add to chain, then the AI actions the server offers (Continue text, 3 paths, Pull ideas, ...)
    // - Draw a wire: a string follows your hand ray from the card; pinch (or tap) another card to tie it there.
    //   pinch the air to stop. wires are lines in Room.canvas too, and lines drawn in Obsidian come back as wires
    // - Move a whole group: pinch a card and hold still half a second (it and everything tied to it light up),
    //   then move your hand; or "Move group" in the menu, then pinch the card
    // - AI answers come back as new cards next to it, tied to it with a line, and are saved as notes on the pc
    // - 3 paths: three branches fan out from the card; Follow this path keeps one (the other two leave the room,
    //   their notes stay on the pc) and puts the card and the path in the chain, so the next Continue goes on from it
    // - cards in the chain are sent to the AI together, in the order you added them
    [DefaultExecutionOrder(-150)] // after PinchRay, before CardDetails and CardBurst: a pinch on a doc card doesnt reach the ring
    public class DocCards : MonoBehaviour
    {
        [Header("Server")]
        // pc (or quest on a cable with adb reverse tcp:3490 tcp:3490), then the pc over tailscale
        public string[] servers = { "http://127.0.0.1:3490", "https://ayleth.taile86a3c.ts.net:8443" };
        [System.NonSerialized] public string server = "http://127.0.0.1:3490";

        public BookReader book;              // a pdf (or a long text) opens in it to read
        public CardBurst burst;              // Soft Shape (your image library): its address, and the ring for "More like this"
        public int inspirationCount = 8;

        [Header("Look")]
        public Material cardMaterial;        // Storypinner/Card
        public Material textMaterial;        // Storypinner/Text
        public Material lineMaterial;        // Storypinner/Line
        public float cardWidth = 0.2f, cardHeight = 0.26f;
        public int maxScenes = 36;
        public int scenesPerRow = 12;
        public float syncEvery = 2f;         // seconds between asking the server what changed
        public float tapDepth = 0.012f;      // fingertip this close to a card = tap
        public float pullGain = 2.5f;        // pull your hand back to bring the card closer
        public float groupHold = 0.5f;       // pinch a card and hold still this long: everything tied to it moves with it

        const float Pad = 0.012f, BtnW = 0.15f, BtnH = 0.028f, Gap = 0.015f, ReaderW = 0.36f;
        const int ReaderChars = 58, ReaderLines = 18;

        // ---------- what the server sends ----------
        [System.Serializable] public class Doc { public string id, name, kind, folder, preview, error; public int pages, words; public long modified; }
        [System.Serializable] class Act { public string id, label; public int count; public bool needsText; }
        [System.Serializable] class Menu { public bool ai; public string model; public Act[] actions; }
        [System.Serializable] class Full { public string text; }
        [System.Serializable] class Scene { public int index, words; public string title, text; }
        [System.Serializable] class SceneList { public Scene[] scenes; }
        [System.Serializable] class Result { public string title, text, doc, path; }
        [System.Serializable] class Answer { public string action, label; public Result[] results; }
        [System.Serializable] class AiRequest { public string action; public string[] ids; public string text; public bool save; }
        [System.Serializable] class Query { public string title, text; }
        [System.Serializable] class Queries { public string by; public Query[] queries; }
        [System.Serializable] class Inspo { public int id, w, h; public float aspect; public string title, image, query; public float score; }
        [System.Serializable] class InspoList { public string by; public Inspo[] cards; }
        [System.Serializable] class KeepRequest { public int image; public string title; }
        [System.Serializable] class NoteRequest { public string dir, name, text; }
        [System.Serializable] class FileInfo { public string kind; public long size, modified; }
        [System.Serializable] class RoomCard { public string id, kind, path, text, title, parent; public string[] links; public float[] pos; public Doc doc; public FileInfo file; public bool missing; }
        [System.Serializable] class Room { public int rev; public float[] center; public float front; public string[] chain; public RoomCard[] cards; }
        [System.Serializable] class RoomConflict { public Room room; }
        [System.Serializable] class RoomPut { public int @base; public float[] center; public float front; public string[] chain; public RoomCard[] cards; }
        [System.Serializable] class Change { public string path, change; public bool folder; }
        [System.Serializable] class SyncAnswer { public int version, room; public bool reset; public Change[] changes; }
        [System.Serializable] class Saved { public string path; public long modified; }

        class Card
        {
            public Transform t, paper;
            public Material mat;
            public BoxCollider col;
            public TextMesh head, body;
            public MeshRenderer headMesh;    // to measure the title (cached, LateUpdate needs it every frame)
            public string rid;               // id in the room (and the Room.canvas node id)
            public bool fresh;               // made here and not sent to the server yet: a room loaded meanwhile doesnt remove it
            public string path;              // file in the shared folder, null for text cards
            public Doc doc;                  // text, md or pdf file: name, size, preview
            public bool image;               // a picture file: the card shows it
            public Vector3? target;          // moved from outside (the canvas): glides there
            public long imageStamp;          // date of the picture shown
            public Vector2 size;             // paper size (pictures take their own shape)
            public bool cover;               // a pdf: its first page on the front, the title under it
            public long coverStamp;
            public readonly List<Transform> sheets = new List<Transform>(); // a book: more pages stacked behind
            public string kind;              // txt md pdf image scene answer note info inspo (a picture found for a card, not kept yet)
            public int inspo;                // inspo: the picture's id in Soft Shape
            public string query, queryTitle; // inspo: what it was found for
            public string title, badge, text;
            public Color tint;
            public Card parent;              // the card it came from (line between them)
            public LineRenderer link;
            public readonly List<Card> children = new List<Card>();
            public readonly List<Card> links = new List<Card>();          // wires you drew from this card
            public readonly List<LineRenderer> wireLines = new List<LineRenderer>();
            // holding
            public PinchRay.Hand holder;
            public float dist, reach, grabbedAt, glow;
            public Vector3 localHit, grabPos;
            public Quaternion turn;
            public List<Card> group;         // held still a moment (or "Move group"): every connected card comes along
            public Vector3 groupLast;
            public bool groupArmed, inGroup; // inGroup: moving along with another card
        }

        readonly List<Card> cards = new List<Card>();
        readonly List<Card> chain = new List<Card>();
        Card offline, emptyHint;
        int rev, syncVersion;                // room rev and file version we have
        bool haveRoom, hasCenter, dirty, saving;
        float dirtyAt;

        // files changed on the pc (paths), for the file explorer
        public event System.Action<List<string>> FilesChanged;
        readonly Card[] hovered = new Card[2];
        readonly bool[] tapped = new bool[2];
        Camera cam;
        Font font;
        Material cardTextMat, uiTextMat;
        Texture2D paperTex;
        UiKit ui;                            // buttons and their labels
        readonly List<UiButton> live = new List<UiButton>(); // the buttons showing now (menu + reader)
        LineRenderer chainLine;
        // drawing a wire: from this card to wherever your hand ray points
        Card wireFrom;
        LineRenderer wireDraft;
        TextMesh wireHint;
        float wireSince;
        Menu menu;
        bool shown, loading, found;
        float lastToggle = -10f;

        // dropdown
        Transform menuRoot;
        Card menuCard;
        TextMesh menuStatus;
        readonly List<UiButton> menuButtons = new List<UiButton>();
        // reader
        Transform readerRoot, readerPanel;
        TextMesh readerText, readerPageLabel;
        Card readerCard;
        readonly List<UiButton> readerButtons = new List<UiButton>();
        readonly List<string> pages = new List<string>();
        int page;

        public bool Shown => shown;

        void OnEnable() => PinchRay.Moved += HoldAll;
        void OnDisable() => PinchRay.Moved -= HoldAll;

        void Start()
        {
            cam = Camera.main;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (textMaterial == null) textMaterial = new Material(Shader.Find("Storypinner/Text"));
            cardTextMat = new Material(textMaterial) { renderQueue = 3000, mainTexture = font.material.mainTexture }; // same queue as the paper, sorted by distance
            uiTextMat = new Material(textMaterial) { renderQueue = 3400, mainTexture = font.material.mainTexture };
            Font.textureRebuilt += f =>
            {
                if (f != font) return;
                if (cardTextMat != null) cardTextMat.mainTexture = f.material.mainTexture;
                if (uiTextMat != null) uiTextMat.mainTexture = f.material.mainTexture;
            };
            paperTex = HandBar.RoundedRect(200, 260, 14, Color.white);
            ui = new UiKit(cardMaterial, textMaterial);
            chainLine = MakeLine("Chain Line", new Color(1f, 0.75f, 0.3f, 0.8f), 0.004f);
            wireDraft = MakeLine("Wire Draft", new Color(1f, 0.6f, 0.8f, 0.9f), 0.003f);
            wireHint = MakeText(transform, "Wire Hint", 0.0011f, uiTextMat);
            wireHint.anchor = TextAnchor.LowerCenter;
            wireHint.alignment = TextAlignment.Center;
            wireHint.text = "Pinch or tap another card to tie the wire\nPinch the air to stop";
            wireHint.gameObject.SetActive(false);
            if (burst == null) burst = FindAnyObjectByType<CardBurst>();
            StartCoroutine(LoadRoom()); // so the explorer and sync know the server before the cards are shown
            StartCoroutine(SyncLoop());
        }

        public void Toggle()
        {
            if (shown) Hide(); else Show();
        }

        public void Show()
        {
            if (shown) return;
            shown = true;
            foreach (var c in cards) c.t.gameObject.SetActive(true);
            if (!loading) StartCoroutine(LoadRoom());
        }

        void Hide()
        {
            shown = false;
            CloseMenu();
            CloseReader();
            foreach (var c in cards)
            {
                c.holder = null;
                c.t.gameObject.SetActive(false);
                if (c.link != null) c.link.enabled = false;
                foreach (var w in c.wireLines) w.enabled = false;
            }
            chainLine.enabled = false;
            StopWire();
        }

        // ---------- server ----------

        IEnumerator FindServer()
        {
            foreach (var s in servers)
                using (var req = UnityWebRequest.Get(s + "/api/health"))
                {
                    req.timeout = 4;
                    yield return req.SendWebRequest();
                    if (!Http.Ok(req)) continue;
                    server = s;
                    found = true;
                    Debug.Log("DocCards: using " + s);
                    yield break;
                }
        }

        // ---------- the room on the server ----------

        IEnumerator LoadRoom()
        {
            loading = true;
            if (!found) yield return FindServer();
            using (var req = UnityWebRequest.Get(server + "/api/room"))
            {
                req.timeout = 60; // pdfs are read the first time, can take a moment
                yield return req.SendWebRequest();
                if (!Http.Ok(req))
                {
                    found = false;
                    if (offline == null)
                        offline = Place(MakeCard(null, "info", "No document server",
                            "Start it on the pc:\ncd storypinner/Server\ndocker compose up -d\n\nThen open the docs again.", "OFFLINE"), Front(0.9f));
                }
                else
                {
                    if (offline != null) { Remove(offline, false); offline = null; }
                    Apply(JsonUtility.FromJson<Room>(req.downloadHandler.text));
                }
            }
            if (found && menu == null)
                using (var req = UnityWebRequest.Get(server + "/api/actions"))
                {
                    req.timeout = 10;
                    yield return req.SendWebRequest();
                    if (Http.Ok(req)) menu = JsonUtility.FromJson<Menu>(req.downloadHandler.text);
                }
            loading = false;
        }

        // the room as the server has it: new cards come in, gone ones leave, moved ones glide to their new spot
        void Apply(Room r)
        {
            if (r == null || r.cards == null) return;
            rev = r.rev;
            haveRoom = true;
            hasCenter = r.center != null && r.center.Length == 3;
            var keep = new HashSet<string>();
            var byRid = new Dictionary<string, Card>();
            foreach (var c in cards) if (c.rid != null) byRid[c.rid] = c;
            foreach (var rc in r.cards)
            {
                keep.Add(rc.id);
                var pos = rc.pos != null && rc.pos.Length == 3 ? new Vector3(rc.pos[0], rc.pos[1], rc.pos[2]) : Front(0.9f);
                if (!byRid.TryGetValue(rc.id, out var c))
                {
                    c = MakeCard(null, rc.kind, "", "", "");
                    c.rid = rc.id;
                    c.t.position = pos;
                    Face(c.t, cam.transform.position, 1f);
                    byRid[rc.id] = c;
                }
                else if (c.holder == null && Vector3.Distance(c.t.position, pos) > 0.005f) c.target = pos;
                c.path = rc.path;
                Fill(c, rc);
            }
            bool waiting = false;
            foreach (var c in new List<Card>(cards))
            {
                if (c.rid == null || keep.Contains(c.rid)) continue;
                if (c.fresh) { waiting = true; continue; } // ours, not saved yet
                Remove(c, false);
            }
            if (waiting) MarkDirty();
            // lines and the chain
            foreach (var rc in r.cards)
            {
                var c = byRid[rc.id];
                var p = !string.IsNullOrEmpty(rc.parent) && byRid.TryGetValue(rc.parent, out var pc) ? pc : null;
                if (c.parent != p)
                {
                    if (c.parent != null) c.parent.children.Remove(c);
                    c.parent = p;
                    if (p != null) p.children.Add(c);
                    if (p == null && c.link != null) { Destroy(c.link.gameObject); c.link = null; }
                }
            }
            foreach (var rc in r.cards)
            {
                var c = byRid[rc.id];
                c.links.Clear();
                foreach (var id in rc.links ?? new string[0])
                    if (byRid.TryGetValue(id, out var to) && to != c && !c.links.Contains(to)) c.links.Add(to);
            }
            chain.Clear();
            foreach (var id in r.chain ?? new string[0]) if (byRid.TryGetValue(id, out var c)) chain.Add(c);
            RedrawAll();
            Hint();
        }

        // a white page would glow in the dark room
        static readonly Color CoverTint = new Color(0.86f, 0.86f, 0.86f, 1f);

        // cards the AI made (or you, from a path) keep their own title and colour, also once saved as a note
        static bool OwnTitle(string kind) => kind == "path" || kind == "answer" || kind == "scene";

        // what a card shows, from the server's card
        void Fill(Card c, RoomCard rc)
        {
            c.kind = rc.kind;
            c.doc = rc.doc != null && !string.IsNullOrEmpty(rc.doc.id) ? rc.doc : null;
            bool image = rc.file != null && rc.file.kind == "image";
            if (rc.missing) FillMissing(c, rc);
            else if (c.doc != null) FillDoc(c, rc);
            else if (image) { c.tint = c.image ? Color.white : Tint("image"); SetTexts(c, "", "", ""); }
            else if (!string.IsNullOrEmpty(rc.path)) { c.tint = Tint("info"); SetTexts(c, Name(rc.path), (rc.file?.kind ?? "").ToUpperInvariant(), ""); }
            else { c.tint = Tint(c.kind); SetTexts(c, rc.title, (c.kind ?? "note").ToUpperInvariant() + "  not saved", rc.text); }

            if (image && (!c.image || rc.file.modified != c.imageStamp))
            {
                c.image = true;
                c.imageStamp = rc.file.modified;
                StartCoroutine(LoadFace(c, server + "/api/files/raw?path=" + UnityWebRequest.EscapeURL(c.path), 30, Color.white, 2.5f));
            }
            // a book looks like one: pages stacked behind it (more for a thicker one), a pdf shows its first page
            int sheets = c.doc == null ? 0 : c.doc.kind == "pdf" ? Mathf.Clamp(1 + c.doc.pages / 25, 2, 6) : c.doc.words > 4000 ? 2 : 0;
            SetSheets(c, sheets);
            if (c.doc != null && c.doc.kind == "pdf" && c.doc.pages > 0 && (!c.cover || c.doc.modified != c.coverStamp))
            {
                c.cover = true;
                c.coverStamp = c.doc.modified;
                StartCoroutine(LoadFace(c, server + "/api/docs/" + c.doc.id + "/page/1.png?size=768", 60, CoverTint, 2f, () => c.cover = false));
            }
            else if (c.cover && c.mat.GetTexture("_BaseMap") != paperTex) c.tint = CoverTint; // the page stays as it is
        }

        void FillMissing(Card c, RoomCard rc)
        {
            c.doc = null;
            if (c.cover) { c.cover = false; c.mat.SetTexture("_BaseMap", paperTex); }
            SetTexts(c, Name(rc.path), "GONE FROM THE PC", "The file is not in the shared folder any more.");
            c.tint = Tint("info");
        }

        void FillDoc(Card c, RoomCard rc)
        {
            bool own = OwnTitle(c.kind);
            c.tint = Tint(own ? c.kind : c.doc.kind);
            // its own title ("Fantana"), not the note's file name
            string title = !own ? c.doc.name : !string.IsNullOrEmpty(rc.title) ? rc.title : !string.IsNullOrEmpty(c.title) ? c.title : c.doc.name;
            SetTexts(c, title, KeepBadge(c) ?? (c.kind == "path" ? "PATH  " : "") + Badge(c.doc), c.doc.preview);
        }

        // a path keeps "PATH 2 / 3" and the chosen one "CHOSEN PATH" while they are in the room (the server doesnt store badges)
        static string KeepBadge(Card c)
        {
            if (c.kind == "path" && c.badge != null && c.badge.StartsWith("PATH ")) return c.badge;
            if (c.kind == "answer" && c.badge == "CHOSEN PATH") return c.badge;
            return null;
        }

        // every card's texts again (the chain numbers changed)
        void RedrawAll()
        {
            foreach (var c in cards) SetTexts(c, c.title, c.badge, c.doc != null ? c.doc.preview : c.text);
        }

        static string Name(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            var n = path.Substring(path.LastIndexOf('/') + 1);
            int dot = n.LastIndexOf('.');
            return dot > 0 ? n.Substring(0, dot) : n;
        }

        // a picture on the card (a picture file, a pdf's first page, a found picture), the card takes its shape
        IEnumerator LoadFace(Card c, string url, int timeout, Color tint, float maxAspect, System.Action failed = null, float height = 0f)
        {
            using (var req = UnityWebRequest.Get(url))
            {
                req.timeout = timeout;
                yield return req.SendWebRequest();
                var tex = Http.Ok(req) && c.t != null ? Http.Picture(req.downloadHandler.data) : null;
                if (tex == null) { failed?.Invoke(); yield break; }
                c.mat.SetTexture("_BaseMap", tex);
                c.tint = tint;
                if (height <= 0f) height = cardHeight;
                float aspect = Mathf.Clamp(tex.width / (float)Mathf.Max(1, tex.height), 0.4f, maxAspect);
                c.size = new Vector2(height * aspect, height);
                c.col.size = new Vector3(c.size.x, c.size.y, 0.02f);
            }
        }

        // n sheets of paper behind the card, a little off each other, like a pile of pages
        void SetSheets(Card c, int n)
        {
            while (c.sheets.Count > n) { Destroy(c.sheets[c.sheets.Count - 1].gameObject); c.sheets.RemoveAt(c.sheets.Count - 1); }
            while (c.sheets.Count < n)
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                q.name = "Sheet";
                Destroy(q.GetComponent<Collider>());
                q.transform.SetParent(c.t, false);
                var m = new Material(cardMaterial) { renderQueue = 2999 };
                m.SetTexture("_BaseMap", paperTex);
                float k = 0.62f - 0.07f * c.sheets.Count; // each page further back a bit darker, so the pile shows
                m.SetColor("_BaseColor", new Color(0.8f * k, 0.78f * k, 0.72f * k, 1f));
                q.GetComponent<MeshRenderer>().sharedMaterial = m;
                c.sheets.Add(q.transform);
            }
        }

        // an empty room says how to fill it
        void Hint()
        {
            bool empty = haveRoom && !cards.Exists(c => c.rid != null);
            if (empty && emptyHint == null)
                emptyHint = Place(MakeCard(null, "info", "The room is empty",
                    "Look at your left wrist and turn its inside towards you. Tap the button on it with your right index finger: your drawers open. Open one, tap a file, Add to room.", "HOW TO"), Front(0.9f));
            else if (!empty && emptyHint != null) { Remove(emptyHint, false); emptyHint = null; }
        }

        Vector3 Front(float d)
        {
            var head = cam.transform;
            return head.position + Flat(head.forward) * d + Vector3.down * 0.1f;
        }

        Card Place(Card c, Vector3 pos)
        {
            c.t.position = pos;
            Face(c.t, cam.transform.position, 1f);
            return c;
        }

        // every card tied to this one: parent/child lines and wires, both ways, all the way along
        List<Card> Connected(Card c)
        {
            // who touches whom, both ways, in one pass
            var next = new Dictionary<Card, List<Card>>();
            void Tie(Card a, Card b)
            {
                if (a == null || b == null) return;
                if (!next.TryGetValue(a, out var la)) next[a] = la = new List<Card>();
                if (!next.TryGetValue(b, out var lb)) next[b] = lb = new List<Card>();
                la.Add(b);
                lb.Add(a);
            }
            var live = new HashSet<Card>(cards);
            foreach (var x in cards)
            {
                if (live.Contains(x.parent)) Tie(x, x.parent);
                foreach (var y in x.links) if (live.Contains(y)) Tie(x, y);
            }
            // walk from c
            var seen = new HashSet<Card> { c };
            var group = new List<Card> { c };
            for (int i = 0; i < group.Count; i++)
                if (next.TryGetValue(group[i], out var around))
                    foreach (var y in around)
                        if (seen.Add(y)) group.Add(y);
            return group;
        }

        // the held card takes everything tied to it along (an empty group if it is alone, so it isnt looked up every frame)
        void StartGroup(Card c)
        {
            c.group = Connected(c);
            c.group.Remove(c);
            c.group.RemoveAll(o => o.holder != null);
            c.groupLast = c.t.position;
            foreach (var o in c.group) o.inGroup = true;
        }

        // the group moves as much as the held card moved since last frame
        void FollowGroup(Card c)
        {
            if (c.group == null) return;
            var d = c.t.position - c.groupLast;
            foreach (var o in c.group) if (o.t != null) { o.t.position += d; o.target = null; }
            c.groupLast = c.t.position;
        }

        void EndGroup(Card c)
        {
            foreach (var o in c.group) o.inGroup = false;
            c.group = null;
        }

        // something changed here: send the whole room to the server a moment later (one save at a time)
        void MarkDirty()
        {
            dirty = true;
            dirtyAt = Time.time;
        }

        IEnumerator Save()
        {
            saving = true;
            dirty = false;
            var head = cam.transform;
            var list = new List<RoomCard>();
            foreach (var c in cards)
            {
                if (c.rid == null) continue;
                c.fresh = false;
                var p = c.target ?? c.t.position;
                list.Add(new RoomCard
                {
                    id = c.rid, kind = c.kind, path = c.path, title = c.path == null || c.kind == "path" || c.kind == "answer" || c.kind == "scene" ? c.title : null, text = c.path == null ? c.text : null,
                    parent = c.parent?.rid, pos = new[] { p.x, p.y, p.z },
                    links = c.links.FindAll(x => x.rid != null && cards.Contains(x)).ConvertAll(x => x.rid).ToArray(),
                });
            }
            var body = new RoomPut
            {
                @base = rev, cards = list.ToArray(), chain = chain.FindAll(c => c.rid != null).ConvertAll(c => c.rid).ToArray(),
                center = hasCenter ? null : new[] { head.position.x, head.position.y, head.position.z },
                front = Mathf.Atan2(Flat(head.forward).x, Flat(head.forward).z),
            };
            using (var req = Http.Json(server + "/api/room", "PUT", JsonUtility.ToJson(body), 30))
            {
                yield return req.SendWebRequest();
                if (Http.Ok(req)) Apply(JsonUtility.FromJson<Room>(req.downloadHandler.text));
                else if (req.responseCode == 409) Apply(JsonUtility.FromJson<RoomConflict>(req.downloadHandler.text)?.room); // someone moved things in the canvas meanwhile: theirs wins
                else Debug.Log("DocCards: room not saved: " + Http.ErrorOf(req));
            }
            saving = false;
        }

        // every few seconds: what changed on the pc. the room, or files that cards show, or (for the explorer) any file
        IEnumerator SyncLoop()
        {
            while (true)
            {
                yield return new WaitForSeconds(syncEvery);
                if (dirty && !saving && Time.time - dirtyAt > 0.4f && haveRoom) { yield return Save(); continue; }
                if (!found || saving) continue;
                using (var req = UnityWebRequest.Get(server + "/api/sync?since=" + syncVersion))
                {
                    req.timeout = 10;
                    yield return req.SendWebRequest();
                    if (!Http.Ok(req)) continue;
                    var s = JsonUtility.FromJson<SyncAnswer>(req.downloadHandler.text);
                    if (s == null) continue;
                    bool first = syncVersion == 0;
                    syncVersion = s.version;
                    var paths = new List<string>();
                    if (s.changes != null) foreach (var ch in s.changes) paths.Add(ch.path);
                    bool cardFile = paths.Exists(p => cards.Exists(c => c.path == p));
                    if (!first && (s.reset || cardFile || (haveRoom && s.room != rev)) && !dirty && !saving) yield return LoadRoom();
                    if (paths.Count > 0 || s.reset) FilesChanged?.Invoke(paths);
                }
            }
        }

        // from the file explorer: a file becomes a card in the room (read = open it too)
        public void AddFile(string path, string kind, Vector3 at, bool read)
        {
            Show();
            var c = cards.Find(x => x.path == path);
            if (c == null)
            {
                c = MakeCard(null, kind, Name(path), "", kind.ToUpperInvariant());
                c.rid = NewId();
                c.fresh = true;
                c.path = path;
                Place(c, at);
                MarkDirty();
                StartCoroutine(SaveThenRefresh(c, read));
            }
            else
            {
                c.target = at; // already in the room: it comes to you
                MarkDirty();
                if (read) StartCoroutine(Read(c));
            }
            Hint();
        }

        // a new card waits for the server to fill in its name and preview, then opens if asked
        IEnumerator SaveThenRefresh(Card c, bool read)
        {
            while (loading || saving) yield return null;
            yield return Save();
            if (read && c.t != null) StartCoroutine(Read(c));
        }

        static string NewId()
        {
            const string abc = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
            var s = new char[8];
            for (int i = 0; i < s.Length; i++) s[i] = abc[Random.Range(0, abc.Length)];
            return new string(s);
        }

        static string Badge(Doc d)
        {
            var kind = (d.kind ?? "").ToUpperInvariant();
            var size = d.kind == "pdf" ? d.pages + " pages" : d.words + " words";
            return (string.IsNullOrEmpty(d.folder) ? "" : d.folder + " / ") + kind + "  " + size;
        }

        // ---------- cards ----------

        Card MakeCard(Doc doc, string kind, string title, string text, string badge)
        {
            var root = new GameObject("Doc " + title).transform;
            root.SetParent(transform, false);
            var paper = GameObject.CreatePrimitive(PrimitiveType.Quad);
            paper.name = "Paper";
            Destroy(paper.GetComponent<Collider>());
            paper.transform.SetParent(root, false);
            paper.transform.localScale = new Vector3(cardWidth, cardHeight, 1f);
            var mat = new Material(cardMaterial) { renderQueue = 3000 };
            mat.SetTexture("_BaseMap", paperTex);
            paper.GetComponent<MeshRenderer>().sharedMaterial = mat;
            var col = root.gameObject.AddComponent<BoxCollider>();
            col.size = new Vector3(cardWidth, cardHeight, 0.02f);

            var c = new Card
            {
                t = root, paper = paper.transform, mat = mat, col = col, doc = doc, kind = kind, size = new Vector2(cardWidth, cardHeight),
                head = MakeText(root, "Head", 0.0015f, cardTextMat),
                body = MakeText(root, "Body", 0.00105f, cardTextMat),
                tint = Tint(kind),
            };
            c.head.richText = c.body.richText = true;
            c.headMesh = c.head.GetComponent<MeshRenderer>();
            SetTexts(c, title, badge, text);
            root.gameObject.SetActive(shown);
            cards.Add(c);
            return c;
        }

        static Color Tint(string kind)
        {
            switch (kind)
            {
                case "pdf": return new Color(0.22f, 0.1f, 0.15f, 0.95f);
                case "answer": return new Color(0.17f, 0.11f, 0.3f, 0.95f);
                case "path": return new Color(0.27f, 0.1f, 0.3f, 0.95f);
                case "scene": return new Color(0.06f, 0.19f, 0.22f, 0.95f);
                case "info": return new Color(0.3f, 0.14f, 0.05f, 0.95f);
                case "image": return new Color(0.2f, 0.2f, 0.25f, 0.95f);
                case "note": return new Color(0.12f, 0.2f, 0.16f, 0.95f);
                default: return new Color(0.1f, 0.14f, 0.27f, 0.95f);
            }
        }

        void SetTexts(Card c, string title, string badge, string text)
        {
            c.title = title;
            c.badge = badge;
            if (c.doc == null) c.text = text;
            var sb = new System.Text.StringBuilder();
            sb.Append("<size=44><color=#8fb0e0>").Append(UiKit.Esc(Chained(c) + badge)).Append("</color></size>\n");
            int n = 0;
            foreach (var l in UiKit.Wrap(title, 22)) { if (++n > 3) { sb.Append("..."); break; } sb.Append("<b>").Append(UiKit.Esc(l)).Append("</b>\n"); }
            c.head.text = sb.ToString().TrimEnd();
            sb.Clear();
            n = 0;
            foreach (var l in UiKit.Wrap(text, 36)) { if (++n > 11) { sb.Append("..."); break; } sb.Append(UiKit.Esc(l)).Append('\n'); }
            c.body.text = sb.ToString().TrimEnd();
            c.body.color = new Color(0.8f, 0.85f, 0.95f, 1f);
        }

        string Chained(Card c)
        {
            int i = chain.IndexOf(c);
            return i < 0 ? "" : "CHAIN " + (i + 1) + "  ";
        }

        // save = the user took it out (tell the server); false = the server already doesnt have it
        void Remove(Card c, bool save = true)
        {
            if (c == null) return;
            ClearInspo(c);
            foreach (var child in c.children) { child.parent = null; if (child.link != null) { Destroy(child.link.gameObject); child.link = null; } }
            if (c.parent != null) c.parent.children.Remove(c);
            foreach (var other in cards) other.links.Remove(c);
            foreach (var w in c.wireLines) if (w != null) Destroy(w.gameObject);
            if (wireFrom == c) StopWire();
            chain.Remove(c);
            if (menuCard == c) CloseMenu();
            if (readerCard == c) CloseReader();
            if (c.link != null) Destroy(c.link.gameObject);
            cards.Remove(c);
            Destroy(c.t.gameObject);
            if (save && c.rid != null) { MarkDirty(); Hint(); }
        }
        // ---------- every frame ----------

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.dKey.wasPressedThisFrame) Toggle();
            if (!shown) return;
            Buttons();
            for (int i = 0; i < PinchRay.Hands.Count && i < 2; i++)
                Hands(PinchRay.Hands[i], i);
        }

        void Hands(PinchRay.Hand h, int i)
        {
            if (!h.tracked)
            {
                foreach (var c in cards) if (c.holder == h) c.holder = null;
                hovered[i] = null;
                return;
            }
            Card hit = null;
            var spot = Vector3.zero;
            float best = Mathf.Min(10f, h.uiDist);
            if (h.visible)
            {
                var ray = new Ray(h.origin, h.dir);
                foreach (var c in cards)
                    if (c.holder == null && c.col.Raycast(ray, out var rh, best)) { best = rh.distance; hit = c; spot = rh.point; }
            }
            hovered[i] = hit;
            if (hit != null)
            {
                h.hovering = true;
                h.point = spot;
                h.length = best;
                h.uiDist = best; // the ring cards behind it cant be aimed at
            }

            if (wireFrom != null && h.pinchDown)
            {
                // drawing a wire: a pinch on another card ties it, a pinch on the air stops
                h.pinchDown = false;
                if (hit != null && hit != wireFrom) TieWire(wireFrom, hit);
                else if (hit == null) StopWire();
                return;
            }
            if (h.pinchDown && hit != null)
            {
                h.pinchDown = false;
                hit.holder = h;
                hit.grabbedAt = Time.time;
                hit.grabPos = hit.t.position;
                var to = spot - h.origin;
                hit.dist = to.magnitude;
                hit.turn = Quaternion.FromToRotation(h.dir, to.normalized);
                hit.reach = Reach(h);
                hit.localHit = hit.t.InverseTransformPoint(spot);
                hit.group = null;
                if (hit.groupArmed) { hit.groupArmed = false; StartGroup(hit); }
            }
            if (h.pinchUp)
                foreach (var c in cards)
                {
                    if (c.holder != h) continue;
                    c.holder = null;
                    if (c.group != null) { EndGroup(c); MarkDirty(); continue; }
                    // quick pinch without moving it = a click
                    if (Time.time - c.grabbedAt < 0.35f && Vector3.Distance(c.t.position, c.grabPos) < 0.03f) ToggleMenu(c);
                    else { c.target = null; MarkDirty(); }
                }
            Tap(h, i);
        }

        // fingertip pressed on a card face (fingers open, not pinching)
        void Tap(PinchRay.Hand h, int i)
        {
            Card touched = null;
            bool near = false;
            if (!h.pinching && Vector3.Distance(h.tip, h.thumb) > 0.04f)
                foreach (var c in cards)
                {
                    if (c.holder != null) continue;
                    var local = c.t.InverseTransformPoint(h.tip);
                    float s = c.t.lossyScale.x;
                    if (Mathf.Abs(local.x) > c.size.x / 2f || Mathf.Abs(local.y) > c.size.y / 2f) continue;
                    if (Mathf.Abs(local.z * s) < tapDepth) touched = c;
                    if (Mathf.Abs(local.z * s) < 0.04f) near = true;
                }
            if (touched != null && !tapped[i])
            {
                tapped[i] = true;
                if (wireFrom != null) { if (touched != wireFrom) TieWire(wireFrom, touched); }
                else ToggleMenu(touched);
            }
            else if (!near) tapped[i] = false;
        }

        float Reach(PinchRay.Hand h) => Vector3.Distance(cam.transform.position, h.origin);

        // runs right before drawing (hands just updated), so a held card doesnt lag
        void HoldAll()
        {
            if (cam == null) return;
            foreach (var c in cards)
            {
                var h = c.holder;
                if (h == null || !h.tracked) continue;
                float d = Mathf.Max(0.15f, c.dist + (Reach(h) - c.reach) * pullGain);
                var spot = h.origin + (c.turn * h.dir) * d;
                Face(c.t, cam.transform.position, 1f);
                c.t.position += spot - c.t.TransformPoint(c.localHit);
                // pinch and hold still half a second: the whole connected group follows
                if (c.group == null && Time.time - c.grabbedAt > groupHold && Vector3.Distance(c.t.position, c.grabPos) < 0.025f) StartGroup(c);
                FollowGroup(c);
                h.holding = true;
                h.point = spot;
            }
        }

        void LateUpdate()
        {
            if (!shown || cam == null) return;
            var head = cam.transform.position;
            foreach (var c in cards)
            {
                bool lit = c.holder != null || c.inGroup || System.Array.IndexOf(hovered, c) >= 0 || menuCard == c || readerCard == c;
                c.glow = Mathf.MoveTowards(c.glow, lit ? 1f : 0f, Time.deltaTime * 8f);
                float k = 1f + 0.35f * c.glow + (chain.Contains(c) ? 0.25f : 0f);
                c.mat.SetColor("_BaseColor", new Color(Mathf.Min(1f, c.tint.r * k), Mathf.Min(1f, c.tint.g * k), Mathf.Min(1f, c.tint.b * k), c.tint.a));
                c.paper.localScale = new Vector3(c.size.x, c.size.y, 1f) * (1f + 0.04f * c.glow);
                if (c.holder == null && c.target.HasValue)
                {
                    // moved in the 2D canvas (or brought to you): glide there
                    c.t.position = Vector3.Lerp(c.t.position, c.target.Value, Time.deltaTime * 4f);
                    if (Vector3.Distance(c.t.position, c.target.Value) < 0.003f) { c.t.position = c.target.Value; c.target = null; }
                }
                if (c.holder == null) Face(c.t, head, Time.deltaTime * 4f);

                // the pile behind a book
                for (int s = 0; s < c.sheets.Count; s++)
                {
                    float o = (s + 1) * 0.007f;
                    c.sheets[s].localPosition = new Vector3(o, -o * 1.1f, (s + 1) * 0.004f);
                    c.sheets[s].localRotation = Quaternion.Euler(0f, 0f, (s % 2 == 0 ? -1f : 1.2f) * (0.8f + 0.3f * s));
                    c.sheets[s].localScale = new Vector3(c.size.x, c.size.y, 1f);
                }

                // title at the top, the text under it (pictures have none; a pdf shows its first page, the title goes under it)
                c.head.gameObject.SetActive(!c.image);
                c.body.gameObject.SetActive(!c.image && !c.cover);
                c.head.transform.localPosition = c.cover
                    ? new Vector3(-c.size.x / 2f, -c.size.y / 2f - 0.012f - c.sheets.Count * 0.005f, -0.002f)
                    : new Vector3(-c.size.x / 2f + Pad, c.size.y / 2f - Pad, -0.002f);
                float hh = c.headMesh.localBounds.size.y;
                c.body.transform.localPosition = new Vector3(-c.size.x / 2f + Pad, c.size.y / 2f - Pad - hh - 0.008f, -0.002f);

                if (c.parent != null)
                {
                    if (c.link == null) c.link = MakeLine("Link", new Color(0.4f, 0.85f, 1f, 0.7f), 0.003f);
                    c.link.enabled = true;
                    Curve(c.link, Edge(c.parent, c.t.position), Edge(c, c.parent.t.position), 0.06f);
                }
                // wires: hang a little, like real string
                while (c.wireLines.Count < c.links.Count) c.wireLines.Add(MakeLine("Wire", new Color(1f, 0.6f, 0.8f, 0.85f), 0.0035f));
                while (c.wireLines.Count > c.links.Count) { Destroy(c.wireLines[c.wireLines.Count - 1].gameObject); c.wireLines.RemoveAt(c.wireLines.Count - 1); }
                for (int w = 0; w < c.links.Count; w++)
                {
                    var to = c.links[w];
                    c.wireLines[w].enabled = to.t.gameObject.activeInHierarchy;
                    Curve(c.wireLines[w], Edge(c, to.t.position), Edge(to, c.t.position), 0.18f);
                }
            }
            DrawWireDraft();
            chainLine.enabled = chain.Count > 1;
            chainLine.positionCount = chain.Count;
            for (int i = 0; i < chain.Count; i++) chainLine.SetPosition(i, chain[i].t.position + chain[i].t.up * (chain[i].size.y / 2f + 0.01f));

            LayoutMenu();
            LayoutReader();
        }

        // a point on the card's edge towards `other`, so lines start at the paper, not in its middle
        static Vector3 Edge(Card c, Vector3 other)
        {
            var local = c.t.InverseTransformPoint(other);
            local.z = 0f;
            var half = new Vector2(c.size.x / 2f, c.size.y / 2f);
            if (local.sqrMagnitude < 0.0001f) return c.t.position;
            float k = Mathf.Min(half.x / Mathf.Max(0.0001f, Mathf.Abs(local.x)), half.y / Mathf.Max(0.0001f, Mathf.Abs(local.y)));
            return c.t.TransformPoint(local * Mathf.Min(1f, k));
        }

        // a line from a to b that sags down in the middle (sag = how much, per meter of length)
        static void Curve(LineRenderer l, Vector3 a, Vector3 b, float sag)
        {
            const int n = 16;
            l.positionCount = n;
            float drop = Vector3.Distance(a, b) * sag;
            for (int i = 0; i < n; i++)
            {
                float t = i / (n - 1f);
                l.SetPosition(i, Vector3.Lerp(a, b, t) + Vector3.down * (drop * 4f * t * (1f - t)));
            }
        }

        // ---------- wires ----------

        void StartWire(Card c)
        {
            CloseMenu();
            wireFrom = c;
            wireSince = Time.time;
        }

        void StopWire()
        {
            wireFrom = null;
            if (wireDraft != null) wireDraft.enabled = false;
            if (wireHint != null) wireHint.gameObject.SetActive(false);
        }

        // tie a to b, or untie them if they were tied already (either way round)
        void TieWire(Card a, Card b)
        {
            if (!a.links.Remove(b) && !b.links.Remove(a)) a.links.Add(b);
            StopWire();
            MarkDirty();
        }

        int WireCount(Card c)
        {
            int n = c.links.Count;
            foreach (var o in cards) if (o != c && o.links.Contains(c)) n++;
            return n;
        }

        void CutWires(Card c)
        {
            c.links.Clear();
            foreach (var o in cards) o.links.Remove(c);
            CloseMenu();
            MarkDirty();
        }

        // the string from the card to where your hand points (right hand first), with the hint above the card
        void DrawWireDraft()
        {
            if (wireFrom == null || wireFrom.t == null) { if (wireFrom != null) StopWire(); return; }
            if (Time.time - wireSince > 30f) { StopWire(); return; }
            PinchRay.Hand h = null;
            for (int i = PinchRay.Hands.Count - 1; i >= 0; i--)
                if (PinchRay.Hands[i].tracked && PinchRay.Hands[i].visible) { h = PinchRay.Hands[i]; if (!h.left) break; }
            if (h == null) { wireDraft.enabled = false; return; }
            int hi = PinchRay.Hands.IndexOf(h);
            var target = hi >= 0 && hi < 2 && hovered[hi] != null && hovered[hi] != wireFrom ? hovered[hi] : null;
            var end = target != null ? Edge(target, wireFrom.t.position) : h.origin + h.dir * Mathf.Min(1.2f, h.length > 0f ? h.length : 0.6f);
            wireDraft.enabled = true;
            Curve(wireDraft, Edge(wireFrom, end), end, target != null ? 0.18f : 0.05f);
            wireHint.gameObject.SetActive(true);
            var top = wireFrom.t.position + wireFrom.t.up * (wireFrom.size.y * wireFrom.t.lossyScale.y / 2f + 0.02f);
            wireHint.transform.position = top;
            wireHint.transform.rotation = wireFrom.t.rotation;
        }

        // turns the card to face you, flat (k = 1 at once)
        static void Face(Transform t, Vector3 head, float k)
        {
            var look = Flat(t.position - head);
            if (look.sqrMagnitude > 0.001f) t.rotation = Quaternion.Slerp(t.rotation, Quaternion.LookRotation(look), Mathf.Clamp01(k));
        }

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 0.0001f ? v.normalized : Vector3.forward;
        }

        // ---------- dropdown ----------

        void ToggleMenu(Card c)
        {
            if (Time.time - lastToggle < 0.3f) return;
            lastToggle = Time.time;
            if (menuCard == c) { CloseMenu(); return; }
            // a pdf: the pile opens into the book, with its chapters (the book's Menu button gives the dropdown)
            if (book != null && c.doc != null && c.doc.kind == "pdf") { OpenBook(c); return; }
            OpenMenu(c);
        }

        // the card goes away while you read it, Close in the book brings it back
        void OpenBook(Card c)
        {
            CloseMenu();
            c.t.gameObject.SetActive(false);
            if (c.link != null) c.link.enabled = false;
            book.Open(c.doc, c.t, () => { if (c.t != null && shown) c.t.gameObject.SetActive(true); });
        }

        Card ByDoc(DocCards.Doc d) => d == null ? null : cards.Find(x => x.doc != null && x.doc.id == d.id);

        // from the book: the card's dropdown
        public void OpenMenuFor(Doc d)
        {
            var c = ByDoc(d);
            if (c != null) OpenMenu(c);
        }

        // from the book: its chapters around you as cards
        public void LayOutChapters(Doc d)
        {
            var c = ByDoc(d);
            if (c != null) StartCoroutine(Scenes(c, null));
        }

        void OpenMenu(Card c)
        {
            CloseMenu();
            menuCard = c;
            menuRoot = new GameObject("Doc Menu").transform;
            menuRoot.SetParent(transform, false);
            bool text = !c.image && c.kind != "inspo" && (c.doc != null || (c.path == null && c.kind != "info"));
            // a long text can open as a book too (a pdf opens straight away when tapped, see ToggleMenu)
            bool longDoc = c.doc != null && (c.doc.kind == "pdf" || c.doc.words > 1500);
            if (book != null && longDoc) AddButton(menuButtons, menuRoot, "Open book", b => OpenBook(c));
            if (c.kind == "path" && c.parent != null) AddButton(menuButtons, menuRoot, "Follow this path", b => FollowPath(c));
            if (text || c.kind == "info") AddButton(menuButtons, menuRoot, "Read", b => StartCoroutine(Read(c)));
            if (c.doc != null) AddButton(menuButtons, menuRoot, c.doc.kind == "pdf" ? "Chapters as cards" : "Scenes", b => StartCoroutine(Scenes(c, b)));
            if (c.path == null && c.rid != null) AddButton(menuButtons, menuRoot, "Save as note", b => StartCoroutine(SaveAsNote(c, b)));
            if (c.rid != null) AddButton(menuButtons, menuRoot, "Draw a wire", b => StartWire(c));
            int linked = Connected(c).Count - 1;
            if (linked > 0) AddButton(menuButtons, menuRoot, "Move group (" + (linked + 1) + ")", b => { c.groupArmed = true; CloseMenu(); });
            int wires = WireCount(c);
            if (wires > 0) AddButton(menuButtons, menuRoot, "Cut wires (" + wires + ")", b => CutWires(c));
            if (text)
                AddButton(menuButtons, menuRoot, chain.Contains(c) ? "Remove from chain" : "Add to chain", b => ChainToggle(c));
            if (!found || menu == null) AddButton(menuButtons, menuRoot, "AI: no server", null).off = true;
            else if (!menu.ai) AddButton(menuButtons, menuRoot, "AI off: no key", null).off = true;
            else if (text)
                foreach (var a in menu.actions ?? new Act[0])
                {
                    if (a.needsText) continue; // needs typing, no keyboard yet
                    var act = a;
                    int n = chain.Contains(c) ? chain.Count : 1;
                    AddButton(menuButtons, menuRoot, a.label + (n > 1 ? " (" + n + ")" : ""), b => StartCoroutine(RunAi(c, act, b)));
                }
            if (text && burst != null) AddButton(menuButtons, menuRoot, "Inspiration images", b => StartCoroutine(Inspire(c, b)));
            int pics = c.children.FindAll(x => x.kind == "inspo").Count;
            if (pics > 0) AddButton(menuButtons, menuRoot, "Clear pictures (" + pics + ")", b => { ClearInspo(c); CloseMenu(); });
            if (c.kind == "inspo")
            {
                AddButton(menuButtons, menuRoot, "Keep in room", b => StartCoroutine(Keep(c, b)));
                if (burst != null) AddButton(menuButtons, menuRoot, "More like this", b => { burst.LoadQuery("/api/storypinner/similar?limit=40&id=" + c.inspo); CloseMenu(); });
                AddButton(menuButtons, menuRoot, "Not this one", b => Remove(c, false));
            }
            if (c.rid != null) AddButton(menuButtons, menuRoot, "Remove from room", b => Remove(c));
            AddButton(menuButtons, menuRoot, "Close", b => CloseMenu());
            menuStatus = MakeText(menuRoot, "Status", 0.0011f, uiTextMat);
            Status(c.kind == "inspo" && !string.IsNullOrEmpty(c.query) ? "Found for: " + c.query : "");
        }

        void CloseMenu()
        {
            menuButtons.Clear();
            if (menuRoot != null) Destroy(menuRoot.gameObject);
            menuRoot = null;
            menuCard = null;
        }

        void Status(string s)
        {
            if (menuStatus == null) return;
            menuStatus.text = string.Join("\n", UiKit.Wrap(s, 30));
        }

        void LayoutMenu()
        {
            if (menuRoot == null) return;
            if (menuCard == null || menuCard.t == null || !menuCard.t.gameObject.activeInHierarchy) { CloseMenu(); return; }
            var t = menuCard.t;
            float s = t.lossyScale.x, halfW = menuCard.size.x * s / 2f, halfH = menuCard.size.y * s / 2f;
            menuRoot.SetPositionAndRotation(t.position, t.rotation);
            float y = halfH - BtnH / 2f;
            foreach (var b in menuButtons)
            {
                ui.Place(b, new Vector3(halfW + Gap + BtnW / 2f, y, -0.004f));
                y -= BtnH + 0.008f;
            }
            if (menuStatus != null) menuStatus.transform.localPosition = new Vector3(halfW + Gap, y + BtnH / 2f - 0.004f, -0.005f);
        }

        // one of the 3 paths: keep it, the other branches leave the room (their notes stay on the pc),
        // the card it grew from and this path go in the chain, so Continue text goes on from here
        void FollowPath(Card c)
        {
            var from = c.parent;
            foreach (var sib in new List<Card>(from.children))
                if (sib != c && sib.kind == "path") Remove(sib);
            if (!chain.Contains(from)) chain.Add(from);
            chain.Remove(c);
            chain.Add(c);
            c.kind = "answer";
            c.badge = "CHOSEN PATH";
            RedrawAll();
            MarkDirty();
            OpenMenu(c); // the dropdown stays on the chosen path: Continue text, 3 paths again...
        }

        void ChainToggle(Card c)
        {
            if (!chain.Remove(c)) chain.Add(c);
            RedrawAll();
            CloseMenu();
            MarkDirty();
        }

        // a text card (scene, answer, note from the canvas) becomes a .md file in Notes: on the pc, in Obsidian, synced
        IEnumerator SaveAsNote(Card c, UiButton b)
        {
            b.label.text = "Saving...";
            b.off = true;
            var note = new NoteRequest
            {
                dir = "Notes",
                name = string.IsNullOrEmpty(c.title) ? "Note" : c.title,
                text = (string.IsNullOrEmpty(c.title) ? "" : "# " + c.title + "\n\n") + (c.text ?? ""),
            };
            using (var req = Http.Post(server + "/api/files/text", note, 20))
            {
                yield return req.SendWebRequest();
                if (!Http.Ok(req)) { Restore(b, "Save as note", Http.ErrorOf(req)); yield break; }
                c.path = JsonUtility.FromJson<Saved>(req.downloadHandler.text).path;
            }
            CloseMenu();
            while (saving) yield return null;
            yield return Save(); // the server fills in its name and preview
        }

        // ---------- reader ----------

        IEnumerator Read(Card c)
        {
            CloseMenu();
            OpenReader(c);
            string text = c.text;
            if (c.doc != null)
            {
                readerText.text = "Loading...";
                using (var req = UnityWebRequest.Get(server + "/api/docs/" + c.doc.id))
                {
                    req.timeout = 60;
                    yield return req.SendWebRequest();
                    if (readerCard != c) yield break;
                    if (!Http.Ok(req)) { readerText.text = "Cant read it: " + Http.ErrorOf(req); yield break; }
                    text = JsonUtility.FromJson<Full>(req.downloadHandler.text).text;
                }
            }
            // wrap every paragraph, keep the empty lines between them, then cut into pages
            var lines = new List<string>();
            foreach (var para in (text ?? "").Replace("\r", "").Split('\n'))
            {
                if (para.Trim().Length == 0) { if (lines.Count > 0 && lines[lines.Count - 1] != "") lines.Add(""); continue; }
                lines.AddRange(UiKit.Wrap(para.TrimStart('#', ' '), ReaderChars));
            }
            pages.Clear();
            for (int i = 0; i < lines.Count; i += ReaderLines)
                pages.Add(string.Join("\n", lines.GetRange(i, Mathf.Min(ReaderLines, lines.Count - i))).Trim('\n'));
            if (pages.Count == 0) pages.Add("(empty)");
            ShowPage(0);
        }

        void OpenReader(Card c)
        {
            CloseReader();
            readerCard = c;
            readerRoot = new GameObject("Reader").transform;
            readerRoot.SetParent(transform, false);
            var p = GameObject.CreatePrimitive(PrimitiveType.Quad);
            p.name = "Reader Panel";
            Destroy(p.GetComponent<Collider>());
            p.transform.SetParent(readerRoot, false);
            var mat = new Material(cardMaterial) { renderQueue = 3350 };
            mat.SetTexture("_BaseMap", HandBar.RoundedRect(256, 256, 18, Color.white));
            mat.SetColor("_BaseColor", new Color(0.05f, 0.07f, 0.14f, 0.92f));
            p.GetComponent<MeshRenderer>().sharedMaterial = mat;
            readerPanel = p.transform;
            readerText = MakeText(readerRoot, "Reader Text", 0.00115f, uiTextMat);
            readerText.text = "";
            readerPageLabel = MakeText(readerRoot, "Page", 0.001f, uiTextMat);
            readerPageLabel.anchor = TextAnchor.LowerRight;
            readerPageLabel.color = new Color(0.56f, 0.69f, 0.88f, 1f);
            AddButton(readerButtons, readerRoot, "<", b => ShowPage(page - 1), new Vector2(0.06f, BtnH));
            AddButton(readerButtons, readerRoot, ">", b => ShowPage(page + 1), new Vector2(0.06f, BtnH));
            AddButton(readerButtons, readerRoot, "Close", b => CloseReader(), new Vector2(0.09f, BtnH));
            // a scene of a book: walk the chain from the reader
            var before = c.kind == "scene" && c.parent != null && c.parent.kind == "scene" ? c.parent : null;
            var after = c.kind == "scene" ? c.children.Find(x => x.kind == "scene") : null;
            if (before != null) AddButton(readerButtons, readerRoot, "Prev scene", b => StartCoroutine(Read(before)), new Vector2(0.11f, BtnH));
            if (after != null) AddButton(readerButtons, readerRoot, "Next scene", b => StartCoroutine(Read(after)), new Vector2(0.11f, BtnH));
        }

        void ShowPage(int n)
        {
            if (readerText == null || pages.Count == 0) return;
            page = Mathf.Clamp(n, 0, pages.Count - 1);
            readerText.text = UiKit.Esc(pages[page]);
            readerPageLabel.text = (page + 1) + " / " + pages.Count;
        }

        void CloseReader()
        {
            readerButtons.Clear();
            if (readerRoot != null) Destroy(readerRoot.gameObject);
            readerRoot = null;
            readerCard = null;
            pages.Clear();
        }

        void LayoutReader()
        {
            if (readerRoot == null) return;
            if (readerCard == null || readerCard.t == null || !readerCard.t.gameObject.activeInHierarchy) { CloseReader(); return; }
            var t = readerCard.t;
            float s = t.lossyScale.x, halfW = readerCard.size.x * s / 2f, halfH = readerCard.size.y * s / 2f;
            readerRoot.SetPositionAndRotation(t.position, t.rotation);
            float h = Mathf.Max(0.12f, readerText.GetComponent<MeshRenderer>().localBounds.size.y + 2f * Pad + 0.02f);
            float x0 = halfW + Gap;
            readerPanel.localPosition = new Vector3(x0 + ReaderW / 2f, halfH - h / 2f, -0.003f);
            readerPanel.localScale = new Vector3(ReaderW, h, 1f);
            readerText.transform.localPosition = new Vector3(x0 + Pad, halfH - Pad, -0.005f);
            readerPageLabel.transform.localPosition = new Vector3(x0 + ReaderW - Pad, halfH - h + Pad * 0.7f, -0.005f);
            float y = halfH - h - BtnH / 2f - 0.008f, x = x0;
            foreach (var b in readerButtons)
            {
                ui.Place(b, new Vector3(x + b.size.x / 2f, y, -0.004f));
                x += b.size.x + 0.008f;
            }
        }

        // ---------- scenes (the book as a chain) ----------

        IEnumerator Scenes(Card c, UiButton b)
        {
            if (b != null) { b.label.text = "Cutting..."; b.off = true; }
            using (var req = UnityWebRequest.Get(server + "/api/docs/" + c.doc.id + "/scenes"))
            {
                req.timeout = 60;
                yield return req.SendWebRequest();
                if (!Http.Ok(req)) { Restore(b, "Scenes", Http.ErrorOf(req)); yield break; }
                var list = JsonUtility.FromJson<SceneList>(req.downloadHandler.text);
                foreach (var old in c.children.FindAll(x => x.kind == "scene")) Remove(old);
                CloseMenu();
                if (list?.scenes == null) yield break;
                // the book as a path through the room: the scenes go round you on a circle as far away as the card,
                // starting under it and going to your right, a row of 12 then the next row under it,
                // each tied to the one before, so you walk (turn) through the story in order
                var head = cam.transform.position;
                var flat = c.t.position - head;
                flat.y = 0f;
                float radius = Mathf.Max(0.9f, flat.magnitude), a0 = Mathf.Atan2(flat.x, flat.z);
                float step = (cardWidth * 0.8f + 0.035f) / radius;
                Card prev = c;
                int n = Mathf.Min(maxScenes, list.scenes.Length);
                for (int i = 0; i < n; i++)
                {
                    var s = list.scenes[i];
                    var sc = MakeCard(null, "scene", s.title, s.text, $"SCENE {i + 1} / {list.scenes.Length}  {s.words} words");
                    sc.t.localScale = Vector3.one * 0.8f;
                    sc.rid = NewId();
                    sc.fresh = true;
                    sc.parent = prev;
                    prev.children.Add(sc);
                    int row = i / scenesPerRow, col = i % scenesPerRow;
                    float a = a0 + step * col;
                    sc.t.position = new Vector3(head.x + Mathf.Sin(a) * radius, c.t.position.y - 0.27f - 0.25f * row, head.z + Mathf.Cos(a) * radius);
                    Face(sc.t, head, 1f);
                    prev = sc;
                }
                MarkDirty();
            }
        }

        // ---------- AI ----------

        // ---------- inspiration images ----------
        // 1. this server turns the text into 3 short picture descriptions (the model, else the main words)
        // 2. Soft Shape looks for them in your image library with its local CLIP model (+ tags), a varied set
        // 3. they fan out around the card. Tap one: Keep in room (saved as Inspiration/<name>.jpg, tied to the card),
        //    More like this (the ring), Not this one
        IEnumerator Inspire(Card c, UiButton b)
        {
            b.label.text = "Reading...";
            b.off = true;
            Status("Reading the text...");
            var body = JsonUtility.ToJson(new AiRequest { ids = c.doc != null ? new[] { c.doc.id } : new string[0], text = c.doc != null ? null : c.title + "\n\n" + c.text });
            const string label = "Inspiration images";
            Queries q;
            using (var req = Http.Json(server + "/api/inspire", "POST", body, 90))
            {
                yield return req.SendWebRequest();
                if (!Http.Ok(req)) { Restore(b, label, Http.ErrorOf(req)); yield break; }
                q = JsonUtility.FromJson<Queries>(req.downloadHandler.text);
            }
            if (q?.queries == null || q.queries.Length == 0) { Restore(b, label, "Nothing to look for in this text"); yield break; }
            var texts = new List<string>();
            foreach (var x in q.queries) texts.Add(x.text);
            b.label.text = "Looking...";
            Status("Looking in your pictures for:\n" + string.Join("\n", texts));
            InspoList pictures;
            using (var req = UnityWebRequest.Get(burst.server + "/api/storypinner/inspire?limit=" + inspirationCount + "&q=" + UnityWebRequest.EscapeURL(string.Join("|", texts))))
            {
                req.timeout = 90;
                yield return req.SendWebRequest();
                if (!Http.Ok(req)) { Restore(b, label, "Soft Shape: " + Http.ErrorOf(req)); yield break; }
                pictures = JsonUtility.FromJson<InspoList>(req.downloadHandler.text);
            }
            if (menuCard == c) CloseMenu();
            ClearInspo(c);
            if (pictures?.cards == null || pictures.cards.Length == 0) yield break;
            // a fan around the card, on the side away from its other children (paths and answers go right)
            int n = pictures.cards.Length;
            var right = c.t.right;
            for (int i = 0; i < n; i++)
            {
                var f = pictures.cards[i];
                var nc = MakeCard(null, "inspo", "", "", "");
                nc.inspo = f.id;
                nc.query = f.query;
                var qi = System.Array.FindIndex(q.queries, x => x.text == f.query);
                nc.queryTitle = qi >= 0 ? q.queries[qi].title : "";
                nc.parent = c;
                c.children.Add(nc);
                float a = Mathf.Lerp(105f, 255f, n > 1 ? i / (float)(n - 1) : 0.5f) * Mathf.Deg2Rad;
                float r = 0.36f + (i % 2) * 0.1f;
                nc.t.position = c.t.position + (right * Mathf.Cos(a) * 1.35f + Vector3.up * Mathf.Sin(a)) * r;
                nc.t.rotation = c.t.rotation;
                nc.size = new Vector2(cardHeight * 0.75f * Mathf.Clamp(f.aspect, 0.4f, 2f), cardHeight * 0.75f);
                nc.col.size = new Vector3(nc.size.x, nc.size.y, 0.02f);
                nc.image = true;
                StartCoroutine(LoadFace(nc, burst.server + f.image, 30, Color.white, 2f, null, cardHeight * 0.75f));
            }
        }

        void ClearInspo(Card c)
        {
            foreach (var x in new List<Card>(c.children)) if (x.kind == "inspo") Remove(x, false);
        }

        // the picture goes into the shared folder (Inspiration/), and stays in the room tied to its card
        IEnumerator Keep(Card c, UiButton b)
        {
            b.label.text = "Saving...";
            b.off = true;
            var title = string.IsNullOrEmpty(c.queryTitle) ? (c.parent != null ? c.parent.title : "Inspiration") : c.queryTitle;
            using (var req = Http.Post(server + "/api/inspire/keep", new KeepRequest { image = c.inspo, title = title }, 60))
            {
                yield return req.SendWebRequest();
                if (!Http.Ok(req)) { Restore(b, "Keep in room", Http.ErrorOf(req)); yield break; }
                var saved = JsonUtility.FromJson<Saved>(req.downloadHandler.text);
                if (c.t == null) yield break;
                c.kind = "image";
                c.path = saved.path;
                c.imageStamp = saved.modified;
                c.rid = NewId();
                c.fresh = true;
                c.query = null;
                if (menuCard == c) CloseMenu();
                MarkDirty();
                Hint();
            }
        }

        IEnumerator RunAi(Card c, Act a, UiButton b)
        {
            var group = chain.Contains(c) && chain.Count > 1 ? new List<Card>(chain) : new List<Card> { c };
            var ids = new List<string>();
            var text = new System.Text.StringBuilder();
            foreach (var g in group)
                if (g.doc != null) ids.Add(g.doc.id);
                else if (!string.IsNullOrEmpty(g.text)) text.Append(g.title).Append("\n\n").Append(g.text).Append("\n\n");
            var body = JsonUtility.ToJson(new AiRequest { action = a.id, ids = ids.ToArray(), text = text.ToString(), save = true });

            b.label.text = "Working...";
            b.off = true;
            Status("Asking the model...");
            using (var req = Http.Json(server + "/api/ai", "POST", body, 150))
            {
                yield return req.SendWebRequest();
                if (!Http.Ok(req)) { Restore(b, a.label, Http.ErrorOf(req)); yield break; }
                var ans = JsonUtility.FromJson<Answer>(req.downloadHandler.text);
                if (menuCard == c) CloseMenu();
                if (ans?.results == null) yield break;
                // answers in a column (two when there are more than 3) to the right of the card;
                // 3 paths fan out from it like branches (the middle one furthest out)
                var right = c.t.right;
                int n = ans.results.Length, rows = Mathf.Min(3, n);
                bool paths = a.id == "paths" && n > 1;
                for (int i = 0; i < n; i++)
                {
                    var r = ans.results[i];
                    var title = string.IsNullOrEmpty(r.title) ? ans.label : r.title;
                    Doc d = string.IsNullOrEmpty(r.doc) ? null
                        : new Doc { id = r.doc, name = title, kind = "md", folder = "Notes", preview = r.text, words = r.text.Split(' ').Length };
                    var nc = MakeCard(d, paths ? "path" : "answer", title, r.text,
                        paths ? "PATH " + (i + 1) + " / " + n : (ans.label ?? a.label).ToUpperInvariant() + (n > 1 ? "  " + (i + 1) + " / " + n : ""));
                    nc.rid = NewId();
                    nc.fresh = true;
                    nc.path = string.IsNullOrEmpty(r.path) ? null : r.path;
                    if (d != null) nc.text = r.text;
                    nc.parent = c;
                    c.children.Add(nc);
                    if (paths)
                    {
                        float k = (n - 1) / 2f - i; // +1 up, 0 middle, -1 down
                        nc.t.position = c.t.position + right * (0.36f + 0.08f * (1f - Mathf.Abs(k))) + Vector3.up * (0.3f * k);
                    }
                    else
                    {
                        int col = i / 3, row = i % 3;
                        nc.t.position = c.t.position + right * (0.29f + col * 0.23f) + Vector3.up * (0.29f * ((rows - 1) / 2f - row));
                    }
                    nc.t.rotation = c.t.rotation;
                }
                MarkDirty();
            }
        }

        // ---------- buttons (dropdown + reader) ----------

        UiButton AddButton(List<UiButton> list, Transform parent, string label, System.Action<UiButton> click, Vector2 size = default)
            => ui.Button(list, parent, label, click, size == default ? new Vector2(BtnW, BtnH) : size);

        // ray on a button + pinch = click, fingertip on a button = click
        void Buttons()
        {
            live.Clear();
            if (menuRoot != null) live.AddRange(menuButtons);
            if (readerRoot != null) live.AddRange(readerButtons);
            ui.Handle(live, null);
        }

        // a job that failed: its button can be pressed again, the error shows under the menu
        void Restore(UiButton b, string label, string error)
        {
            if (b != null) { b.label.text = label; b.off = false; }
            Status(error);
        }

        // ---------- small helpers ----------

        TextMesh MakeText(Transform parent, string name, float size, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var tm = go.AddComponent<TextMesh>();
            tm.font = font;
            tm.fontSize = 64;
            tm.characterSize = size;
            tm.anchor = TextAnchor.UpperLeft;
            tm.alignment = TextAlignment.Left;
            tm.color = Color.white;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return tm;
        }

        LineRenderer MakeLine(string name, Color color, float width)
        {
            var l = new GameObject(name).AddComponent<LineRenderer>();
            l.transform.SetParent(transform, false);
            l.positionCount = 2;
            l.useWorldSpace = true;
            l.sharedMaterial = lineMaterial;
            l.startColor = l.endColor = color;
            l.startWidth = l.endWidth = width;
            l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            l.receiveShadows = false;
            l.enabled = false;
            return l;
        }

    }
}
