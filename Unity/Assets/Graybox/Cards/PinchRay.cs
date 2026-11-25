using System;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Hands;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Casters;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;

namespace Storypinner
{
    // our own hand rays (the toolkit ones were laggy and grabbed random stuff)
    // - starts at the index knuckle and goes where the index finger points, stays still when you pinch
    // - hidden when you look at your palm
    // - the dot shows where it hits a card, pinch = grab that card
    // - pinch is detected from the finger joints here, CardBurst and the ui read Hands
    [DefaultExecutionOrder(-300)] // before everything that reads the hands
    public class PinchRay : MonoBehaviour
    {
        public Material lineMaterial;        // Storypinner/Line
        public Material dotMaterial;         // Storypinner/Card
        public float pinchStart = 0.015f;    // fingers closer than this = pinch
        public float pinchHold = 0.08f;      // ...for at least this long
        public float pinchEnd = 0.022f;      // fingers further than this = pinch over (small gap so letting go feels quick)
        public float pinchOpen = 0.05f;      // fingers closer than this = getting ready to pinch, ray stops following the finger
        public float pinchSmooth = 0.03f;    // smoothing of the finger gap (seconds)
        public float pinchView = 55f;        // new pinch only if the hand is this close to where you look (degrees)
        public float lineLength = 3f;
        public float minHeadDistance = 0.28f; // hand closer to the head than this = quest tracks the fingers badly, no new pinch / flick
        public float closeRelease = 0.12f;   // when that close, fingers have to stay apart this long to let go (tracking jitters)

        public class Hand
        {
            public bool left, tracked, visible, pinching, pinchDown, pinchUp;
            public bool hovering, holding;   // aiming at something / holding a card
            public bool tooClose;            // hand right in front of your face / chest, fingers are guessed there
            public float openSince = -1f;
            public float gap = -1f;          // smoothed thumb-index distance
            public Vector3 origin, dir, tip, thumb, point;
            public Quaternion rot = Quaternion.identity;   // palm rotation (for cards held by a corner)
            public float length = 3f;        // how long the line is (shorter when it hits something)
            public float uiDist = float.PositiveInfinity;  // distance to a ui panel the ray hits
            public float closeSince = -1f;
            public Vector3 palmDir;          // ray direction in palm space, used while pinching
            public LineRenderer line;
            public Transform dot;
            public Vector3 Pinch => (tip + thumb) * 0.5f;  // point between the fingers
        }

        public static readonly List<Hand> Hands = new List<Hand>();
        public static event Action Moved;    // hands were updated right before drawing

        readonly List<XRHandSubsystem> subsystems = new List<XRHandSubsystem>();
        readonly HashSet<Renderer> fixedHands = new HashSet<Renderer>();
        Transform trackingSpace;
        Camera cam;
        float nextScan;

        void Start()
        {
            cam = Camera.main;
            var xr = FindAnyObjectByType<XROrigin>();
            trackingSpace = xr != null && xr.CameraFloorOffsetObject != null ? xr.CameraFloorOffsetObject.transform : null;
            Hands.Clear();
            Hands.Add(new Hand { left = true, line = MakeLine("Left Pointer"), dot = MakeDot("Left Dot") });
            Hands.Add(new Hand { left = false, line = MakeLine("Right Pointer"), dot = MakeDot("Right Dot") });
        }

        void OnEnable() => Application.onBeforeRender += BeforeRender;
        void OnDisable() => Application.onBeforeRender -= BeforeRender;

        LineRenderer MakeLine(string name)
        {
            var l = new GameObject(name).AddComponent<LineRenderer>();
            l.transform.SetParent(transform, false);
            l.positionCount = 2;
            l.useWorldSpace = true;
            l.sharedMaterial = lineMaterial;
            l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            l.receiveShadows = false;
            l.enabled = false;
            return l;
        }

        // small white disc where the ray hits a card
        Transform MakeDot(string name)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(transform, false);
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n / 2f, n / 2f));
                    float a = Mathf.Clamp01((n / 2f - 2f - d) / 2f); // soft edge
                    float rim = d > n / 2f - 12f ? 1f : 0.85f;     // rim a bit brighter
                    tex.SetPixel(x, y, new Color(rim, rim, 1f, a));
                }
            tex.Apply();
            var mat = new Material(dotMaterial) { renderQueue = 3100 };
            mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", Color.white);
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            go.SetActive(false);
            return go.transform;
        }

        // turn off the toolkit rays (we only keep their aim direction) and fix the hand visuals.
        // runs every second because the hands only show up once the quest sees them
        void Scan()
        {
            foreach (var interactor in FindObjectsByType<NearFarInteractor>(FindObjectsInactive.Include))
            {
                interactor.enabled = false;
            }
            foreach (var line in FindObjectsByType<CurveVisualController>(FindObjectsInactive.Include))
            {
                line.enabled = false;
                if (line.lineRenderer != null) line.lineRenderer.enabled = false;
            }

            var rig = FindAnyObjectByType<XROrigin>();
            if (rig == null) return;
            foreach (var r in rig.GetComponentsInChildren<Renderer>(true))
            {
                // no hand shadows, they showed up as dark blobs in the window fog
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                // the meta hand has an invisible "DepthOnly" layer that cut hand shaped holes into
                // everything transparent drawn after it (buttons, panels, held card). draw the hand last instead
                if (r is LineRenderer || !fixedHands.Add(r)) continue;
                var mats = r.materials; // copies, so the sample materials dont change
                foreach (var m in mats)
                    if (m != null) m.renderQueue = m.shader != null && m.shader.name.Contains("DepthOnly") ? 3950 : 3960;
                r.materials = mats;
            }
        }

        void Update()
        {
            if (Time.time >= nextScan)
            {
                nextScan = Time.time + 1f;
                Scan();
            }
            Read(true);
        }

        // read the hands again right before drawing so the line doesnt lag behind
        [BeforeRenderOrder(200)]
        void BeforeRender()
        {
            Read(false);
            Moved?.Invoke();
            Draw();
        }

        // newFrame = also do pinch start / end (only once per frame, in Update)
        void Read(bool newFrame)
        {
            SubsystemManager.GetSubsystems(subsystems);
            var hs = subsystems.Find(s => s.running);
            foreach (var h in Hands)
            {
                if (newFrame)
                {
                    h.pinchDown = h.pinchUp = h.hovering = false;
                    h.length = lineLength;
                    h.uiDist = float.PositiveInfinity;
                }
                var hand = hs == null ? default : (h.left ? hs.leftHand : hs.rightHand);
                if (hs == null || !hand.isTracked ||
                    !Joint(hand, XRHandJointID.IndexProximal, out var knuckle) ||
                    !Joint(hand, XRHandJointID.IndexTip, out h.tip) ||
                    !Joint(hand, XRHandJointID.ThumbTip, out h.thumb))
                {
                    if (newFrame && h.pinching) h.pinchUp = true;
                    h.tracked = h.visible = h.pinching = false;
                    h.gap = -1f;
                    continue;
                }
                h.tracked = true;
                h.origin = knuckle;
                if (hand.GetJoint(XRHandJointID.Palm).TryGetPose(out var palm))
                    h.rot = trackingSpace != null ? trackingSpace.rotation * palm.rotation : palm.rotation;

                // the ray goes where the index finger points (knuckle -> middle joint).
                // when the fingers come together to pinch the finger bends, so from then on we keep
                // the last open direction stuck to the palm (it still turns with the hand)
                if (Joint(hand, XRHandJointID.IndexIntermediate, out var mid) &&
                    Vector3.Distance(h.tip, h.thumb) > pinchOpen)
                {
                    h.dir = (mid - knuckle).normalized;
                    h.palmDir = Quaternion.Inverse(h.rot) * h.dir;
                }
                else if (h.palmDir != Vector3.zero)
                    h.dir = h.rot * h.palmDir;
                else
                    h.dir = (h.tip - knuckle).normalized;
                // when you look at your palm the ray would point at you, so hide it
                h.visible = Vector3.Dot(h.dir, (knuckle - cam.transform.position).normalized) > 0.2f;

                // hand very close to the head: the cameras see it badly and the fingers jump around
                // (a bit of extra distance to stop being "close" so it doesnt flip every frame)
                float head = Vector3.Distance(knuckle, cam.transform.position);
                h.tooClose = head < minHeadDistance || (h.tooClose && head < minHeadDistance + 0.03f);

                if (newFrame)
                {
                    // finger gap smoothed a little, on the quest it jitters by a few mm every frame
                    float raw = Vector3.Distance(h.tip, h.thumb);
                    h.gap = h.gap < 0f ? raw : Mathf.Lerp(h.gap, raw, 1f - Mathf.Exp(-Time.deltaTime / pinchSmooth));
                    float d = h.gap;
                    // new pinches only where the cameras see the hand well (not at the edge of your view)
                    bool inView = Vector3.Angle(cam.transform.forward, knuckle - cam.transform.position) < pinchView;
                    // pinch only counts if the fingers stay together for a moment
                    if (d < pinchStart && !h.tooClose && (inView || h.pinching)) { if (h.closeSince < 0f) h.closeSince = Time.time; }
                    else h.closeSince = -1f;
                    if (d > pinchEnd) { if (h.openSince < 0f) h.openSince = Time.time; }
                    else h.openSince = -1f;
                    // letting go is instant normally, but near the head it has to last a moment
                    bool open = h.openSince >= 0f && (!h.tooClose || Time.time - h.openSince >= closeRelease);
                    if (!h.pinching && h.closeSince >= 0f && Time.time - h.closeSince >= pinchHold) { h.pinching = true; h.pinchDown = true; }
                    else if (h.pinching && open) { h.pinching = false; h.pinchUp = true; }
                }
            }
        }

        bool Joint(XRHand hand, XRHandJointID id, out Vector3 p)
        {
            p = Vector3.zero;
            if (!hand.GetJoint(id).TryGetPose(out var pose)) return false;
            p = trackingSpace != null ? trackingSpace.TransformPoint(pose.position) : pose.position;
            return true;
        }

        void Draw()
        {
            foreach (var h in Hands)
            {
                bool show = h.tracked && (h.visible || h.holding);
                bool onCard = show && (h.hovering || h.holding);
                h.line.enabled = show;
                h.dot.gameObject.SetActive(onCard);
                if (!show) continue;

                h.line.SetPosition(0, h.origin);
                h.line.SetPosition(1, onCard ? h.point : h.origin + h.dir * h.length);
                // on a card: thicker and brighter, holding: blue
                var c = h.holding ? new Color(0.45f, 0.75f, 1f) : Color.white;
                float a = onCard ? 0.95f : 0.35f;
                h.line.startWidth = onCard ? 0.006f : 0.004f;
                h.line.endWidth = onCard ? 0.004f : 0.001f;
                h.line.startColor = new Color(c.r, c.g, c.b, a * 0.6f);
                h.line.endColor = new Color(c.r, c.g, c.b, onCard ? a : 0f);

                if (onCard)
                {
                    var toHead = cam.transform.position - h.point;
                    h.dot.position = h.point + toHead.normalized * 0.01f;
                    h.dot.rotation = Quaternion.LookRotation(-toHead);
                    h.dot.localScale = Vector3.one * (h.holding ? 0.022f : 0.03f) * Mathf.Max(0.6f, toHead.magnitude / 1.5f);
                }
            }
        }
    }
}
