using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Hands;

namespace Storypinner
{
    // look at your left wrist and turn its inside towards you (palm up, towards your face): a small round button
    // shows up on the inside of the wrist. tap it with the index finger of the other hand: your files open
    // (drawers, files, recent; tap again: they close). side = Back for the watch way (back of the hand to you)
    [DefaultExecutionOrder(-158)] // after PinchRay, before the explorer
    public class WristMenu : MonoBehaviour
    {
        public enum Side { Inner, Back, Either }

        public FileExplorer explorer;
        public Side side = Side.Inner;      // which side of the wrist has to face you
        public Material material;            // Storypinner/Card
        public bool leftWrist = true;        // watch on the left hand, tap with the right
        public float lookAngle = 30f;        // wrist this close to where you look (degrees)
        public float facing = 0.55f;         // that side of the wrist has to face you this much (0..1)
        public float maxDistance = 0.7f;
        public float showAfter = 0.2f;       // looked this long
        public float tapDistance = 0.025f;

        readonly List<XRHandSubsystem> subsystems = new List<XRHandSubsystem>();
        Transform trackingSpace, button;
        Material mat;
        Camera cam;
        float lookSince = -1f, shown, pressed;
        bool armed = true;

        void Start()
        {
            cam = Camera.main;
            var xr = FindAnyObjectByType<XROrigin>();
            trackingSpace = xr != null && xr.CameraFloorOffsetObject != null ? xr.CameraFloorOffsetObject.transform : null;
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "Wrist Button";
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(transform, false);
            mat = new Material(material) { renderQueue = 3370 };
            mat.SetTexture("_BaseMap", Icon());
            mat.SetColor("_BaseColor", new Color(1f, 1f, 1f, 0f));
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            button = go.transform;
            go.SetActive(false);
        }

        Vector3 World(Vector3 p) => trackingSpace != null ? trackingSpace.TransformPoint(p) : p;
        Quaternion World(Quaternion r) => trackingSpace != null ? trackingSpace.rotation * r : r;

        bool loadedIn; // the "nod to load in" screen is gone (looked up until then, not every frame after)

        void Update()
        {
            if (!loadedIn) loadedIn = FindAnyObjectByType<SpawnIntro>() == null;
            if (cam == null || !loadedIn) { Fade(false); return; }
            SubsystemManager.GetSubsystems(subsystems);
            var hs = subsystems.Find(s => s.running);
            var hand = hs == null ? default : leftWrist ? hs.leftHand : hs.rightHand;
            bool looking = false;
            Vector3 spot = Vector3.zero, back = Vector3.up;
            if (hs != null && hand.isTracked &&
                hand.GetJoint(XRHandJointID.Wrist).TryGetPose(out var wrist) &&
                hand.GetJoint(XRHandJointID.Palm).TryGetPose(out var palm))
            {
                var w = World(wrist.position);
                back = World(palm.rotation) * Vector3.up; // up of the palm joint = out of the back of the hand
                var head = cam.transform.position;
                var toHead = head - w;
                float side0 = Vector3.Dot(back, toHead.normalized);
                // the side that faces you: inside of the wrist = the palm side = minus back
                var face = side == Side.Back || (side == Side.Either && side0 > 0f) ? back : -back;
                looking = toHead.magnitude < maxDistance &&
                          Vector3.Angle(cam.transform.forward, -toHead) < lookAngle &&
                          Vector3.Dot(face, toHead.normalized) > facing;
                spot = w + face * 0.03f;
            }
            if (looking) { if (lookSince < 0f) lookSince = Time.time; }
            else lookSince = -1f;
            bool show = looking && (Time.time - lookSince >= showAfter || shown > 0.5f); // once up, it stays while you look
            Fade(show);
            if (shown <= 0f) return;

            button.position = spot;
            button.rotation = Quaternion.LookRotation(spot - cam.transform.position);
            button.localScale = Vector3.one * 0.032f * (1f - 0.2f * pressed);
            pressed = Mathf.MoveTowards(pressed, 0f, Time.deltaTime * 4f);

            // tap with the other hand's index tip
            PinchRay.Hand other = null;
            foreach (var h in PinchRay.Hands) if (h.left != leftWrist) other = h;
            if (other == null || !other.tracked || !show) return;
            float d = Vector3.Distance(other.tip, button.position);
            if (d < tapDistance && armed)
            {
                armed = false;
                pressed = 1f;
                if (explorer != null) explorer.Toggle();
            }
            else if (d > tapDistance * 2.5f) armed = true;
        }

        void Fade(bool on)
        {
            if (button == null) return;
            shown = Mathf.MoveTowards(shown, on ? 1f : 0f, Time.deltaTime * 6f);
            button.gameObject.SetActive(shown > 0f);
            mat.SetColor("_BaseColor", new Color(1f, 1f, 1f, shown * (explorer != null && explorer.Open ? 0.7f : 1f)));
        }

        // teal circle with a white folder
        static Texture2D Icon()
        {
            const int n = 128;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n, v = (y + 0.5f) / n;
                    float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) * n;
                    float a = Mathf.Clamp01((n * 0.5f - 1f - d) / 1.5f);
                    bool folder = (u > 0.27f && u < 0.73f && v > 0.3f && v < 0.62f) || (u > 0.27f && u < 0.47f && v >= 0.62f && v < 0.69f);
                    bool rim = d > n * 0.5f - 7f;
                    var c = folder ? Color.white : rim ? new Color(0.6f, 0.95f, 1f) : new Color(0.05f, 0.5f, 0.55f);
                    t.SetPixel(x, y, new Color(c.r, c.g, c.b, a));
                }
            t.Apply();
            return t;
        }
    }
}
