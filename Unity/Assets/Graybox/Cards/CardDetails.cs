using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

namespace Storypinner
{
    // tap a floating card with your fingertip and its details show up next to it
    // - left: what we know about the image (pinterest: likes, saves, board, pinner, site...,
    //   local: tags by category, ai description, source), like the soft shape browser
    // - right (pinterest pins only): "Save locally" (into the soft shape library) and
    //   "Save to board" (only for pins from "More like this" of a board, saves it to that board)
    // - under the info: the image's tags as bubbles. tap one: the ring shows the other images with that tag,
    //   and the + column lists your files about it
    // - the round + on the right: suggestions. More like this (the ring shows similar images: CLIP, else shared tags)
    //   and your files about this image (documents that mention its tags or title, pictures named like them);
    //   tap a file to add it to the room next to the card
    // buttons work with a fingertip press or ray + pinch. tap the card again to close
    [DefaultExecutionOrder(-100)] // after PinchRay, before CardBurst, so a pinch on a button doesnt grab the card
    public class CardDetails : MonoBehaviour
    {
        public CardBurst burst;
        public DocCards docs;                // your files on the pc (the + suggestions add them to the room)
        public Material material;            // Storypinner/Card
        public Material textMaterial;        // Storypinner/Overlay
        const float PanelW = 0.24f, Pad = 0.012f, Gap = 0.015f, BtnW = 0.12f, BtnH = 0.028f;
        const int WrapChars = 44, MaxLines = 26;

        [System.Serializable] class Line { public string label; public string value; }
        [System.Serializable] class Info { public string kind; public string title; public Line[] lines; public string[] tags; }
        [System.Serializable] class Found { public string path, name, kind, snippet; }
        [System.Serializable] class FoundList { public Found[] results; public Found[] images; }
        [System.Serializable] class Saved { public string saved; }

        class Button
        {
            public Transform t;
            public Material mat;
            public Collider col;
            public TextMesh label;
            public System.Action click;
            public float hover;
            public bool done;
        }

        Transform root, panel, target;
        Material textMat;
        TextMesh text;
        Button saveLocal, saveBoard;
        CardBurst.CardInfo info;
        Font font;
        readonly bool[] pushed = new bool[2];
        float lastClick = -10f;
        int request;                         // so an old answer doesnt overwrite a newer card
        // tags and the + suggestions
        UiKit ui;
        UiButton plus;
        readonly List<UiButton> tagButtons = new List<UiButton>(), suggestions = new List<UiButton>();
        string[] tags = new string[0];
        bool plusOpen;
        const float SugW = 0.17f, TagH = 0.024f;

        void Start()
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (textMaterial != null)
            {
                textMat = new Material(textMaterial) { renderQueue = 3400 };
                textMat.mainTexture = font.material.mainTexture;
                Font.textureRebuilt += f => { if (f == font && textMat != null) textMat.mainTexture = f.material.mainTexture; };
            }
            root = new GameObject("Card Details").transform;
            root.SetParent(transform, false);

            panel = Quad("Info Panel", HandBar.RoundedRect(256, 256, 20, new Color(0.05f, 0.07f, 0.14f, 0.88f)), 3350);
            text = MakeText("Info Text", 0.0012f, TextAnchor.UpperLeft, TextAlignment.Left);
            text.richText = true;

            saveLocal = MakeButton("Save locally", () => StartCoroutine(Post(saveLocal, "/api/storypinner/save-local", $"{{\"pin\":\"{info.pin}\"}}", true)));
            ui = new UiKit(material, textMaterial);
            plus = ui.Button(null, root, "+", b => TogglePlus(null), new Vector2(0.036f, 0.036f));
            plus.color = new Color(0.05f, 0.5f, 0.55f, 0.97f);
            plus.label.characterSize = 0.0022f;
            saveBoard = MakeButton("Save to board", () => StartCoroutine(Post(saveBoard, "/api/storypinner/save-board", $"{{\"pin\":\"{info.pin}\",\"board\":\"{info.board}\"}}", false)));
            root.gameObject.SetActive(false);
        }

        Transform Quad(string name, Texture2D tex, int queue)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(root, false);
            var mat = new Material(material) { renderQueue = queue };
            mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", Color.white);
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go.transform;
        }

        TextMesh MakeText(string name, float size, TextAnchor anchor, TextAlignment align)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            var tm = go.AddComponent<TextMesh>();
            tm.font = font;
            tm.fontSize = 64;
            tm.characterSize = size;
            tm.anchor = anchor;
            tm.alignment = align;
            if (textMat != null) go.GetComponent<MeshRenderer>().sharedMaterial = textMat;
            return tm;
        }

        Button MakeButton(string label, System.Action click)
        {
            var t = Quad("Button " + label, HandBar.RoundedRect(160, 36, 17, Color.white), 3360);
            t.localScale = new Vector3(BtnW, BtnH, 1f);
            var box = t.gameObject.AddComponent<BoxCollider>();
            box.size = new Vector3(1f, 1f, 0.02f);
            var tm = MakeText(label + " Label", 0.0016f, TextAnchor.MiddleCenter, TextAlignment.Center);
            tm.text = label;
            return new Button { t = t, mat = t.GetComponent<MeshRenderer>().sharedMaterial, col = box, label = tm, click = click };
        }

        // tap on a card: open, or close if it was already open for that card
        public void Toggle(Transform card, CardBurst.CardInfo cardInfo)
        {
            if (target == card) { Close(); return; }
            target = card;
            info = cardInfo;
            root.gameObject.SetActive(true);
            text.text = "<b>" + UiKit.Esc(info?.title) + "</b>\nLoading...";
            bool pin = info != null && !string.IsNullOrEmpty(info.pin);
            Reset(saveLocal, "Save locally", pin);
            Reset(saveBoard, "Save to board", pin && !string.IsNullOrEmpty(info.board));
            SetTags(new string[0]);
            ClosePlus();
            if (info != null) StartCoroutine(Load(++request));
        }

        public void Close()
        {
            target = null;
            request++;
            if (root != null) root.gameObject.SetActive(false);
        }

        static void Reset(Button b, string label, bool on)
        {
            b.label.text = label;
            b.done = false;
            b.t.gameObject.SetActive(on);
            b.label.gameObject.SetActive(on);
        }

        IEnumerator Load(int id)
        {
            var q = !string.IsNullOrEmpty(info.pin) ? "pin=" + UnityWebRequest.EscapeURL(info.pin) : "id=" + info.id;
            using (var req = UnityWebRequest.Get(burst.server + "/api/storypinner/details?" + q))
            {
                req.timeout = 30;
                yield return req.SendWebRequest();
                if (id != request) yield break; // another card was opened meanwhile
                if (req.result != UnityWebRequest.Result.Success)
                    text.text = "<b>" + UiKit.Esc(info.title) + "</b>\nNo details (" + req.error + ")";
                else
                {
                    var d = JsonUtility.FromJson<Info>(req.downloadHandler.text);
                    text.text = Format(d);
                    SetTags(d?.tags ?? new string[0]);
                }
            }
        }

        // bold title, then each label (blue) with its value under it, wrapped so it fits the panel
        string Format(Info d)
        {
            var sb = new System.Text.StringBuilder();
            var t = !string.IsNullOrEmpty(d?.title) ? d.title : info.title;
            foreach (var l in UiKit.Wrap(t, WrapChars - 6)) sb.Append("<b>").Append(UiKit.Esc(l)).Append("</b>\n");
            int lines = 0;
            if (d?.lines != null)
                foreach (var line in d.lines)
                {
                    sb.Append("\n<color=#8fa8d8>").Append(UiKit.Esc(line.label)).Append("</color>\n");
                    foreach (var l in UiKit.Wrap(line.value, WrapChars))
                    {
                        if (++lines > MaxLines) return sb.Append("...").ToString();
                        sb.Append(UiKit.Esc(l)).Append('\n');
                    }
                }
            return sb.ToString().TrimEnd();
        }

        // ---------- tags ----------

        void SetTags(string[] list)
        {
            foreach (var b in tagButtons) ui.Destroy(b);
            tagButtons.Clear();
            tags = list ?? new string[0];
            foreach (var t in tags)
            {
                var name = t.Replace('_', ' ');
                if (name.Length > 20) name = name.Substring(0, 19) + "..";
                var tag = t;
                var b = ui.Button(tagButtons, root, name, x => PickTag(tag), new Vector2(0.022f + name.Length * 0.0072f, TagH));
                b.color = new Color(0.2f, 0.25f, 0.45f, 0.95f);
                b.label.characterSize = 0.001f;
            }
        }

        // a tag: the ring shows the other images with it, the + column your files about it
        void PickTag(string tag)
        {
            if (burst != null) burst.LoadQuery("/api/storypinner/cards?limit=60&tag=" + UnityWebRequest.EscapeURL(tag));
            OpenPlus(new[] { tag });
        }

        // ---------- the + suggestions ----------

        void TogglePlus(string[] words)
        {
            if (plusOpen) ClosePlus(); else OpenPlus(words);
        }

        void ClosePlus()
        {
            plusOpen = false;
            foreach (var b in suggestions) ui.Destroy(b);
            suggestions.Clear();
        }

        void OpenPlus(string[] words)
        {
            ClosePlus();
            plusOpen = true;
            if (info == null) return;
            bool local = string.IsNullOrEmpty(info.pin);
            if (local && burst != null)
                ui.Button(suggestions, root, "More like this", b => burst.LoadQuery("/api/storypinner/similar?limit=40&id=" + info.id), new Vector2(SugW, BtnH));
            if (docs == null) return;
            // what to look for: the tag you picked, else the image's tags, else the longer words of its title
            if (words == null || words.Length == 0) words = tags.Length > 0 ? tags : TitleWords(info.title);
            var wait = ui.Button(suggestions, root, "Looking in your files...", null, new Vector2(SugW, BtnH));
            wait.off = true;
            StartCoroutine(FindFiles(words, wait, request));
        }

        static string[] TitleWords(string title)
        {
            var list = new List<string>();
            foreach (var w in (title ?? "").ToLowerInvariant().Split(' ', ',', '.', '-', '|', ':', '!', '?', '(', ')'))
                if (w.Length >= 4 && !list.Contains(w) && list.Count < 6) list.Add(w);
            return list.ToArray();
        }

        IEnumerator FindFiles(string[] words, UiButton wait, int id)
        {
            if (words.Length == 0) { wait.label.text = "Nothing to look for"; yield break; }
            var q = UnityWebRequest.EscapeURL(string.Join(",", words));
            using (var req = UnityWebRequest.Get(docs.server + "/api/files/search?limit=4&q=" + q))
            {
                req.timeout = 30;
                yield return req.SendWebRequest();
                if (id != request || !plusOpen || !suggestions.Contains(wait)) yield break; // closed or another card meanwhile
                if (req.result != UnityWebRequest.Result.Success) { wait.label.text = "No file server"; yield break; }
                var found = JsonUtility.FromJson<FoundList>(req.downloadHandler.text);
                var all = new List<Found>();
                if (found?.results != null) all.AddRange(found.results);
                if (found?.images != null) for (int i = 0; i < found.images.Length && i < 2; i++) all.Add(found.images[i]);
                if (all.Count == 0) { wait.label.text = "No files about this"; yield break; }
                wait.label.text = "Your files about this:";
                foreach (var f in all)
                {
                    var name = (f.kind == "image" ? "IMG " : "") + f.name;
                    if (name.Length > 24) name = name.Substring(0, 23) + "..";
                    var file = f;
                    var b = ui.Button(suggestions, root, "+ " + name, x => AddFile(file, x), new Vector2(SugW, BtnH), true);
                    b.color = new Color(0.55f, 0.2f, 0.65f, 0.95f);
                }
            }
        }

        // the file goes into the room as a card, under the image
        void AddFile(Found f, UiButton b)
        {
            if (target == null || docs == null) return;
            var at = target.position - target.up * (target.lossyScale.y * 0.5f + 0.2f);
            docs.AddFile(f.path, f.kind, at, false);
            b.label.text = "Added " + (f.name.Length > 16 ? f.name.Substring(0, 15) + ".." : f.name);
            b.off = true;
        }

        // split text into lines of at most max chars, on spaces when it can

        IEnumerator Post(Button b, string path, string json, bool showId)
        {
            if (b.done || info == null) yield break;
            b.label.text = "Saving...";
            using (var req = Http.Json(burst.server + path, "POST", json, 60))
            {
                yield return req.SendWebRequest();
                if (Http.Ok(req))
                {
                    var r = JsonUtility.FromJson<Saved>(req.downloadHandler.text);
                    b.label.text = showId ? "Saved #" + r?.saved : "Saved to board";
                    b.done = true;
                }
                else
                    b.label.text = "Failed, try again";
            }
        }

        void LateUpdate()
        {
            if (target == null) return;
            if (!target.gameObject.activeInHierarchy) { Close(); return; }

            // info panel stuck to the left of the card, buttons to the right
            float h = Mathf.Max(0.06f, text.GetComponent<MeshRenderer>().localBounds.size.y + 2f * Pad);
            float halfW = target.lossyScale.x * 0.5f, halfH = target.lossyScale.y * 0.5f;
            root.SetPositionAndRotation(target.position, target.rotation);
            panel.localPosition = new Vector3(-halfW - Gap - PanelW / 2f, halfH - h / 2f, -0.003f);
            panel.localScale = new Vector3(PanelW, h, 1f);
            text.transform.localPosition = new Vector3(-halfW - Gap - PanelW + Pad, halfH - Pad, -0.005f);

            // tag bubbles under the panel, wrapping
            float tx = -halfW - Gap - PanelW, ty = halfH - h - 0.008f - TagH / 2f;
            foreach (var b in tagButtons)
            {
                if (tx + b.size.x > -halfW - Gap + 0.001f) { tx = -halfW - Gap - PanelW; ty -= TagH + 0.005f; }
                ui.Place(b, new Vector3(tx + b.size.x / 2f, ty, -0.003f));
                tx += b.size.x + 0.005f;
            }

            float y = halfH - BtnH / 2f;
            foreach (var b in Visible())
            {
                b.t.localPosition = new Vector3(halfW + Gap + BtnW / 2f, y, -0.003f);
                b.label.transform.localPosition = b.t.localPosition + new Vector3(0f, 0f, -0.002f);
                var c = b.done ? new Color(0.2f, 0.6f, 0.35f, 0.95f) : new Color(0.9f, 0.08f, 0.2f, 0.95f); // green when saved
                float l = 1f + 0.35f * b.hover;
                b.mat.SetColor("_BaseColor", new Color(Mathf.Min(1f, c.r * l), Mathf.Min(1f, c.g * l), Mathf.Min(1f, c.b * l), c.a));
                b.t.localScale = new Vector3(BtnW, BtnH, 1f) * (1f + 0.06f * b.hover);
                b.hover = Mathf.MoveTowards(b.hover, 0f, Time.deltaTime * 6f);
                y -= BtnH + 0.01f;
            }
            // the + and what it suggests, under the save buttons
            float x0 = halfW + Gap;
            ui.Place(plus, new Vector3(x0 + plus.size.x / 2f, y - plus.size.y / 2f + BtnH / 2f, -0.003f));
            plus.label.text = plusOpen ? "-" : "+";
            y -= plus.size.y + 0.01f;
            foreach (var b in suggestions)
            {
                ui.Place(b, new Vector3(x0 + b.size.x / 2f, y, -0.003f));
                y -= BtnH + 0.006f;
            }
            if (textMat != null) textMat.color = Color.white;
        }

        IEnumerable<Button> Visible()
        {
            if (target == null) yield break;
            if (saveLocal.t.gameObject.activeSelf) yield return saveLocal;
            if (saveBoard.t.gameObject.activeSelf) yield return saveBoard;
        }

        void Click(Button b)
        {
            if (b.done || Time.time - lastClick < 0.5f) return;
            lastClick = Time.time;
            b.hover = 1f;
            b.click?.Invoke();
        }

        // ray on a button + pinch = click, fingertip on a button = click
        void Update()
        {
            if (target == null) return;
            var live = new List<UiButton>(tagButtons) { plus };
            live.AddRange(suggestions);
            if (ui.Handle(live, null)) return;
            foreach (var h in PinchRay.Hands)
            {
                if (!h.tracked || !h.visible) continue;
                var ray = new Ray(h.origin, h.dir);
                Button best = null;
                float bestDist = 3f;
                Vector3 point = Vector3.zero;
                foreach (var b in Visible())
                    if (b.col.Raycast(ray, out var hit, bestDist)) { bestDist = hit.distance; best = b; point = hit.point; }
                if (best == null || bestDist > h.uiDist) continue;
                h.uiDist = bestDist;
                h.hovering = true;
                h.point = point;
                h.length = bestDist;
                best.hover = Mathf.Max(best.hover, 0.6f);
                if (h.pinchDown) { h.pinchDown = false; Click(best); }
            }
            for (int i = 0; i < PinchRay.Hands.Count && i < 2; i++)
            {
                var h = PinchRay.Hands[i];
                Button touched = null;
                bool near = false;
                if (h.tracked)
                    foreach (var b in Visible())
                    {
                        var local = b.t.InverseTransformPoint(h.tip);
                        if (Mathf.Abs(local.x) > 0.5f || Mathf.Abs(local.y) > 0.6f) continue;
                        if (Mathf.Abs(local.z) < 0.015f) touched = b;
                        if (Mathf.Abs(local.z) < 0.04f) near = true;
                    }
                if (touched != null && !pushed[i]) { pushed[i] = true; Click(touched); }
                else if (!near) pushed[i] = false;
            }
        }
    }
}
