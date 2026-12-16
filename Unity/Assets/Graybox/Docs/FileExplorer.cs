using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Networking;

namespace Storypinner
{
    // your files, opened from the wrist (WristMenu) or Tab in the editor, in front of you. three tabs on top:
    // - Drawers: the folders of the shared folder (on the pc, also an Obsidian vault) as big drawers with how much
    //   is in them. tap one to open it, "+ New drawer" makes a folder (rename it on the pc). this replaces the shelf
    // - Files: like a small Windows Explorer. tap a folder to go in, Up to go back, < > for more pages,
    //   New note: an empty note in this folder (it shows up on the pc and in Obsidian at once)
    // - Recent: the files changed last, on the pc or here
    // tap a file, then: Add to room (a card next to the panel), Read (adds it and opens it), Delete (to .trash)
    // stays up to date: files changed on the pc show up by themselves (DocCards polls the server)
    [DefaultExecutionOrder(-155)] // after PinchRay, before DocCards: a pinch on the panel doesnt grab a card behind it
    public class FileExplorer : MonoBehaviour
    {
        public DocCards docs;
        public Material material;            // Storypinner/Card
        public Material textMaterial;        // Storypinner/Text
        public float distance = 0.55f;
        const float W = 0.42f, RowH = 0.03f, Pad = 0.014f, TabH = 0.032f;
        const int Rows = 10, TileCols = 2, TileRows = 4;

        enum Tab { Drawers, Files, Recent }

        [System.Serializable] public class Entry { public string name, path, type, kind, id; public long size, modified; public int count; }
        [System.Serializable] class Listing { public string dir, parent; public Entry[] entries; }
        [System.Serializable] class RecentList { public Entry[] files; }
        [System.Serializable] class NoteRequest { public string dir, name, text; }
        [System.Serializable] class FolderRequest { public string dir, name; }
        [System.Serializable] class PathRequest { public string path; }

        UiKit ui;
        Transform root, panel;
        TextMesh header, status, pageLabel;
        readonly List<UiButton> tabs = new List<UiButton>(), rows = new List<UiButton>(), tools = new List<UiButton>(),
            actions = new List<UiButton>(), tiles = new List<UiButton>(), paging = new List<UiButton>();
        readonly List<Collider> blockers = new List<Collider>();
        UiButton close;
        Tab tab = Tab.Drawers;
        Listing listing;                     // Files tab: the folder you are in
        Entry[] drawers = new Entry[0];      // Drawers tab: the top folders
        Entry[] recent = new Entry[0];       // Recent tab
        string dir = "";
        int page;
        Entry selected;
        bool open, loading, confirmDelete;
        Camera cam;

        public bool Open => open;

        void Start()
        {
            cam = Camera.main;
            ui = new UiKit(material, textMaterial);
            root = new GameObject("File Explorer").transform;
            root.SetParent(transform, false);
            panel = ui.Quad(root, "Explorer Panel", HandBar.RoundedRect(256, 300, 18, Color.white), 3350, new Color(0.04f, 0.06f, 0.12f, 0.93f));
            var box = panel.gameObject.AddComponent<BoxCollider>();
            box.size = new Vector3(1f, 1f, 0.01f);
            blockers.Add(box);
            header = ui.Text(root, "Path", 0.0013f);
            status = ui.Text(root, "Status", 0.001f);
            status.color = new Color(0.6f, 0.7f, 0.9f, 1f);
            pageLabel = ui.Text(root, "Page", 0.001f, TextAnchor.MiddleCenter);

            var tabSize = new Vector2(0.1f, TabH);
            ui.Button(tabs, root, "Drawers", b => SetTab(Tab.Drawers), tabSize).data = Tab.Drawers;
            ui.Button(tabs, root, "Files", b => SetTab(Tab.Files), tabSize).data = Tab.Files;
            ui.Button(tabs, root, "Recent", b => SetTab(Tab.Recent), tabSize).data = Tab.Recent;
            close = ui.Button(null, root, "Close", b => Hide(), new Vector2(0.075f, TabH));
            close.color = new Color(0.3f, 0.33f, 0.45f, 0.95f);

            var small = new Vector2(0.075f, 0.026f);
            ui.Button(tools, root, "Up", b => Go(listing?.parent ?? ""), small);
            ui.Button(tools, root, "New note", b => StartCoroutine(NewNote()), new Vector2(0.09f, 0.026f));
            ui.Button(tools, root, "Refresh", b => Refresh(), small);
            ui.Button(paging, root, "<", b => SetPage(page - 1), new Vector2(0.045f, 0.026f));
            ui.Button(paging, root, ">", b => SetPage(page + 1), new Vector2(0.045f, 0.026f));
            for (int i = 0; i < Rows; i++)
            {
                var r = ui.Button(rows, root, "", b => Pick((Entry)b.data), new Vector2(W - 2f * Pad, RowH - 0.004f), true);
                r.color = new Color(0.09f, 0.12f, 0.22f, 0.95f);
            }
            for (int i = 0; i < TileCols * TileRows; i++)
            {
                var t = ui.Button(tiles, root, "", b => PickDrawer((Entry)b.data), new Vector2((W - 2f * Pad - 0.01f) / TileCols, 0.064f), true);
                t.label.characterSize = 0.0013f;
            }
            ui.Button(actions, root, "Add to room", b => AddSelected(false), new Vector2(0.12f, 0.03f));
            ui.Button(actions, root, "Read", b => AddSelected(true), new Vector2(0.08f, 0.03f));
            ui.Button(actions, root, "Delete", b => StartCoroutine(Delete(b)), new Vector2(0.1f, 0.03f));
            foreach (var a in actions) a.color = new Color(0.55f, 0.2f, 0.65f, 0.95f);
            actions[2].color = new Color(0.7f, 0.15f, 0.2f, 0.95f);
            root.gameObject.SetActive(false);
            if (docs != null) docs.FilesChanged += OnFilesChanged;
        }

        void OnDestroy()
        {
            if (docs != null) docs.FilesChanged -= OnFilesChanged;
        }

        public void Toggle()
        {
            if (open) Hide(); else Show();
        }

        public void Show()
        {
            open = true;
            root.gameObject.SetActive(true);
            // in front of you, a bit low, facing you
            var head = cam.transform;
            var fwd = head.forward; fwd.y = 0f;
            fwd = fwd.sqrMagnitude > 0.01f ? fwd.normalized : Vector3.forward;
            root.position = head.position + fwd * distance + Vector3.down * 0.12f;
            root.rotation = Quaternion.LookRotation(fwd);
            Reload();
        }

        public void Hide()
        {
            open = false;
            root.gameObject.SetActive(false);
        }

        void SetTab(Tab t)
        {
            if (tab != t) { tab = t; page = 0; selected = null; confirmDelete = false; }
            Reload();
        }

        void Reload()
        {
            switch (tab)
            {
                case Tab.Drawers: StartCoroutine(LoadDrawers()); break;
                case Tab.Files: Go(dir, true); break;
                default: StartCoroutine(LoadRecent()); break;
            }
        }

        void Refresh() => Go(dir, true);

        void Go(string d, bool keepPage = false)
        {
            if (!keepPage) { page = 0; selected = null; }
            confirmDelete = false;
            tab = Tab.Files;
            StartCoroutine(Load(d ?? ""));
        }

        IEnumerator Get(string path, System.Action<string> done)
        {
            if (docs == null) yield break;
            loading = true;
            status.text = "Loading...";
            using (var req = UnityWebRequest.Get(docs.server + path))
            {
                req.timeout = 20;
                yield return req.SendWebRequest();
                loading = false;
                if (req.result != UnityWebRequest.Result.Success) { status.text = "No server (" + Http.ErrorOf(req) + ")"; yield break; }
                status.text = "";
                done(req.downloadHandler.text);
            }
        }

        IEnumerator Load(string d)
        {
            bool failed = true;
            yield return Get("/api/files?dir=" + UnityWebRequest.EscapeURL(d), json =>
            {
                failed = false;
                listing = JsonUtility.FromJson<Listing>(json);
                dir = listing.dir ?? "";
                if (selected != null) selected = System.Array.Find(listing.entries, e => e.path == selected.path);
            });
            if (failed && d != "") { dir = ""; Go(""); yield break; } // the folder went away on the pc
            Draw();
        }

        IEnumerator LoadDrawers()
        {
            yield return Get("/api/files", json =>
            {
                var l = JsonUtility.FromJson<Listing>(json);
                drawers = System.Array.FindAll(l?.entries ?? new Entry[0], e => e.type == "folder");
            });
            Draw();
        }

        IEnumerator LoadRecent()
        {
            yield return Get("/api/files/recent?limit=40", json =>
            {
                recent = JsonUtility.FromJson<RecentList>(json)?.files ?? new Entry[0];
                foreach (var e in recent) e.type = "file";
                if (selected != null) selected = System.Array.Find(recent, e => e.path == selected.path);
            });
            Draw();
        }

        // what the list shows: the folder or the recent files
        Entry[] Shown => tab == Tab.Recent ? recent : listing?.entries ?? new Entry[0];

        // drawers: "All files" first, then the folders, then "+ New drawer"
        int TileCount => drawers.Length + 2;

        int Pages => tab == Tab.Drawers
            ? Mathf.Max(1, Mathf.CeilToInt(TileCount / (float)(TileCols * TileRows)))
            : Mathf.Max(1, Mathf.CeilToInt(Shown.Length / (float)Rows));

        void SetPage(int p)
        {
            page = Mathf.Clamp(p, 0, Pages - 1);
            Draw();
        }

        void Draw()
        {
            page = Mathf.Clamp(page, 0, Pages - 1);
            pageLabel.text = (page + 1) + " / " + Pages;
            foreach (var t in tabs) t.selected = (Tab)t.data == tab;
            foreach (var b in tools) Show(b, tab == Tab.Files);
            header.text = tab == Tab.Files ? "<b>Files" + (dir == "" ? "" : " / " + UiKit.Esc(dir.Replace("/", " / "))) + "</b>"
                : tab == Tab.Recent ? "<b>Changed last</b>" : "<b>Your drawers</b>  <color=#6c7a99>folders on the pc</color>";

            // drawers
            int per = TileCols * TileRows;
            for (int i = 0; i < tiles.Count; i++)
            {
                var t = tiles[i];
                int k = page * per + i;
                bool on = tab == Tab.Drawers && k < TileCount;
                Show(t, on);
                if (!on) continue;
                if (k == 0)
                {
                    t.data = new Entry { name = "", path = "", type = "folder" };
                    t.label.text = "<b>All files</b>\n<color=#9fb0d0>everything, like Explorer</color>";
                    t.color = new Color(0.1f, 0.3f, 0.42f, 0.95f);
                }
                else if (k == TileCount - 1)
                {
                    t.data = null;
                    t.label.text = "<b>+ New drawer</b>\n<color=#9fb0d0>a new folder</color>";
                    t.color = new Color(0.16f, 0.2f, 0.3f, 0.95f);
                }
                else
                {
                    var e = drawers[k - 1];
                    t.data = e;
                    var name = e.name.Length > 22 ? e.name.Substring(0, 21) + ".." : e.name;
                    t.label.text = "<b>" + UiKit.Esc(name) + "</b>\n<color=#ffd27a>" + e.count + (e.count == 1 ? " item" : " items") + "</color>";
                    t.color = DrawerColor(e.name);
                }
            }

            // list (files or recent)
            var es = Shown;
            bool list = tab != Tab.Drawers;
            for (int i = 0; i < Rows; i++)
            {
                int k = page * Rows + i;
                var r = rows[i];
                bool on = list && k < es.Length;
                Show(r, on);
                if (!on) continue;
                var e = es[k];
                r.data = e;
                r.selected = selected != null && selected.path == e.path;
                var name = tab == Tab.Recent ? e.path : e.name;
                if (name.Length > 40) name = (tab == Tab.Recent ? ".." + name.Substring(name.Length - 38) : name.Substring(0, 39) + "...");
                r.label.text = e.type == "folder"
                    ? "<color=#ffd27a>[ ]</color>  " + UiKit.Esc(name) + "  <color=#6c7a99>" + e.count + "</color>"
                    : "<color=#8fb0e0>" + Tag(e.kind) + "</color>  " + UiKit.Esc(name) + "  <color=#6c7a99>" + UiKit.Size(e.size) + "</color>";
            }
            if (list && es.Length == 0 && !loading) status.text = tab == Tab.Recent ? "Nothing yet" : "Empty folder";

            bool file = list && selected != null && selected.type == "file";
            bool card = file && selected.kind != "canvas" && selected.kind != "other";
            actions[0].off = !card;
            actions[1].off = !(file && (selected.kind == "md" || selected.kind == "txt" || selected.kind == "pdf"));
            actions[2].off = !file;
            actions[2].label.text = confirmDelete ? "Sure? Delete" : "Delete";
            foreach (var a in actions) Show(a, file);
        }

        static void Show(UiButton b, bool on)
        {
            b.t.gameObject.SetActive(on);
            b.label.gameObject.SetActive(on);
        }

        // each drawer keeps its own colour (from its name), so you find it by colour too
        static Color DrawerColor(string name)
        {
            int h = 0;
            foreach (var ch in name ?? "") h = h * 31 + ch;
            float hue = Mathf.Abs(h % 360) / 360f;
            var c = Color.HSVToRGB(hue, 0.55f, 0.42f);
            return new Color(c.r, c.g, c.b, 0.95f);
        }

        static string Tag(string kind)
        {
            switch (kind)
            {
                case "md": return "MD ";
                case "txt": return "TXT";
                case "pdf": return "PDF";
                case "image": return "IMG";
                case "canvas": return "CNV";
                default: return "...";
            }
        }

        void PickDrawer(Entry e)
        {
            if (e == null) { StartCoroutine(NewDrawer()); return; }
            Go(e.path);
        }

        void Pick(Entry e)
        {
            if (e == null) return;
            if (e.type == "folder") { Go(e.path); return; }
            selected = selected != null && selected.path == e.path ? null : e;
            confirmDelete = false;
            Draw();
        }

        void AddSelected(bool read)
        {
            if (selected == null || docs == null) return;
            var at = root.position + root.right * (W / 2f + 0.16f) + Vector3.up * 0.05f; // next to the panel
            docs.AddFile(selected.path, selected.kind, at, read);
            status.text = "Added " + selected.name;
        }

        IEnumerator NewNote()
        {
            if (docs == null) yield break;
            yield return Post("/api/files/text", new NoteRequest { dir = dir, name = "New note", text = "" }, ok => { Refresh(); status.text = "Note made, it is on the pc too"; });
        }

        IEnumerator NewDrawer()
        {
            if (docs == null) yield break;
            yield return Post("/api/files/folder", new FolderRequest { dir = "", name = "New drawer" }, ok =>
            {
                StartCoroutine(LoadDrawers());
                status.text = "Made. Rename it on the pc";
            });
        }

        IEnumerator Delete(UiButton b)
        {
            if (selected == null) yield break;
            if (!confirmDelete) { confirmDelete = true; Draw(); yield break; }
            var path = selected.path;
            yield return Post("/api/files/trash", new PathRequest { path = path }, ok => { selected = null; Reload(); status.text = "Moved to .trash"; });
        }

        IEnumerator Post(string path, object body, System.Action<string> done)
        {
            using (var req = Http.Post(docs.server + path, body, 20))
            {
                yield return req.SendWebRequest();
                if (Http.Ok(req)) done(req.downloadHandler.text);
                else status.text = Http.ErrorOf(req);
            }
        }


        // something changed on the pc: list it again if this tab shows it
        void OnFilesChanged(List<string> paths)
        {
            if (!open || loading) return;
            if (tab == Tab.Recent) { StartCoroutine(LoadRecent()); return; }
            foreach (var p in paths)
            {
                int i = p.LastIndexOf('/');
                var parent = i < 0 ? "" : p.Substring(0, i);
                if (tab == Tab.Drawers) { StartCoroutine(LoadDrawers()); return; } // counts change too
                if (parent == dir || p == dir) { Refresh(); return; }
            }
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.tabKey.wasPressedThisFrame) Toggle();
            if (!open) return;
            var live = new List<UiButton> { close };
            foreach (var l in new[] { tabs, tools, rows, tiles, paging, actions })
                foreach (var b in l) if (b.t.gameObject.activeSelf) live.Add(b);
            ui.Handle(live, blockers);
        }

        void LateUpdate()
        {
            if (!open) return;
            // panel: tabs, header (+ tools in Files), the list or the drawers, page row, actions
            float listH = Rows * RowH;
            float h = Pad + TabH + 0.012f + 0.022f + 0.034f + listH + 0.034f + 0.04f + Pad;
            panel.localPosition = new Vector3(0f, -h / 2f, 0.002f);
            panel.localScale = new Vector3(W, h, 1f);
            float x0 = -W / 2f + Pad, y = -Pad - TabH / 2f;
            float x = x0;
            foreach (var t in tabs) { ui.Place(t, new Vector3(x + t.size.x / 2f, y, -0.001f)); x += t.size.x + 0.006f; }
            ui.Place(close, new Vector3(W / 2f - Pad - close.size.x / 2f, y, -0.001f));
            y -= TabH / 2f + 0.012f;
            header.transform.localPosition = new Vector3(x0, y, -0.002f);
            status.transform.localPosition = new Vector3(x0 + 0.22f, y - 0.003f, -0.002f);
            y -= 0.022f + 0.017f;
            x = x0;
            foreach (var b in tools) { ui.Place(b, new Vector3(x + b.size.x / 2f, y, -0.001f)); x += b.size.x + 0.006f; }
            y -= 0.017f + 0.004f;
            if (tab == Tab.Drawers) y += 0.034f; // no tools row: the drawers go up
            float top = y;
            for (int i = 0; i < Rows; i++)
            {
                y -= RowH / 2f;
                ui.Place(rows[i], new Vector3(0f, y, -0.001f));
                y -= RowH / 2f;
            }
            // drawers fill the list area, 2 across
            float th = tiles[0].size.y, tw = tiles[0].size.x;
            for (int i = 0; i < tiles.Count; i++)
            {
                int col = i % TileCols, row = i / TileCols;
                ui.Place(tiles[i], new Vector3(x0 + tw / 2f + col * (tw + 0.01f), top - th / 2f - row * (th + 0.01f), -0.001f));
            }
            if (tab == Tab.Drawers) y -= 0.034f;
            y -= 0.017f;
            ui.Place(paging[0], new Vector3(-0.06f, y, -0.001f));
            pageLabel.transform.localPosition = new Vector3(0f, y, -0.002f);
            ui.Place(paging[1], new Vector3(0.06f, y, -0.001f));
            y -= 0.017f + 0.022f;
            x = x0;
            foreach (var a in actions) { ui.Place(a, new Vector3(x + a.size.x / 2f, y, -0.001f)); x += a.size.x + 0.008f; }
        }
    }
}
