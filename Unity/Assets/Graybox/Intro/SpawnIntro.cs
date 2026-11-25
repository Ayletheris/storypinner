using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Storypinner
{
    // start screen: black with "Nod to load in". nod (head down and back up) and the screen
    // fades out, and you end up in front of the window facing it, wherever you stand in your real room
    // a pinch with either hand also loads in. in the editor space / enter works too
    public class SpawnIntro : MonoBehaviour
    {
        public Material overlay;            // Storypinner/Overlay
        public Vector3 spawnPoint;          // where the player appears (on the floor)
        public Vector3 lookPoint;           // what they look at (the window)
        public string message = "Nod to load in";
        public float nodAngle = 10f;        // how far down you have to nod (degrees)
        public float nodWindow = 1.5f;      // how fast: down and back up (seconds)
        public float fadeTime = 2.5f;

        static readonly int FogHide = Shader.PropertyToID("_FogHide");

        Camera cam;
        Material blackMat, textMat;
        GameObject black, label;
        Font font;
        readonly System.Collections.Generic.List<float> times = new System.Collections.Generic.List<float>();
        readonly System.Collections.Generic.List<float> pitches = new System.Collections.Generic.List<float>();
        float startTime, fade = 1f;
        bool loading;
        float nextLog;

        void Start()
        {
            cam = Camera.main != null ? Camera.main : FindAnyObjectByType<Camera>();
            if (cam == null || overlay == null)
            {
                Debug.LogWarning("SpawnIntro: lipseste camera sau materialul overlay");
                enabled = false;
                return;
            }
            startTime = Time.time;
            Shader.SetGlobalFloat(FogHide, 1f);

            // the black screen: a big quad stuck to the head, drawn over everything (ZTest Always)
            black = GameObject.CreatePrimitive(PrimitiveType.Quad);
            black.name = "Intro Black";
            Destroy(black.GetComponent<Collider>());
            black.transform.SetParent(cam.transform, false);
            black.transform.localPosition = new Vector3(0f, 0f, 2.2f);
            black.transform.localScale = new Vector3(20f, 20f, 1f);
            blackMat = new Material(overlay) { renderQueue = 4000 };
            blackMat.color = Color.black;
            black.GetComponent<MeshRenderer>().sharedMaterial = blackMat;

            // the text, a bit in front of the black screen
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label = new GameObject("Intro Text");
            label.transform.SetParent(cam.transform, false);
            label.transform.localPosition = new Vector3(0f, 0f, 2f);
            var tm = label.AddComponent<TextMesh>();
            tm.font = font;
            tm.text = message;
            tm.fontSize = 96;
            tm.characterSize = 0.012f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            textMat = new Material(overlay) { renderQueue = 4001 };
            textMat.mainTexture = font.material.mainTexture;
            label.GetComponent<MeshRenderer>().sharedMaterial = textMat;
            Font.textureRebuilt += OnFontRebuilt;
            SetAlpha(1f, 1f);
        }

        void OnDestroy()
        {
            Font.textureRebuilt -= OnFontRebuilt;
            Shader.SetGlobalFloat(FogHide, 0f);
        }

        void OnFontRebuilt(Font f)
        {
            if (f == font && textMat != null)
                textMat.mainTexture = f.material.mainTexture;
        }

        void Update()
        {
            if (!loading)
            {
                // text slowly pulses while it waits
                float pulse = 0.65f + 0.35f * Mathf.Sin((Time.time - startTime) * 2f);
                SetAlpha(1f, pulse);
                var kb = Keyboard.current;
                // a pinch with either hand also works, in case the nod isnt picked up
                bool pinch = PinchRay.Hands.Exists(h => h.pinchDown);
                if (DetectNod() || pinch || (kb != null && (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame)))
                    Load();
                // every 2 s: where the head points, so the quest log shows if tracking moves at all
                if (Time.time >= nextLog)
                {
                    nextLog = Time.time + 2f;
                    Debug.Log($"SpawnIntro: waiting, head pos {cam.transform.position} pitch {-Mathf.Asin(Mathf.Clamp(cam.transform.forward.y, -1f, 1f)) * Mathf.Rad2Deg:F1}");
                }
                return;
            }

            fade -= Time.deltaTime / fadeTime;
            float a = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(fade));
            SetAlpha(a, Mathf.Clamp01(fade * 2f - 1f)); // text fades first
            Shader.SetGlobalFloat(FogHide, a);
            if (fade <= 0f)
            {
                Destroy(black);
                Destroy(label);
                Destroy(gameObject);
            }
        }

        // a nod, from the head pitch of the last nodWindow seconds (doesnt depend on fps):
        // the head went down at least nodAngle from an earlier point and now came back up
        // at least half of the way
        bool DetectNod()
        {
            if (Time.time - startTime < 0.5f) // first frames: tracking is still settling
                return false;
            var f = cam.transform.forward;
            float pitch = -Mathf.Asin(Mathf.Clamp(f.y, -1f, 1f)) * Mathf.Rad2Deg; // positive = looking down
            float now = Time.unscaledTime;
            times.Add(now);
            pitches.Add(pitch);
            while (times.Count > 0 && now - times[0] > nodWindow)
            {
                times.RemoveAt(0);
                pitches.RemoveAt(0);
            }
            // highest point before the lowest one, and the lowest point
            float top = float.MaxValue, lowest = float.MinValue;
            for (int i = 0; i < pitches.Count; i++)
            {
                if (pitches[i] > lowest)
                    lowest = pitches[i];
                if (lowest - top >= nodAngle && lowest - pitch >= nodAngle * 0.5f)
                {
                    times.Clear();
                    pitches.Clear();
                    return true;
                }
                if (pitches[i] < top && pitches[i] <= lowest)
                {
                    top = pitches[i];
                    lowest = pitches[i]; // new starting point: look for the drop after it
                }
            }
            return false;
        }

        void Load()
        {
            loading = true;
            var forward = lookPoint - spawnPoint;
            forward.y = 0f;
            if (forward.sqrMagnitude < 1e-4f)
                forward = Vector3.forward;
            var origin = FindAnyObjectByType<XROrigin>();
            if (origin != null)
            {
                // turn and move the rig so you look at the window right now, standing over the spawn point
                origin.MatchOriginUpCameraForward(Vector3.up, forward.normalized);
                var eye = cam.transform.position;
                origin.MoveCameraToWorldLocation(new Vector3(spawnPoint.x, eye.y, spawnPoint.z));
            }
            else
            {
                cam.transform.SetPositionAndRotation(new Vector3(spawnPoint.x, cam.transform.position.y, spawnPoint.z),
                    Quaternion.LookRotation(forward.normalized));
            }
        }

        void SetAlpha(float blackAlpha, float textAlpha)
        {
            if (blackMat != null)
                blackMat.color = new Color(0f, 0f, 0f, blackAlpha);
            if (textMat != null)
                textMat.color = new Color(0.82f, 0.88f, 1f, textAlpha * blackAlpha);
        }
    }
}
