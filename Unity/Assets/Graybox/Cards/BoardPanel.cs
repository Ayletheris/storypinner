using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

namespace Storypinner
{
    // your pinterest boards, sitting right above the bottom bar (only when pinterest is picked)
    // - just the names, as rounded buttons on two rows. each button is as wide as its name so the rows are uneven
    // - under them: "<"  [My board]  [More like this]  ">"
    // - My board / More like this is a toggle: the picked one is red, the other one gray
    // - click a board: the ring shows its pins (or ideas for it, depends on the toggle)
    // - click the picked toggle again: you get new pins (the feed continues)
    // - < > change the page of boards
    // click = pinch with the ray, or just press it with your fingertip (its close to you)
    [DefaultExecutionOrder(-100)] // after PinchRay, before CardBurst, so a pinch here doesnt also grab a card
    public class BoardPanel : MonoBehaviour
    {
        public CardBurst burst;
        public HandBar bar;
        public Material material;            // Storypinner/Card
        public Material textMaterial;        // Storypinner/Overlay
        public float maxWidth = 0.44f;       // max width of a row
        const float PillH = 0.024f, Gap = 0.006f, CharW = 0.0055f, Pad = 0.02f;
        const int Pool = 24;                 // max board buttons on one page

        [System.Serializable] class BoardInfo { public string id; public string name; public string url; public int count; public string cover; }
        [System.Serializable] class BoardList { public BoardInfo[] boards; }

        class Item
        {
            public Transform t;
            public Material mat;
            public Collider col;
            public TextMesh label;
            public System.Action click;
            public float hover, width;
            public int board = -1;           // board index (only for board buttons)
        }

        static readonly Color Normal = new Color(0.16f, 0.18f, 0.24f, 0.85f);
        static readonly Color Gray = new Color(0.32f, 0.33f, 0.37f, 0.8f);
        static readonly Color Red = new Color(0.9f, 0.08f, 0.2f, 0.95f);

        readonly List<Item> pills = new List<Item>();
        readonly List<Item> controls = new List<Item>();
        readonly List<int> pageStarts = new List<int> { 0 };
        readonly Dictionary<int, Texture2D> shapes = new Dictionary<int, Texture2D>();
        readonly bool[] pushed = new bool[2];
        BoardInfo[] boards = new BoardInfo[0];
        Item saves, ideas;
        Transform root;
        Font font;
        Material textMat;
        bool loading;
        int page;
        string selected, mode = "saves";
        float lastClick = -10f;

        void Start()
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (textMaterial != null)
            {
                textMat = new Material(textMaterial) { renderQueue = 3200 };
                textMat.mainTexture = font.material.mainTexture;
                Font.textureRebuilt += f => { if (f == font && textMat != null) textMat.mainTexture = f.material.mainTexture; };
            }
            root = new GameObject("Board Strip").transform;
            root.SetParent(transform, false);

            // board buttons stay hidden until the boards arrive (before that they were 1 m white squares)
            for (int i = 0; i < Pool; i++)
            {
                var it = MakeItem("Board " + i);
                it.board = -1;
                it.t.gameObject.SetActive(false);
                it.label.gameObject.SetActive(false);
                pills.Add(it);
            }

            controls.Add(Control("<", () => Page(-1)));
            saves = Control("My board", () => Pick("saves"));
            ideas = Control("More like this", () => Pick("ideas"));
            controls.Add(saves);
            controls.Add(ideas);
            controls.Add(Control(">", () => Page(1)));
            Row(controls, 0f); // bottom row, centered

            root.gameObject.SetActive(false);
        }

        Item MakeItem(string name)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(root, false);
            var mat = new Material(material) { renderQueue = 3002 };
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            var box = go.AddComponent<BoxCollider>();
            box.size = new Vector3(1f, 1f, 0.02f);

            var text = new GameObject(name + " Label");
            text.transform.SetParent(root, false);
            var label = text.AddComponent<TextMesh>();
            label.font = font;
            label.fontSize = 64;
            label.characterSize = 0.0017f;
            label.anchor = TextAnchor.MiddleCenter;
            label.alignment = TextAlignment.Center;
            if (textMat != null) text.GetComponent<MeshRenderer>().sharedMaterial = textMat;
            return new Item { t = go.transform, mat = mat, col = box, label = label };
        }

        Item Control(string text, System.Action click)
        {
            var it = MakeItem("Button " + text);
            SetText(it, text);
            it.click = click;
            return it;
        }

        // button is as wide as its text. the round ends are drawn on a texture with the same shape
        void SetText(Item it, string text)
        {
            it.label.text = text;
            it.width = Pad + text.Length * CharW;
            int px = Mathf.Clamp(Mathf.RoundToInt(32f * it.width / PillH), 32, 512);
            if (!shapes.TryGetValue(px, out var tex))
                shapes[px] = tex = HandBar.RoundedRect(px, 32, 15, Color.white);
            it.mat.SetTexture("_BaseMap", tex);
            it.t.localScale = new Vector3(it.width, PillH, 1f);
        }

        // a row of buttons one after the other, centered, at height y
        void Row(List<Item> row, float y)
        {
            float total = -Gap;
            foreach (var it in row) total += it.width + Gap;
            float x = -total / 2f;
            foreach (var it in row)
            {
                it.t.localPosition = new Vector3(x + it.width / 2f, y, 0f);
                it.label.transform.localPosition = it.t.localPosition + new Vector3(0f, 0f, -0.002f);
                x += it.width + Gap;
            }
        }

        static float Width(BoardInfo b) => Pad + Short(b.name).Length * CharW;
        static string Short(string n) => n.Length > 18 ? n.Substring(0, 17).TrimEnd() + "." : n;

        // fill a row with boards starting at i, as many as fit. returns where the next row starts
        static int FitRow(BoardInfo[] list, int i, int end, float maxW, List<int> into)
        {
            float w = 0f;
            int n = 0;
            while (i < end && n < Pool / 2 && (n == 0 || w + Gap + Width(list[i]) <= maxW))
            {
                w += (n == 0 ? 0f : Gap) + Width(list[i]);
                into?.Add(i);
                n++;
                i++;
            }
            return i;
        }

        // pages = how many boards fit on two rows, in order
        void Paginate()
        {
            pageStarts.Clear();
            for (int i = 0; i < boards.Length;)
            {
                pageStarts.Add(i);
                i = FitRow(boards, i, boards.Length, maxWidth, null);
                i = FitRow(boards, i, boards.Length, maxWidth, null);
            }
            if (pageStarts.Count == 0) pageStarts.Add(0);
        }

        void Fill()
        {
            page = Mathf.Clamp(page, 0, pageStarts.Count - 1);
            int start = pageStarts[page], end = page + 1 < pageStarts.Count ? pageStarts[page + 1] : boards.Length;
            var top = new List<int>();
            var bottom = new List<int>();
            FitRow(boards, FitRow(boards, start, end, maxWidth, top), end, maxWidth, bottom);

            int p = 0;
            var rows = new[] { new List<Item>(), new List<Item>() };
            foreach (var (list, row) in new[] { (top, 0), (bottom, 1) })
                foreach (int i in list)
                {
                    var it = pills[p++];
                    SetText(it, Short(boards[i].name));
                    it.board = i;
                    it.click = () => ClickBoard(i);
                    rows[row].Add(it);
                }
            Row(rows[0], 2f * (PillH + Gap)); // top row
            Row(rows[1], PillH + Gap);        // second row, right above the toggles
            for (int k = 0; k < pills.Count; k++)
            {
                bool on = k < p;
                pills[k].t.gameObject.SetActive(on);
                pills[k].label.gameObject.SetActive(on);
                if (!on) pills[k].board = -1;
            }
        }

        void ClickBoard(int i)
        {
            if (i >= boards.Length) return;
            selected = boards[i].id;
            burst.LoadPins(selected, boards[i].url, mode);
        }

        void Pick(string m)
        {
            mode = m;
            burst.LoadPins(selected, Url(selected), mode);
        }

        string Url(string id)
        {
            foreach (var b in boards)
                if (b.id == id) return b.url;
            return "";
        }

        void Page(int d)
        {
            page = (page + d + pageStarts.Count) % pageStarts.Count;
            Fill();
        }

        IEnumerator LoadBoards()
        {
            loading = true;
            using (var req = UnityWebRequest.Get(burst.server + "/api/storypinner/pinterest/boards"))
            {
                req.timeout = 30;
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success)
                {
                    Debug.Log($"BoardPanel: didnt get the boards ({req.error})");
                    yield return new WaitForSeconds(5f);
                    loading = false; // try again
                    yield break;
                }
                boards = JsonUtility.FromJson<BoardList>(req.downloadHandler.text)?.boards ?? new BoardInfo[0];
            }
            Paginate();
            Fill();
        }

        void LateUpdate()
        {
            bool on = burst != null && bar != null && bar.Panel != null && bar.Panel.gameObject.activeInHierarchy && burst.source == "pinterest";
            root.gameObject.SetActive(on);
            if (!on) return;
            if (!loading) StartCoroutine(LoadBoards());

            // stuck on top of the bottom bar, tilted the same way
            var p = bar.Panel;
            root.SetPositionAndRotation(p.position + p.up * (p.lossyScale.y * 0.5f + Gap + PillH * 0.5f), p.rotation);

            Point();
            Push();

            foreach (var it in pills)
                if (it.board >= 0) Shade(it, boards[it.board].id == selected ? Red : Normal);
            Shade(saves, mode == "saves" ? Red : Gray);
            Shade(ideas, mode == "ideas" ? Red : Gray);
            Shade(controls[0], Gray);
            Shade(controls[3], Gray);
            if (textMat != null) textMat.color = Color.white;
        }

        // aimed at / pressed: a bit brighter and bigger
        void Shade(Item it, Color c)
        {
            float l = 1f + 0.35f * it.hover, add = 0.08f * it.hover;
            it.mat.SetColor("_BaseColor", new Color(Mathf.Min(1f, c.r * l + add), Mathf.Min(1f, c.g * l + add), Mathf.Min(1f, c.b * l + add), c.a));
            float k = 1f + 0.08f * it.hover;
            it.t.localScale = new Vector3(it.width * k, PillH * k, 1f);
            it.hover = Mathf.MoveTowards(it.hover, 0f, Time.deltaTime * 6f);
        }

        IEnumerable<Item> All()
        {
            foreach (var it in pills) if (it.t.gameObject.activeSelf) yield return it;
            foreach (var it in controls) yield return it;
        }

        void Click(Item it)
        {
            if (Time.time - lastClick < 0.4f) return;
            lastClick = Time.time;
            it.hover = 1f;
            it.click?.Invoke();
        }

        // hand ray on a button: highlight it, pinch = click (and the pinch doesnt reach the cards)
        void Point()
        {
            foreach (var h in PinchRay.Hands)
            {
                if (!h.tracked || !h.visible) continue;
                var ray = new Ray(h.origin, h.dir);
                Item best = null;
                float bestDist = 3f;
                Vector3 point = Vector3.zero;
                foreach (var it in All())
                    if (it.col.Raycast(ray, out var hit, bestDist))
                    {
                        bestDist = hit.distance;
                        best = it;
                        point = hit.point;
                    }
                if (best == null) continue;
                h.uiDist = bestDist;
                h.hovering = true;
                h.point = point;
                h.length = bestDist;
                best.hover = Mathf.Max(best.hover, 0.6f);
                if (h.pinchDown)
                {
                    h.pinchDown = false; // used up here
                    Click(best);
                }
            }
        }

        // fingertip on a button = click (once, until the finger leaves the panel)
        void Push()
        {
            for (int i = 0; i < PinchRay.Hands.Count && i < 2; i++)
            {
                var h = PinchRay.Hands[i];
                Item touched = null;
                bool near = false;
                if (h.tracked)
                    foreach (var it in All())
                    {
                        var local = it.t.InverseTransformPoint(h.tip);
                        if (Mathf.Abs(local.x) > 0.5f || Mathf.Abs(local.y) > 0.6f) continue;
                        float z = Mathf.Abs(local.z); // z scale is 1, so this is in meters
                        if (z < 0.015f) touched = it;
                        if (z < 0.04f) near = true;
                    }
                if (touched != null && !pushed[i])
                {
                    pushed[i] = true;
                    Click(touched);
                }
                else if (!near)
                    pushed[i] = false;
            }
        }
    }
}
