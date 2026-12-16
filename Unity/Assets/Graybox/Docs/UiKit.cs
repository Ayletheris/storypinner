using System.Collections.Generic;
using UnityEngine;

namespace Storypinner
{
    // small kit for flat panels in the room: rounded quads, text, buttons you press with a fingertip
    // or with the hand ray + pinch (same feel as CardDetails / DocCards)
    public class UiButton
    {
        public Transform t;
        public Material mat;
        public BoxCollider col;
        public TextMesh label;
        public System.Action<UiButton> click;
        public float hover;
        public bool off, selected;
        public Vector2 size;
        public Color color = new Color(0.16f, 0.36f, 0.75f, 0.95f);
        public object data;
    }

    public class UiKit
    {
        public readonly Font font;
        readonly Material card, text;
        readonly Texture2D btnTex;
        readonly bool[] pushed = new bool[2];
        float lastClick = -10f;

        public UiKit(Material cardMaterial, Material textMaterial, int textQueue = 3400)
        {
            card = cardMaterial;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (textMaterial == null) textMaterial = new Material(Shader.Find("Storypinner/Text"));
            text = new Material(textMaterial) { renderQueue = textQueue, mainTexture = font.material.mainTexture };
            if (text.HasProperty("_Color")) text.color = Color.white; // the overlay material can come tinted
            Font.textureRebuilt += f => { if (f == font && text != null) text.mainTexture = f.material.mainTexture; };
            btnTex = HandBar.RoundedRect(200, 40, 18, Color.white);
        }

        public Transform Quad(Transform parent, string name, Texture2D tex, int queue, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            var m = new Material(card) { renderQueue = queue };
            m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", color);
            go.GetComponent<MeshRenderer>().sharedMaterial = m;
            return go.transform;
        }

        public TextMesh Text(Transform parent, string name, float size, TextAnchor anchor = TextAnchor.UpperLeft)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var tm = go.AddComponent<TextMesh>();
            tm.font = font;
            tm.fontSize = 64;
            tm.characterSize = size;
            tm.anchor = anchor;
            tm.alignment = anchor == TextAnchor.MiddleCenter ? TextAlignment.Center : TextAlignment.Left;
            tm.richText = true;
            tm.color = Color.white;
            go.GetComponent<MeshRenderer>().sharedMaterial = text;
            return tm;
        }

        // left = label starts at the left edge (list rows), else centered
        public UiButton Button(List<UiButton> list, Transform parent, string label, System.Action<UiButton> click, Vector2 size, bool left = false)
        {
            var t = Quad(parent, "Button " + label, btnTex, 3360, Color.white);
            t.localScale = new Vector3(size.x, size.y, 1f);
            var box = t.gameObject.AddComponent<BoxCollider>();
            box.size = new Vector3(1f, 1f, 0.02f);
            var tm = Text(parent, label + " Label", 0.0012f, left ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter);
            tm.text = label;
            var b = new UiButton { t = t, mat = t.GetComponent<MeshRenderer>().sharedMaterial, col = box, label = tm, click = click, size = size };
            list?.Add(b);
            return b;
        }

        public void Destroy(UiButton b)
        {
            if (b == null) return;
            if (b.t != null) Object.Destroy(b.t.gameObject);
            if (b.label != null) Object.Destroy(b.label.gameObject);
        }

        // puts the button (and its label) at a spot in its parent and colours it
        public void Place(UiButton b, Vector3 local)
        {
            b.t.localPosition = local;
            b.t.localScale = new Vector3(b.size.x, b.size.y, 1f) * (1f + 0.04f * b.hover);
            bool leftLabel = b.label.anchor == TextAnchor.MiddleLeft;
            b.label.transform.localPosition = local + new Vector3(leftLabel ? -b.size.x / 2f + 0.01f : 0f, 0f, -0.002f);
            var c = b.off ? new Color(0.22f, 0.24f, 0.32f, 0.9f) : b.selected ? new Color(0.1f, 0.55f, 0.6f, 0.97f) : b.color;
            float l = 1f + 0.4f * b.hover;
            b.mat.SetColor("_BaseColor", new Color(Mathf.Min(1f, c.r * l), Mathf.Min(1f, c.g * l), Mathf.Min(1f, c.b * l), c.a));
            b.hover = Mathf.MoveTowards(b.hover, 0f, Time.deltaTime * 6f);
        }

        void Click(UiButton b)
        {
            if (b.off || b.click == null || Time.time - lastClick < 0.3f) return;
            lastClick = Time.time;
            b.hover = 1f;
            b.click(b);
        }

        // ray on a button + pinch = click, fingertip on a button = click. blockers = panels that stop the ray
        // (so cards behind them cant be grabbed). returns true if a button was clicked (the list may have changed)
        public bool Handle(List<UiButton> live, List<Collider> blockers)
        {
            if (live.Count == 0 && (blockers == null || blockers.Count == 0)) return false;
            foreach (var h in PinchRay.Hands)
            {
                if (!h.tracked || !h.visible) continue;
                var ray = new Ray(h.origin, h.dir);
                UiButton best = null;
                float bestDist = Mathf.Min(3f, h.uiDist);
                var point = Vector3.zero;
                foreach (var b in live)
                    if (b.t != null && b.t.gameObject.activeInHierarchy && b.col.Raycast(ray, out var hit, bestDist)) { bestDist = hit.distance; best = b; point = hit.point; }
                if (best == null && blockers != null)
                {
                    foreach (var c in blockers)
                        if (c != null && c.gameObject.activeInHierarchy && c.Raycast(ray, out var hit, bestDist)) { bestDist = hit.distance; point = hit.point; h.uiDist = bestDist; h.hovering = true; h.point = point; h.length = bestDist; }
                    continue;
                }
                if (best == null) continue;
                h.uiDist = bestDist;
                h.hovering = true;
                h.point = point;
                h.length = bestDist;
                best.hover = Mathf.Max(best.hover, 0.6f);
                if (h.pinchDown) { h.pinchDown = false; Click(best); return true; } // return right away: the click may change the list
            }
            for (int i = 0; i < PinchRay.Hands.Count && i < 2; i++)
            {
                var h = PinchRay.Hands[i];
                UiButton touched = null;
                bool near = false;
                if (h.tracked)
                    foreach (var b in live)
                    {
                        if (b.t == null || !b.t.gameObject.activeInHierarchy) continue;
                        var local = b.t.InverseTransformPoint(h.tip);
                        if (Mathf.Abs(local.x) > 0.5f || Mathf.Abs(local.y) > 0.6f) continue;
                        if (Mathf.Abs(local.z) < 0.015f) touched = b;
                        if (Mathf.Abs(local.z) < 0.04f) near = true;
                    }
                if (touched != null && !pushed[i]) { pushed[i] = true; Click(touched); return true; }
                if (!near) pushed[i] = false;
            }
            return false;
        }

        // split text into lines of at most max chars, on spaces when it can
        public static IEnumerable<string> Wrap(string s, int max)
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

        public static string Esc(string s) => (s ?? "").Replace("<", "(").Replace(">", ")");

        public static string Size(long b) => b < 1024 ? b + " B" : b < 1024 * 1024 ? (b / 1024) + " KB" : (b / (1024f * 1024f)).ToString("0.0") + " MB";
    }
}
