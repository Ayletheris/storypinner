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
    // buttons work with a fingertip press or ray + pinch. tap the card again to close
    [DefaultExecutionOrder(-100)] // after PinchRay, before CardBurst, so a pinch on a button doesnt grab the card
    public class CardDetails : MonoBehaviour
    {
        public CardBurst burst;
        public Material material;            // Storypinner/Card
        public Material textMaterial;        // Storypinner/Overlay
        const float PanelW = 0.24f, Pad = 0.012f, Gap = 0.015f, BtnW = 0.12f, BtnH = 0.028f;
        const int WrapChars = 44, MaxLines = 26;

        [System.Serializable] class Line { public string label; public string value; }
        [System.Serializable] class Info { public string kind; public string title; public Line[] lines; }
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
            text.text = "<b>" + Esc(info?.title) + "</b>\nLoading...";
            bool pin = info != null && !string.IsNullOrEmpty(info.pin);
            Reset(saveLocal, "Save locally", pin);
            Reset(saveBoard, "Save to board", pin && !string.IsNullOrEmpty(info.board));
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
                    text.text = "<b>" + Esc(info.title) + "</b>\nNo details (" + req.error + ")";
                else
                    text.text = Format(JsonUtility.FromJson<Info>(req.downloadHandler.text));
            }
        }

        // bold title, then each label (blue) with its value under it, wrapped so it fits the panel
        string Format(Info d)
        {
            var sb = new System.Text.StringBuilder();
            var t = !string.IsNullOrEmpty(d?.title) ? d.title : info.title;
            foreach (var l in Wrap(t, WrapChars - 6)) sb.Append("<b>").Append(Esc(l)).Append("</b>\n");
            int lines = 0;
            if (d?.lines != null)
                foreach (var line in d.lines)
                {
                    sb.Append("\n<color=#8fa8d8>").Append(Esc(line.label)).Append("</color>\n");
                    foreach (var l in Wrap(line.value, WrapChars))
                    {
                        if (++lines > MaxLines) return sb.Append("...").ToString();
                        sb.Append(Esc(l)).Append('\n');
                    }
                }
            return sb.ToString().TrimEnd();
        }

        // split text into lines of at most max chars, on spaces when it can
        static IEnumerable<string> Wrap(string s, int max)
        {
            var line = "";
            foreach (var w in (s ?? "").Replace("\r", "").Replace("\n", " ").Split(' '))
            {
                if (w.Length == 0) continue;
                if (line.Length > 0 && line.Length + 1 + w.Length > max) { yield return line; line = ""; }
                line = line.Length == 0 ? w : line + " " + w;
                while (line.Length > max) { yield return line.Substring(0, max); line = line.Substring(max); }
            }
            if (line.Length > 0) yield return line;
        }

        // no < > in the text, they would be read as rich text tags
        static string Esc(string s) => (s ?? "").Replace("<", "(").Replace(">", ")");

        IEnumerator Post(Button b, string path, string json, bool showId)
        {
            if (b.done || info == null) yield break;
            b.label.text = "Saving...";
            using (var req = new UnityWebRequest(burst.server + path, "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes(json));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                req.timeout = 60;
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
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
