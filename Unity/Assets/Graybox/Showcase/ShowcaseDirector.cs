#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace Storypinner
{
    // a scripted walk through the room for a showcase video, only in the editor and only when the
    // STORYPINNER_SHOWCASE environment variable names a folder (see Editor/ShowcaseRecorder.cs).
    // it does what your hands would do by calling the same methods the buttons call, moves the camera,
    // writes a caption at the bottom and saves every frame (30 fps) as a jpg into that folder
    [DefaultExecutionOrder(30000)] // after everything else has laid out its panels this frame
    public class ShowcaseDirector : MonoBehaviour
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static string outDir;

        Camera cam;
        DocCards docs;
        FileExplorer explorer;
        CardBurst burst;
        CardDetails details;
        RenderTexture rt;
        Texture2D grab;
        int frame;
        TextMesh caption;
        Transform captionBack;
        Vector3 camPos, eye, fwd, right;
        SpawnIntro intro;
        Quaternion camRot;
        Vector3? lookAt;
        float moveSpeed = 1.5f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            outDir = System.Environment.GetEnvironmentVariable("STORYPINNER_SHOWCASE");
            if (string.IsNullOrEmpty(outDir)) return;
            System.IO.Directory.CreateDirectory(outDir);
            // the scratch document server (a copy of the vault + a fake model), never your real room
            var server = System.Environment.GetEnvironmentVariable("STORYPINNER_SHOWCASE_SERVER") ?? "http://127.0.0.1:3495";
            var d = FindAnyObjectByType<DocCards>();
            if (d != null) { d.servers = new[] { server }; d.server = server; }
            new GameObject("Showcase Director").AddComponent<ShowcaseDirector>();
        }

        void Start()
        {
            Time.captureFramerate = 30;
            cam = Camera.main;
            docs = FindAnyObjectByType<DocCards>();
            explorer = FindAnyObjectByType<FileExplorer>();
            burst = FindAnyObjectByType<CardBurst>();
            details = FindAnyObjectByType<CardDetails>();
            // the camera is ours, not the headset's (nor the device simulator's)
            foreach (var c in cam.GetComponents<Behaviour>())
                if (c.GetType().Name.Contains("TrackedPoseDriver")) c.enabled = false;
            var sim = GameObject.Find("XR Device Simulator");
            if (sim != null) sim.SetActive(false);
            cam.fieldOfView = 55f;
            cam.transform.SetParent(null, true);
            rt = new RenderTexture(1920, 1080, 24) { antiAliasing = 4 };
            grab = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            MakeCaption();
            // the board strip and your own floating pictures (kept on this pc) stay out of the video;
            // the recorder puts floating_cards.json back afterwards, so nothing of yours changes
            var boards = FindAnyObjectByType<BoardPanel>();
            if (boards != null) boards.gameObject.SetActive(false);
            var bar = FindAnyObjectByType<HandBar>();
            if (bar != null) bar.gameObject.SetActive(false);
            StartCoroutine(HideFloating());
            var part = System.Environment.GetEnvironmentVariable("STORYPINNER_SHOWCASE_PART");
            StartCoroutine(Run(part == "book" ? PlayBook() : part == "branch" ? PlayBranch() : part == "inspire" ? PlayInspire() : part == "group" ? PlayGroup() : Play()));
        }

        IEnumerator HideFloating()
        {
            yield return null;
            var list = (IList)GetField(burst, "cards");
            for (int i = list.Count - 1; i >= 0; i--)
                if ((bool)GetField(list[i], "free"))
                {
                    var t = (Transform)GetField(list[i], "t");
                    if (t != null) Destroy(t.gameObject);
                    list.RemoveAt(i);
                }
        }

        // ---------- the story of the video ----------

        IEnumerator Play()
        {
            yield return Wait(1.6f);
            LoadIn();
            yield return Wait(3f);
            Say("Storypinner: your own room at night, in VR");
            Look(eye + fwd * 4f + Vector3.up * 0.8f);
            yield return Wait(3f);
            Look(eye + fwd * 2f);
            yield return Wait(1.2f);

            // the wrist panel
            Say("Turn the inside of your left wrist to you and tap it: your drawers open");
            explorer.Show();
            var panel = cam.transform.position + fwd * 0.55f - Vector3.up * 0.34f;
            Pose(eye - fwd * 0.08f - Vector3.up * 0.12f, camRot, false);
            Look(panel);
            yield return Wait(3.5f);
            Say("Drawers = the folders on your pc (an Obsidian vault). Open one");
            Call(explorer, "Go", "Capitole", false);
            yield return Wait(2f);
            var story = FindEntry("Capitole/Fata cu felinarul.md");
            if (story != null) Call(explorer, "Pick", story);
            yield return Wait(1.6f);
            Say("Tap a file, then Add to room: it becomes a card");
            Call(explorer, "AddSelected", false);
            yield return Wait(2.2f);
            Say("Recent: what changed last, on the pc or here");
            SetTab(2);
            yield return Wait(2.5f);
            SetTab(0);
            yield return Wait(1f);
            explorer.Hide();
            Pose(eye, camRot, false);

            // the cards where we want them
            var s = eye + fwd * 0.95f - right * 0.34f - Vector3.up * 0.08f;
            docs.AddFile("Capitole/Fata cu felinarul.md", "md", s, false);
            docs.AddFile("Idei.txt", "txt", eye + fwd * 1.0f + right * 0.42f - Vector3.up * 0.02f, false);
            docs.AddFile("Lumea/Felinarul.png", "image", eye + fwd * 1.1f + right * 0.05f + Vector3.up * 0.33f, false);
            Look(eye + fwd * 1f + Vector3.up * 0.05f);
            Say("Files from the pc float in the room: text, pdf, pictures");
            yield return Until(() => Card("Idei") != null && Card("Fata cu felinarul") != null, 10f);
            yield return Wait(2.5f);

            // a wire
            var storyCard = Card("Fata cu felinarul");
            var idei = Card("Idei");
            if (storyCard == null || idei == null) { Debug.LogWarning("Showcase: cards missing"); yield break; }
            Say("Pinch a card: its menu");
            Call(docs, "OpenMenu", storyCard);
            yield return Wait(2.5f);
            Say("Draw a wire, then pinch another card: they stay tied");
            ClickMenu("Draw a wire");
            yield return Wait(1f);
            Call(docs, "TieWire", storyCard, idei);
            yield return Wait(2.5f);

            // 3 paths
            Say("3 paths: the AI gives three ways the story can go on");
            Call(docs, "OpenMenu", storyCard);
            yield return Wait(1.5f);
            ClickMenu("3 paths");
            yield return Until(() => Count("path") >= 3, 20f);
            Say("They branch out of the card");
            yield return Wait(3f);
            var mid = Cards("path");
            var pick = mid.Count > 1 ? mid[1] : mid.Count > 0 ? mid[0] : null;
            if (pick != null)
            {
                Say("Follow this path: keep one, it joins the chain");
                Call(docs, "OpenMenu", pick);
                yield return Wait(2f);
                ClickMenu("Follow this path");
                yield return Wait(3f);
            }

            // the book around you
            Say("Scenes: the book is laid out around you, one card per chapter");
            Call(docs, "OpenMenu", storyCard);
            yield return Wait(1.2f);
            ClickMenu("Scenes");
            yield return Until(() => Count("scene") >= 3, 20f);
            Pose(eye - fwd * 0.55f + Vector3.up * 0.05f, camRot, false);
            Look(eye + fwd * 0.9f + right * 0.6f - Vector3.up * 0.3f);
            yield return Wait(3.5f);
            var scenes = Cards("scene");
            if (scenes.Count > 1)
            {
                Say("Read a scene, then Next scene walks the chain");
                Pose(eye - fwd * 0.1f, camRot, false);
                Look(Pos(scenes[1]) + right * 0.15f);
                yield return Wait(1.2f);
                Call(docs, "OpenMenu", scenes[1]);
                yield return Wait(1f);
                ClickMenu("Read");
                yield return Wait(2.5f);
                ClickReader("Next scene");
                yield return Wait(3f);
                Call(docs, "CloseReader");
            }

            // pictures: tags, + and similar
            Pose(eye, camRot, false);
            Look(eye + fwd * 2f);
            docs.Toggle();
            yield return Wait(1f);
            Say("Clap: your pictures come around you in a ring");
            Call(burst, "Show", eye + fwd * 0.4f);
            yield return Wait(3.5f);
            var ring = NearestRingCard();
            if (ring != null)
            {
                SetField(ring, "free", true); // as if you pulled it out of the ring and let it float
                var t = (Transform)GetField(ring, "t");
                var info = (CardBurst.CardInfo)GetField(ring, "info");
                var toCard = (t.position - eye).normalized;
                Pose(t.position - toCard * 0.75f, camRot, false);
                Look(t.position + Vector3.Cross(Vector3.up, toCard) * 0.06f);
                yield return Wait(1.2f);
                Say("Tap a picture: what it is, and its tags");
                details.Toggle(t, info);
                yield return Wait(3f);
                Say("+ : more like it, and your files about it");
                Call(details, "TogglePlus", (object)null);
                yield return Wait(3.5f);
                var tags = (string[])GetField(details, "tags");
                if (tags != null && tags.Length > 0)
                {
                    Say("Tap a tag: the ring shows the pictures with that tag");
                    Call(details, "PickTag", tags[Mathf.Min(1, tags.Length - 1)]);
                    yield return Wait(4f);
                }
            }
            Say("Everything is saved on the pc and in Room.canvas (Obsidian / whiteboard)");
            Look(eye + fwd * 3f + Vector3.up * 0.4f);
            yield return Wait(3.5f);
        }

        // every part: stand at the spawn point looking into the room, play the part, then tell the recorder it is done
        IEnumerator Run(IEnumerator part)
        {
            intro = FindAnyObjectByType<SpawnIntro>();
            Vector3 spawn = intro != null ? intro.spawnPoint : Vector3.zero, look = intro != null ? intro.lookPoint : Vector3.forward * 5f;
            fwd = look - spawn; fwd.y = 0f; fwd.Normalize();
            right = Vector3.Cross(Vector3.up, fwd);
            eye = spawn + Vector3.up * 1.6f;
            Pose(eye, Quaternion.LookRotation(fwd), true);
            Say("");
            yield return part;
            Say("");
            yield return Wait(0.4f);
            System.IO.File.WriteAllText(System.IO.Path.Combine(outDir, "done.txt"), frame.ToString());
            enabled = false;
        }

        // the "nod to load in" screen goes away
        void LoadIn()
        {
            if (intro != null) Call(intro, "Load");
        }

        // branching ideas: 3 paths, pick one, its dropdown goes on from it, branch again
        IEnumerator PlayBranch()
        {
            yield return Wait(0.3f);
            LoadIn();
            yield return Wait(2.6f);
            var at = eye + fwd * 1.0f - right * 0.55f + Vector3.up * 0.02f;
            docs.AddFile("Capitole/Fata cu felinarul.md", "md", at, false);
            Pose(eye + fwd * 0.05f - right * 0.1f, camRot, false);
            Look(at + right * 0.35f);
            Say("A story on a card. Where can it go next?");
            yield return Until(() => Card("Fata cu felinarul") != null, 15f);
            yield return Wait(2.5f);
            var story = Card("Fata cu felinarul");
            Say("Its dropdown: 3 paths");
            Call(docs, "OpenMenu", story);
            yield return Wait(2f);
            ClickMenu("3 paths");
            yield return Until(() => Count("path") >= 3, 20f);
            Say("Three ideas branch out of it: a quiet one, a surprising one, a darker one");
            yield return Wait(1f);
            var paths = Cards("path");
            var pick = paths[1];
            Pose(Pos(pick) - fwd * 0.95f - right * 0.1f, camRot, false);
            Look(Pos(pick) - right * 0.12f);
            yield return Wait(5f);
            Say("Pick one: Follow this path");
            Call(docs, "OpenMenu", pick);
            yield return Wait(2.2f);
            ClickMenu("Follow this path");
            yield return Wait(0.5f);
            Say("The other two leave, the dropdown stays on your path: go on from it");
            Pose(Pos(pick) - fwd * 0.75f + right * 0.05f, camRot, false);
            Look(Pos(pick) + right * 0.12f);
            yield return Wait(3.5f);
            Say("Continue text: the story goes on from the path you chose");
            ClickMenu("Continue text");
            yield return Until(() => Cards("answer").Count >= 2, 20f);
            var cont = Cards("answer").Find(c => GetField(c, "parent") == pick);
            if (cont != null)
            {
                Pose(Pos(cont) - fwd * 0.7f, camRot, false);
                Look(Pos(cont));
            }
            yield return Wait(4.5f);
            if (cont != null)
            {
                Say("And branch again, from any card");
                Call(docs, "OpenMenu", cont);
                yield return Wait(1.6f);
                ClickMenu("3 paths");
                yield return Until(() => Count("path") >= 3, 20f);
                Pose(eye - fwd * 0.25f + right * 0.1f, camRot, false);
                Look(Pos(cont) + right * 0.2f - Vector3.up * 0.05f);
                yield return Wait(4.5f);
            }
            Say("Every idea is a note on your pc, and lines in Room.canvas");
            Pose(eye - fwd * 0.4f, camRot, false);
            Look(at + right * 0.7f);
            yield return Wait(3.5f);
        }

        // moving a whole group: a story with its 3 paths and a wired card, picked up and carried together
        IEnumerator PlayGroup()
        {
            yield return Wait(0.3f);
            LoadIn();
            yield return Wait(2.6f);
            var at = eye + fwd * 1.05f - right * 0.5f + Vector3.up * 0.05f;
            docs.AddFile("Capitole/Fata cu felinarul.md", "md", at, false);
            docs.AddFile("Idei.txt", "txt", at - right * 0.32f - Vector3.up * 0.12f, false);
            Pose(eye + right * 0.05f, camRot, false);
            Look(at + right * 0.3f);
            Say("A story, an idea card, and the story's 3 paths");
            yield return Until(() => Card("Fata cu felinarul") != null && Card("Idei") != null, 15f);
            yield return Wait(1f);
            var story = Card("Fata cu felinarul");
            Call(docs, "TieWire", story, Card("Idei"));
            Call(docs, "OpenMenu", story);
            yield return Wait(0.8f);
            ClickMenu("3 paths");
            yield return Until(() => Count("path") >= 3, 20f);
            yield return Wait(3f);

            Say("Its menu: Move group, with everything tied to it");
            Call(docs, "OpenMenu", story);
            yield return Wait(3f);
            Call(docs, "CloseMenu");

            // the real thing is a pinch held still: here the card is "held" by a stand-in hand
            Say("Or pinch the card and hold still: everything tied to it lights up");
            SetField(story, "holder", new PinchRay.Hand());
            Call(docs, "StartGroup", story);
            yield return Wait(2.5f);
            Say("Move your hand: the whole group comes along");
            var t = (Transform)GetField(story, "t");
            Vector3 from = t.position, to = from + right * 0.75f + Vector3.up * 0.12f + fwd * 0.15f;
            Look(from + right * 0.65f);
            for (float k = 0f; k < 1f; k += Time.deltaTime / 3.5f)
            {
                t.position = Vector3.Lerp(from, to, Mathf.SmoothStep(0f, 1f, k));
                Call(docs, "FollowGroup", story);
                yield return null;
            }
            t.position = to;
            Call(docs, "FollowGroup", story);
            yield return Wait(1.2f);
            Say("Let go: it stays there, the 2D whiteboard (Room.canvas) moves too");
            SetField(story, "holder", null);
            Call(docs, "EndGroup", story);
            Call(docs, "MarkDirty");
            yield return Wait(3.5f);
        }

        // inspiration images: the story -> picture descriptions -> your own pictures (local CLIP) around the card
        IEnumerator PlayInspire()
        {
            yield return Wait(0.3f);
            LoadIn();
            yield return Wait(2.6f);
            var at = eye + fwd * 1.05f + Vector3.up * 0.02f;
            docs.AddFile("Capitole/Fata cu felinarul.md", "md", at, false);
            Look(at);
            Say("A story on a card");
            yield return Until(() => Card("Fata cu felinarul") != null, 15f);
            yield return Wait(2.2f);
            var story = Card("Fata cu felinarul");
            Say("Its dropdown: Inspiration images");
            Call(docs, "OpenMenu", story);
            yield return Wait(2f);
            ClickMenu("Inspiration images");
            Pose(eye + fwd * 0.35f + right * 0.08f, camRot, false);
            Look(at + right * 0.16f);
            Say("The model reads the story and writes what to look for: a place, a look, a mood");
            yield return Until(() => Count("inspo") >= 1, 60f);
            Say("Your own pictures, found by the local CLIP model, a varied set around the card");
            Pose(eye - fwd * 0.2f, camRot, false);
            Look(at - Vector3.up * 0.02f);
            yield return Wait(5f);
            var pics = Cards("inspo");
            if (pics.Count > 0)
            {
                var pick = pics[Mathf.Min(2, pics.Count - 1)];
                Say("Tap one: what it was found for, and what to do with it");
                Pose(Pos(pick) - fwd * 0.75f + right * 0.1f, camRot, false);
                Look(Pos(pick) + right * 0.12f);
                Call(docs, "OpenMenu", pick);
                yield return Wait(4f);
                Say("Keep in room: saved in Inspiration on your pc, tied to the story");
                ClickMenu("Keep in room");
                yield return Until(() => (string)GetField(pick, "kind") == "image", 30f);
                yield return Wait(3f);
                if (pics.Count > 1)
                {
                    var other = pics[pics.Count - 1];
                    Say("Not this one: it goes away");
                    Pose(Pos(other) - fwd * 0.8f + right * 0.1f, camRot, false);
                    Look(Pos(other) + right * 0.12f);
                    Call(docs, "OpenMenu", other);
                    yield return Wait(2f);
                    ClickMenu("Not this one");
                    yield return Wait(2f);
                }
                Say("Clear pictures on the story: the ones you kept stay");
                Pose(eye - fwd * 0.2f, camRot, false);
                Look(at);
                Call(docs, "OpenMenu", story);
                yield return Wait(2f);
                ClickMenu("Clear pictures");
                yield return Wait(3.5f);
            }
        }

        // a pdf in the room, opened as a book
        IEnumerator PlayBook()
        {
            yield return Wait(0.3f);
            LoadIn();
            yield return Wait(2.6f);
            var book = FindAnyObjectByType<BookReader>();
            const string path = "Capitole/Fata cu felinarul (carte).pdf";
            var at = eye + fwd * 0.8f - Vector3.up * 0.12f;
            Look(at);
            docs.AddFile(path, "pdf", at, false);
            Say("A pdf in the room: a pile of pages, its first page on top");
            yield return Until(() => { var c = Card("Fata cu felinarul (carte)"); if (c == null || !(bool)GetField(c, "cover")) return false; var tex = ((Material)GetField(c, "mat")).GetTexture("_BaseMap"); return tex != null && tex.width > 300; }, 30f);
            var card = Card("Fata cu felinarul (carte)");
            Pose(eye + fwd * 0.3f, camRot, false);
            yield return Wait(3.5f);
            if (card == null) yield break;

            Pose(eye - fwd * 0.12f + Vector3.up * 0.02f, camRot, false);
            yield return Wait(1.2f);
            Say("Tap it: the pile opens into the book, the chapters come out by themselves");
            Call(docs, "ToggleMenu", card);
            yield return Wait(0.1f);
            var top = ((Transform)GetField(book, "root")).position;
            Look(top - Vector3.up * 0.3f);
            yield return Until(() => ((System.Array)GetField(book, "chapters")).Length > 0, 30f);
            yield return Wait(3f);
            Say("Its own table of contents on the left, the real page on the right");
            yield return Wait(3.5f);
            Say("Tap the right half of the page: next page");
            Call(book, "Turn", 1);
            yield return Wait(2.2f);
            Call(book, "Turn", 1);
            yield return Wait(2.4f);
            Say("Tap a chapter: you jump there");
            var chapters = (System.Array)GetField(book, "chapters");
            if (chapters.Length > 5) Call(book, "JumpTo", chapters.GetValue(5));
            yield return Wait(3f);
            Say("Text: the same page as plain text");
            SetField(book, "textMode", true);
            Call(book, "Show", (int)GetField(book, "page"));
            yield return Wait(3.5f);
            SetField(book, "textMode", false);
            Call(book, "Show", (int)GetField(book, "page"));
            Say("A+ : the whole book bigger, to read from further away");
            SetField(book, "scale", 1.3f);
            Pose(eye - fwd * 0.35f + Vector3.up * 0.02f, camRot, false);
            Look(top - Vector3.up * 0.38f);
            yield return Wait(3.5f);
            SetField(book, "scale", 1f);
            yield return Wait(0.3f);
            book.Hide();

            Say("Cards: the chapters laid around you, the pile comes back");
            Pose(eye - fwd * 0.5f, camRot, false);
            Look(eye + fwd * 0.8f + right * 0.5f - Vector3.up * 0.35f);
            docs.LayOutChapters((DocCards.Doc)GetField(card, "doc"));
            yield return Until(() => Count("scene") >= 3, 30f);
            yield return Wait(4f);
        }

        // ---------- camera ----------

        void Pose(Vector3 p, Quaternion r, bool snap)
        {
            camPos = p;
            camRot = r;
            if (snap) cam.transform.SetPositionAndRotation(p, r);
        }

        void Look(Vector3 target) => lookAt = target;

        void LateUpdate()
        {
            if (lookAt.HasValue) camRot = Quaternion.LookRotation(lookAt.Value - camPos);
            float k = 1f - Mathf.Exp(-Time.deltaTime * moveSpeed * 2f);
            cam.transform.position = Vector3.Lerp(cam.transform.position, camPos, k);
            cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation, camRot, k);
            if (captionBack != null) captionBack.gameObject.SetActive(!string.IsNullOrEmpty(caption.text));
            Capture();
        }

        void Capture()
        {
            var old = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = old;
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            grab.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            grab.Apply(false);
            RenderTexture.active = prev;
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(outDir, $"f{frame:00000}.jpg"), grab.EncodeToJPG(92));
            frame++;
        }

        // ---------- caption ----------

        void MakeCaption()
        {
            var intro = FindAnyObjectByType<SpawnIntro>();
            var overlay = intro != null ? intro.overlay : null;
            var go = new GameObject("Caption");
            go.transform.SetParent(cam.transform, false);
            go.transform.localPosition = new Vector3(0f, -0.272f, 0.6f);
            caption = go.AddComponent<TextMesh>();
            caption.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            caption.fontSize = 64;
            caption.characterSize = 0.0024f;
            caption.anchor = TextAnchor.MiddleCenter;
            caption.alignment = TextAlignment.Center;
            if (overlay != null)
            {
                var tm = new Material(overlay) { renderQueue = 4011, mainTexture = caption.font.material.mainTexture };
                tm.color = Color.white;
                go.GetComponent<MeshRenderer>().sharedMaterial = tm;
                Font.textureRebuilt += f => { if (f == caption.font) tm.mainTexture = f.material.mainTexture; };
                var back = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Destroy(back.GetComponent<Collider>());
                back.transform.SetParent(cam.transform, false);
                back.transform.localPosition = new Vector3(0f, -0.272f, 0.601f);
                back.transform.localScale = new Vector3(0.7f, 0.042f, 1f);
                var bm = new Material(overlay) { renderQueue = 4010 };
                bm.color = new Color(0f, 0f, 0f, 0.55f);
                back.GetComponent<MeshRenderer>().sharedMaterial = bm;
                captionBack = back.transform;
            }
        }

        void Say(string s) => caption.text = s;

        // ---------- waiting ----------

        static IEnumerator Wait(float s) { yield return new WaitForSeconds(s); }

        static IEnumerator Until(System.Func<bool> ok, float max)
        {
            float t = 0f;
            while (!ok() && t < max) { t += Time.deltaTime; yield return null; }
        }

        // ---------- reaching into the components (what the hands would press) ----------

        static object Call(object o, string name, params object[] args)
        {
            foreach (var m in o.GetType().GetMethods(Any))
            {
                if (m.Name != name || m.GetParameters().Length != args.Length) continue;
                var r = m.Invoke(o, args);
                if (r is IEnumerator e && o is MonoBehaviour mb) mb.StartCoroutine(e);
                return r;
            }
            Debug.LogWarning("Showcase: no method " + name);
            return null;
        }

        static object GetField(object o, string name) => o?.GetType().GetField(name, Any)?.GetValue(o);
        static void SetField(object o, string name, object v) => o?.GetType().GetField(name, Any)?.SetValue(o, v);

        void SetTab(int i)
        {
            var tabType = typeof(FileExplorer).GetNestedType("Tab", BindingFlags.NonPublic);
            Call(explorer, "SetTab", System.Enum.ToObject(tabType, i));
        }

        FileExplorer.Entry FindEntry(string path)
        {
            var listing = GetField(explorer, "listing");
            var es = (FileExplorer.Entry[])GetField(listing, "entries");
            return es == null ? null : System.Array.Find(es, e => e.path == path);
        }

        IList DocList() => (IList)GetField(docs, "cards");

        object Card(string title)
        {
            foreach (var c in DocList())
                if (((string)GetField(c, "title") ?? "").StartsWith(title) && GetField(c, "rid") != null) return c;
            return null;
        }

        List<object> Cards(string kind)
        {
            var l = new List<object>();
            foreach (var c in DocList()) if ((string)GetField(c, "kind") == kind) l.Add(c);
            return l;
        }

        int Count(string kind) => Cards(kind).Count;

        Vector3 Pos(object card) => ((Transform)GetField(card, "t")).position;

        void ClickMenu(string label) => ClickIn("menuButtons", label);
        void ClickReader(string label) => ClickIn("readerButtons", label);

        void ClickIn(string list, string label)
        {
            foreach (var b in (IList)GetField(docs, list))
            {
                if (b is UiButton u && u.label.text.StartsWith(label) && !u.off) { u.hover = 1f; u.click?.Invoke(u); return; }
            }
            Debug.LogWarning("Showcase: no button " + label);
        }

        object NearestRingCard()
        {
            object best = null;
            float bestA = 999f;
            foreach (var c in (IList)GetField(burst, "cards"))
            {
                var t = (Transform)GetField(c, "t");
                var info = GetField(c, "info") as CardBurst.CardInfo;
                if (t == null || !t.gameObject.activeInHierarchy || info == null || info.id <= 0) continue;
                var to = t.position - cam.transform.position;
                if (to.magnitude > 1.5f) continue;
                float a = Vector3.Angle(fwd, to);
                if (a < bestA) { bestA = a; best = c; }
            }
            return best;
        }
    }
}
#endif
