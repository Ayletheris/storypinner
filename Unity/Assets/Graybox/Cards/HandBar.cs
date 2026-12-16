using System.Collections.Generic;
using UnityEngine;

namespace Storypinner
{
    // the bottom bar: a rounded panel low in front of you that follows you around
    // - two icons: local (a folder) and pinterest (a P on red). press one with your fingertip to switch the cards
    // - the picked one is bigger, the other one is faded
    // - it only turns after you when you look far away, so it doesnt wobble with every head move
    [DefaultExecutionOrder(-200)] // before BoardPanel, which sits on top of it
    public class HandBar : MonoBehaviour
    {
        public CardBurst burst;
        public DocCards docs;                // third icon (a page): shows / hides the documents
        public Material material;            // Storypinner/Card
        public float distance = 0.42f;       // how far in front
        public float below = 0.38f;          // how far under your eyes
        public float followAngle = 35f;      // turns after you past this many degrees
        public float pushDistance = 0.035f;  // fingertip closer than this = pressed

        class Icon
        {
            public string source;
            public Transform t;
            public Material mat;
            public float x, pressed;
        }

        readonly List<Icon> icons = new List<Icon>();
        Transform panel;
        Camera cam;
        Vector3 dir = Vector3.forward;
        float height;
        bool following, wasTouching;

        public Transform Panel => panel;     // BoardPanel sits on top of this

        void Start()
        {
            cam = Camera.main;
            panel = MakeQuad("Hand Bar", RoundedRect(256, 96, 44, new Color(0.06f, 0.08f, 0.16f, 0.82f)), 3001,
                new Vector3(docs != null ? 0.26f : 0.2f, 0.075f, 1f)).transform;
            float step = docs != null ? 0.07f : 0.045f;
            icons.Add(MakeIcon("local", -step, FolderIcon()));
            if (docs != null) icons.Add(MakeIcon("docs", 0f, DocsIcon()));
            icons.Add(MakeIcon("pinterest", step, PinterestIcon()));
            panel.gameObject.SetActive(false);
        }

        Icon MakeIcon(string source, float x, Texture2D tex)
        {
            var go = MakeQuad("Icon " + source, tex, 3002, new Vector3(0.05f, 0.05f, 1f));
            go.transform.SetParent(panel, true);
            return new Icon { source = source, t = go.transform, mat = go.GetComponent<MeshRenderer>().sharedMaterial, x = x };
        }

        GameObject MakeQuad(string name, Texture2D tex, int queue, Vector3 scale)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(transform, false);
            go.transform.localScale = scale;
            var mat = new Material(material) { renderQueue = queue };
            mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", Color.white);
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        void LateUpdate()
        {
            // hidden while the black start screen is up
            bool intro = FindAnyObjectByType<SpawnIntro>() != null;
            panel.gameObject.SetActive(!intro && burst != null);
            if (intro || burst == null)
            {
                dir = Flat(cam.transform.forward);
                height = cam.transform.position.y - below;
                return;
            }

            Follow();
            Push();

            foreach (var icon in icons)
            {
                bool active = icon.source == "docs" ? docs.Shown : icon.source == burst.source;
                float size = (active ? 0.056f : 0.046f) * (1f - 0.15f * icon.pressed);
                icon.t.localScale = new Vector3(size / panel.localScale.x, size / panel.localScale.y, 1f);
                // a bit in front of the panel, pushed in a bit when pressed
                icon.t.localPosition = new Vector3(icon.x / panel.localScale.x, 0f, -0.01f + 0.005f * icon.pressed);
                icon.mat.SetColor("_BaseColor", new Color(1f, 1f, 1f, active ? 1f : 0.55f));
                icon.pressed = Mathf.MoveTowards(icon.pressed, 0f, Time.deltaTime * 4f);
            }
        }

        Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 0.0001f ? v.normalized : dir;
        }

        void Follow()
        {
            var head = cam.transform.position;
            var look = Flat(cam.transform.forward);
            float angle = Vector3.Angle(dir, look);
            if (angle > followAngle) following = true;
            if (angle < 3f) following = false;
            if (following) dir = Vector3.Slerp(dir, look, Time.deltaTime * 4f).normalized;
            height = Mathf.Lerp(height, head.y - below, Time.deltaTime * 4f);

            var pos = new Vector3(head.x, height, head.z) + dir * distance;
            // tilted towards you, like a tablet on a table
            panel.SetPositionAndRotation(pos, Quaternion.LookRotation(dir) * Quaternion.Euler(30f, 0f, 0f));
        }

        // fingertip (either hand) close to an icon = press, once, until the finger moves away
        void Push()
        {
            Icon touched = null;
            bool near = false;
            foreach (var h in PinchRay.Hands)
            {
                if (!h.tracked) continue;
                foreach (var icon in icons)
                {
                    float d = Vector3.Distance(h.tip, icon.t.position);
                    if (d < pushDistance) touched = icon;
                    if (d < pushDistance * 1.8f) near = true;
                }
            }
            if (touched != null && !wasTouching)
            {
                touched.pressed = 1f;
                if (touched.source == "docs") docs.Toggle();
                else burst.SetSource(touched.source);
            }
            if (touched != null) wasTouching = true;
            else if (!near) wasTouching = false;
        }

        // ---------- textures drawn in code ----------

        static Texture2D NewTex(int w, int h) => new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };

        // rounded rectangle: a pixel is inside if its closer than r to the rectangle shrunk by r
        // (1.5 px soft edge so it isnt jagged)
        public static Texture2D RoundedRect(int w, int h, int r, Color c)
        {
            var t = NewTex(w, h);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float dx = Mathf.Max(r - x, 0, x - (w - 1 - r));
                    float dy = Mathf.Max(r - y, 0, y - (h - 1 - r));
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    t.SetPixel(x, y, new Color(c.r, c.g, c.b, c.a * Mathf.Clamp01((r - d) / 1.5f)));
                }
            t.Apply();
            return t;
        }

        // colored circle with a white shape on it. inside(u, v) says if a point (0..1) is in the white shape
        static Texture2D CircleIcon(Color bg, System.Func<float, float, bool> inside)
        {
            const int n = 128;
            var t = NewTex(n, n);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n, v = (y + 0.5f) / n;
                    float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) * n;
                    float a = Mathf.Clamp01((n * 0.5f - 1f - d) / 1.5f);
                    var c = inside(u, v) ? Color.white : bg;
                    t.SetPixel(x, y, new Color(c.r, c.g, c.b, a));
                }
            t.Apply();
            return t;
        }

        static bool Box(float u, float v, float x0, float x1, float y0, float y1) => u >= x0 && u <= x1 && v >= y0 && v <= y1;

        // folder: a box with a little tab on top left
        static Texture2D FolderIcon() => CircleIcon(new Color(0.2f, 0.45f, 0.95f),
            (u, v) => Box(u, v, 0.27f, 0.73f, 0.3f, 0.62f) || Box(u, v, 0.27f, 0.47f, 0.62f, 0.69f));

        // page: a white sheet with three text lines on teal
        static Texture2D DocsIcon() => CircleIcon(new Color(0.05f, 0.55f, 0.55f), (u, v) =>
            Box(u, v, 0.32f, 0.68f, 0.24f, 0.76f) &&
            !(u > 0.39f && u < 0.61f && (Mathf.Abs(v - 0.62f) < 0.025f || Mathf.Abs(v - 0.5f) < 0.025f || Mathf.Abs(v - 0.38f) < 0.025f)));

        // P: a stick and a ring on the top right
        static Texture2D PinterestIcon() => CircleIcon(new Color(0.9f, 0f, 0.15f), (u, v) =>
        {
            if (Box(u, v, 0.36f, 0.47f, 0.2f, 0.8f)) return true;
            float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.62f));
            return u >= 0.42f && d <= 0.18f && d >= 0.08f;
        });
    }
}
