using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

namespace Storypinner
{
    // reading a book in the room: opens in front of you when you tap a pdf (or Open book on any long text)
    // - left: the chapters, found by the server (the pdf's own table of contents, else "Chapter 3" pages,
    //   else 10 pages at a time; a .md/.txt: its headings). tap one to jump there; the one you are in is lit
    // - right: the real page as a picture (pdf), sharp enough to read at arm's length
    // - turn pages: < >, or tap / pinch the right half of the page (next) or the left half (back),
    //   or pinch the page and swipe it sideways
    // - Text: the page as plain text (bigger letters), A- A+: the whole book smaller / bigger, Here: back in front of you
    // - the pile you tapped opens into the book (the card is away while you read, Close brings it back);
    //   Menu: the card's own menu (AI, wires...), Cards: the chapters laid around you as cards
    // - it remembers the page you were on, per book
    [DefaultExecutionOrder(-154)] // after PinchRay, before DocCards: a pinch on the book doesnt grab a card behind it
    public class BookReader : MonoBehaviour
    {
        public DocCards docs;
        public Material material;            // Storypinner/Card
        public Material textMaterial;        // Storypinner/Text
        public float distance = 0.62f;
        public int pageSize = 1400;          // pixels, longest side of a page picture
        const float ListW = 0.17f, PageW = 0.36f, Pad = 0.012f, RowH = 0.027f, BtnH = 0.028f;
        const int Rows = 14, TextChars = 62, TextLines = 34;

        [System.Serializable] class Chapter { public int index, page, pages, words; public string title; }
        [System.Serializable] class ChapterList { public string from; public Chapter[] chapters; }
        [System.Serializable] class PageText { public string text; }
        [System.Serializable] class Scene { public string title, text; }
        [System.Serializable] class SceneList { public Scene[] scenes; }

        UiKit ui;
        Transform root, panel, pageQuad;
        Material pageMat;
        BoxCollider pageCol;
        TextMesh title, status, pageLabel, textView;
        readonly List<UiButton> rows = new List<UiButton>(), tools = new List<UiButton>();
        readonly List<Collider> blockers = new List<Collider>();
        UiButton textBtn, menuBtn, cardsBtn;
        System.Action closed;                // the card comes back
        DocCards.Doc doc;
        Chapter[] chapters = new Chapter[0];
        readonly List<string> textPages = new List<string>(); // .md/.txt: the whole text cut into pages
        readonly List<int> chapterAt = new List<int>();       // .md/.txt: first text page of each chapter
        readonly Dictionary<int, Texture2D> cache = new Dictionary<int, Texture2D>();
        int page = 1, pages = 1, listTop, want;
        bool open, textMode, pdf;
        float scale = 1f, aspect = 0.707f;
        Camera cam;
        // page turning with the hands
        readonly bool[] tapped = new bool[2];
        PinchRay.Hand swiper;
        float swipeX, swipeAt;

        public bool IsOpen => open;
        public string DocId => doc?.id;

        void Start()
        {
            cam = Camera.main;
            ui = new UiKit(material, textMaterial);
            root = new GameObject("Book").transform;
            root.SetParent(transform, false);
            panel = ui.Quad(root, "Book Panel", HandBar.RoundedRect(256, 256, 16, Color.white), 3350, new Color(0.04f, 0.05f, 0.1f, 0.94f));
            var box = panel.gameObject.AddComponent<BoxCollider>();
            box.size = new Vector3(1f, 1f, 0.01f);
            blockers.Add(box);
            pageQuad = ui.Quad(root, "Book Page", Texture2D.whiteTexture, 3355, Color.white);
            pageMat = pageQuad.GetComponent<MeshRenderer>().sharedMaterial;
            pageCol = pageQuad.gameObject.AddComponent<BoxCollider>();
            pageCol.size = new Vector3(1f, 1f, 0.01f);
            title = ui.Text(root, "Book Title", 0.0013f);
            status = ui.Text(root, "Book Status", 0.001f);
            status.color = new Color(0.6f, 0.7f, 0.9f, 1f);
            pageLabel = ui.Text(root, "Book Page Label", 0.0011f, TextAnchor.MiddleCenter);
            textView = ui.Text(root, "Book Text", 0.00098f);
            textView.color = new Color(0.9f, 0.92f, 0.97f, 1f);
            for (int i = 0; i < Rows; i++)
            {
                var r = ui.Button(rows, root, "", b => JumpTo((Chapter)b.data), new Vector2(ListW, RowH - 0.004f), true);
                r.color = new Color(0.09f, 0.12f, 0.22f, 0.95f);
                r.label.characterSize = 0.001f;
            }
            var s = new Vector2(0.045f, BtnH);
            ui.Button(tools, root, "<", b => Turn(-1), s);
            ui.Button(tools, root, ">", b => Turn(1), s);
            textBtn = ui.Button(tools, root, "Text", b => { textMode = !textMode; Show(page); }, new Vector2(0.06f, BtnH));
            ui.Button(tools, root, "A-", b => scale = Mathf.Max(0.7f, scale - 0.15f), s);
            ui.Button(tools, root, "A+", b => scale = Mathf.Min(1.9f, scale + 0.15f), s);
            ui.Button(tools, root, "Here", b => PlaceInFront(), new Vector2(0.06f, BtnH));
            var close = ui.Button(tools, root, "Close", b => Hide(), new Vector2(0.07f, BtnH));
            close.color = new Color(0.3f, 0.33f, 0.45f, 0.95f);
            ui.Button(tools, root, "^", b => { listTop = Mathf.Max(0, listTop - Rows); DrawList(); }, new Vector2(0.04f, BtnH));
            ui.Button(tools, root, "v", b => { listTop = Mathf.Min(Mathf.Max(0, chapters.Length - Rows), listTop + Rows); DrawList(); }, new Vector2(0.04f, BtnH));
            menuBtn = ui.Button(null, root, "Menu", b => { var d = doc; Hide(); docs.OpenMenuFor(d); }, new Vector2(0.06f, BtnH));
            cardsBtn = ui.Button(null, root, "Cards", b => { var d = doc; Hide(); docs.LayOutChapters(d); }, new Vector2(0.07f, BtnH));
            root.gameObject.SetActive(false);
        }

        // ---------- opening ----------

        // from = the card you tapped: the book opens where it is (if it is near you), onClose = the card comes back
        public void Open(DocCards.Doc d, Transform from = null, System.Action onClose = null)
        {
            if (d == null) return;
            if (open && doc != null && doc.id == d.id) { PlaceInFront(); return; }
            if (open) Hide();
            Clear();
            closed = onClose;
            doc = d;
            pdf = d.kind == "pdf";
            textMode = !pdf;
            pages = pdf ? Mathf.Max(1, d.pages) : 1;
            page = Mathf.Clamp(PlayerPrefs.GetInt("book:" + d.id, 1), 1, pages);
            open = true;
            root.gameObject.SetActive(true);
            PlaceInFront();
            if (from != null)
            {
                var head = cam.transform.position;
                var flat = from.position - head; flat.y = 0f;
                if (flat.magnitude < 1.1f)
                {
                    // the top of the book just over the card, facing you, not closer than half a meter
                    var dir = flat.sqrMagnitude > 0.001f ? flat.normalized : root.forward;
                    var p = head + dir * Mathf.Max(0.5f, flat.magnitude);
                    root.position = new Vector3(p.x, from.position.y + 0.26f, p.z);
                    root.rotation = Quaternion.LookRotation(dir);
                }
            }
            title.text = "<b>" + UiKit.Esc(Short(d.name, 44)) + "</b>";
            status.text = "Finding the chapters...";
            StartCoroutine(Load());
        }

        public void Hide()
        {
            open = false;
            Clear();
            root.gameObject.SetActive(false);
            var c = closed;
            closed = null;
            c?.Invoke();
        }

        void Clear()
        {
            StopAllCoroutines();
            foreach (var t in cache.Values) if (t != null) Destroy(t);
            cache.Clear();
            chapters = new Chapter[0];
            textPages.Clear();
            chapterAt.Clear();
            listTop = 0;
            swiper = null;
        }

        void PlaceInFront()
        {
            var head = cam.transform;
            var fwd = head.forward; fwd.y = 0f;
            fwd = fwd.sqrMagnitude > 0.01f ? fwd.normalized : Vector3.forward;
            root.position = head.position + fwd * distance + Vector3.up * 0.2f; // the top of the book a bit over your eyes
            root.rotation = Quaternion.LookRotation(fwd);
        }

        IEnumerator Load()
        {
            using (var req = UnityWebRequest.Get(docs.server + "/api/docs/" + doc.id + "/chapters"))
            {
                req.timeout = 90; // a big pdf is read the first time
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) { status.text = "No chapters: " + Http.ErrorOf(req); yield break; }
                var c = JsonUtility.FromJson<ChapterList>(req.downloadHandler.text);
                chapters = c?.chapters ?? new Chapter[0];
                status.text = chapters.Length + " chapters" + (c?.from == "outline" ? " (its table of contents)" : c?.from == "headings" ? " (found in the pages)" : c?.from == "pages" ? " (10 pages each)" : "");
            }
            if (!pdf)
            {
                // a .md/.txt: its chapters with their text, cut into pages
                using (var req = UnityWebRequest.Get(docs.server + "/api/docs/" + doc.id + "/scenes?words=2500"))
                {
                    req.timeout = 60;
                    yield return req.SendWebRequest();
                    if (req.result != UnityWebRequest.Result.Success) { status.text = Http.ErrorOf(req); yield break; }
                    foreach (var sc in JsonUtility.FromJson<SceneList>(req.downloadHandler.text)?.scenes ?? new Scene[0])
                    {
                        chapterAt.Add(textPages.Count);
                        var lines = new List<string> { "<b>" + UiKit.Esc(sc.title) + "</b>", "" };
                        foreach (var para in (sc.text ?? "").Replace("\r", "").Split('\n'))
                        {
                            if (para.Trim().Length == 0) { if (lines[lines.Count - 1] != "") lines.Add(""); continue; }
                            foreach (var l in UiKit.Wrap(para.TrimStart('#', ' '), TextChars)) lines.Add(UiKit.Esc(l));
                        }
                        for (int i = 0; i < lines.Count; i += TextLines)
                            textPages.Add(string.Join("\n", lines.GetRange(i, Mathf.Min(TextLines, lines.Count - i))).Trim('\n'));
                    }
                }
                pages = Mathf.Max(1, textPages.Count);
                page = Mathf.Clamp(page, 1, pages);
            }
            DrawList();
            Show(page);
        }

        // ---------- pages ----------

        void Turn(int d) => Show(page + d);

        void JumpTo(Chapter c)
        {
            if (c == null) return;
            if (pdf) Show(Mathf.Max(1, c.page));
            else if (c.index < chapterAt.Count) Show(chapterAt[c.index] + 1);
        }

        void Show(int n)
        {
            page = Mathf.Clamp(n, 1, pages);
            want = page;
            PlayerPrefs.SetInt("book:" + doc.id, page);
            pageLabel.text = page + " / " + pages;
            textBtn.label.text = textMode ? "Page" : "Text";
            textBtn.off = !pdf; // a text file has no page pictures
            DrawList();
            if (!pdf) { textView.text = textPages.Count >= page ? textPages[page - 1] : ""; return; }
            if (textMode) { textView.text = "Loading..."; StartCoroutine(LoadText(page)); }
            else
            {
                textView.text = "";
                if (cache.TryGetValue(page, out var tex) && tex != null) SetPage(tex);
                else StartCoroutine(LoadPage(page, true));
                if (page < pages && !cache.ContainsKey(page + 1)) StartCoroutine(LoadPage(page + 1, false)); // the next one is ready when you turn
            }
        }

        IEnumerator LoadPage(int n, bool show)
        {
            cache[n] = null; // asked for
            using (var req = UnityWebRequest.Get(docs.server + "/api/docs/" + doc.id + "/page/" + n + ".png?size=" + pageSize))
            {
                req.timeout = 60;
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) { cache.Remove(n); if (show && want == n) status.text = "Page " + n + ": " + Http.ErrorOf(req); yield break; }
                var tex = Http.Picture(req.downloadHandler.data);
                if (tex == null) { cache.Remove(n); yield break; }
                cache[n] = tex;
                // keep a few pages around, not the whole book (the quest has little memory)
                var old = new List<int>();
                foreach (var k in cache.Keys) if (Mathf.Abs(k - want) > 3) old.Add(k);
                foreach (var k in old) { if (cache[k] != null) Destroy(cache[k]); cache.Remove(k); }
                if (want == n && !textMode) SetPage(tex);
            }
        }

        void SetPage(Texture2D tex)
        {
            pageMat.SetTexture("_BaseMap", tex);
            aspect = Mathf.Clamp(tex.width / (float)Mathf.Max(1, tex.height), 0.4f, 2f);
        }

        IEnumerator LoadText(int n)
        {
            using (var req = UnityWebRequest.Get(docs.server + "/api/docs/" + doc.id + "?page=" + n))
            {
                req.timeout = 60;
                yield return req.SendWebRequest();
                if (want != n || !textMode) yield break;
                if (req.result != UnityWebRequest.Result.Success) { textView.text = Http.ErrorOf(req); yield break; }
                var lines = new List<string>();
                foreach (var para in (JsonUtility.FromJson<PageText>(req.downloadHandler.text)?.text ?? "").Replace("\r", "").Split('\n'))
                {
                    if (para.Trim().Length == 0) { if (lines.Count > 0 && lines[lines.Count - 1] != "") lines.Add(""); continue; }
                    foreach (var l in UiKit.Wrap(para.Trim(), TextChars)) lines.Add(UiKit.Esc(l));
                }
                if (lines.Count > TextLines) { lines = lines.GetRange(0, TextLines - 1); lines.Add("..."); }
                textView.text = lines.Count == 0 ? "(no text on this page, it may be a picture: tap Page)" : string.Join("\n", lines);
            }
        }

        // the chapter you are in, lit; the list scrolls to it
        int Current()
        {
            int cur = 0;
            for (int i = 0; i < chapters.Length; i++)
            {
                int start = pdf ? chapters[i].page : (i < chapterAt.Count ? chapterAt[i] + 1 : int.MaxValue);
                if (start <= page) cur = i;
            }
            return cur;
        }

        void DrawList()
        {
            int cur = Current();
            if (cur < listTop || cur >= listTop + Rows) listTop = Mathf.Max(0, cur - Rows / 2);
            for (int i = 0; i < Rows; i++)
            {
                int k = listTop + i;
                var r = rows[i];
                bool on = k < chapters.Length;
                r.t.gameObject.SetActive(on);
                r.label.gameObject.SetActive(on);
                if (!on) continue;
                var c = chapters[k];
                r.data = c;
                r.selected = k == cur;
                r.label.text = UiKit.Esc(Short(c.title, 26)) + (pdf ? "  <color=#6c7a99>" + c.page + "</color>" : "");
            }
        }

        static string Short(string s, int n) => string.IsNullOrEmpty(s) ? "" : s.Length > n ? s.Substring(0, n - 1) + ".." : s;

        // ---------- every frame ----------

        void Update()
        {
            if (!open) return;
            var live = new List<UiButton> { menuBtn, cardsBtn };
            foreach (var l in new[] { tools, rows })
                foreach (var b in l) if (b.t.gameObject.activeSelf) live.Add(b);
            if (ui.Handle(live, blockers)) return;
            PageHands();
        }

        // the page itself: tap or pinch its right half = next, left half = back; pinch and swipe sideways = turn
        void PageHands()
        {
            for (int i = 0; i < PinchRay.Hands.Count && i < 2; i++)
            {
                var h = PinchRay.Hands[i];
                if (!h.tracked) { if (swiper == h) swiper = null; continue; }
                if (h.visible && h.pinchDown && swiper == null && pageCol.Raycast(new Ray(h.origin, h.dir), out var hit, 3f))
                {
                    h.pinchDown = false;
                    swiper = h;
                    swipeX = pageQuad.InverseTransformPoint(hit.point).x;
                    swipeAt = Time.time;
                }
                if (swiper == h && h.pinchUp)
                {
                    swiper = null;
                    var plane = new Plane(pageQuad.forward, pageQuad.position);
                    var ray = new Ray(h.origin, h.dir);
                    float x = plane.Raycast(ray, out var d) ? pageQuad.InverseTransformPoint(ray.GetPoint(d)).x : swipeX;
                    if (Mathf.Abs(x - swipeX) > 0.15f) Turn(x < swipeX ? 1 : -1);          // swiped (in page widths)
                    else if (Time.time - swipeAt < 0.4f) Turn(swipeX >= 0f ? 1 : -1);      // a quick pinch on one half
                }
                // fingertip tap on the page
                var local = pageQuad.InverseTransformPoint(h.tip);
                bool inside = Mathf.Abs(local.x) < 0.5f && Mathf.Abs(local.y) < 0.5f;
                float z = Vector3.Dot(h.tip - pageQuad.position, pageQuad.forward);
                if (inside && Mathf.Abs(z) < 0.012f && !h.pinching && !tapped[i]) { tapped[i] = true; Turn(local.x >= 0f ? 1 : -1); }
                else if (!inside || Mathf.Abs(z) > 0.04f) tapped[i] = false;
            }
        }

        void LateUpdate()
        {
            if (!open) return;
            root.localScale = Vector3.one * scale;
            bool picture = pdf && !textMode;
            float pageH = picture ? PageW / aspect : TextLines * 0.0118f + 0.02f;
            float w = Pad + ListW + Pad + PageW + Pad, top = -Pad - 0.03f;
            float h = 0.03f + Pad + Mathf.Max(pageH, Rows * RowH + BtnH + 0.01f) + Pad + BtnH + Pad * 1.5f;
            panel.localPosition = new Vector3(0f, -h / 2f, 0.003f);
            panel.localScale = new Vector3(w, h, 1f);
            float x0 = -w / 2f + Pad;
            title.transform.localPosition = new Vector3(x0, -Pad * 0.8f, -0.002f);
            status.transform.localPosition = new Vector3(x0 + ListW + Pad, -Pad * 0.8f - 0.004f, -0.002f);

            // chapters on the left, with ^ v under them
            float y = top;
            for (int i = 0; i < Rows; i++)
            {
                ui.Place(rows[i], new Vector3(x0 + ListW / 2f, y - RowH / 2f, -0.001f));
                y -= RowH;
            }
            y -= BtnH / 2f + 0.004f;
            ui.Place(tools[7], new Vector3(x0 + 0.022f, y, -0.001f));
            ui.Place(tools[8], new Vector3(x0 + 0.068f, y, -0.001f));
            ui.Place(cardsBtn, new Vector3(x0 + ListW - cardsBtn.size.x / 2f, y, -0.001f));
            ui.Place(menuBtn, new Vector3(w / 2f - Pad - menuBtn.size.x / 2f, -Pad * 0.8f - 0.006f, -0.001f));

            // the page on the right
            float px = x0 + ListW + Pad;
            pageQuad.gameObject.SetActive(picture);
            pageQuad.localPosition = new Vector3(px + PageW / 2f, top - pageH / 2f, -0.002f);
            pageQuad.localScale = new Vector3(PageW, pageH, 1f);
            textView.gameObject.SetActive(!picture);
            textView.transform.localPosition = new Vector3(px + 0.006f, top - 0.004f, -0.003f);

            // tools along the bottom
            float by = -h + Pad * 1.5f + BtnH / 2f, bx = x0;
            for (int i = 0; i < 7; i++)
            {
                if (i == 2) { pageLabel.transform.localPosition = new Vector3(bx + 0.03f, by, -0.002f); bx += 0.06f; }
                ui.Place(tools[i], new Vector3(bx + tools[i].size.x / 2f, by, -0.001f));
                bx += tools[i].size.x + 0.005f;
            }
        }
    }
}
