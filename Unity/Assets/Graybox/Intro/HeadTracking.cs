using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Hands;

namespace Storypinner
{
    // backup head tracking: on the quest apk the camera never moved (the rig's input actions gave
    // nothing), so we read the head pose straight from the xr node and put it on the camera ourselves.
    // over link the rig already does the same thing, writing the same pose twice doesnt hurt.
    // also logs every 5 s what xr devices and hands exist, and the fps
    public class HeadTracking : MonoBehaviour
    {
        readonly List<InputDevice> devices = new List<InputDevice>();
        readonly List<XRHandSubsystem> hands = new List<XRHandSubsystem>();
        float logAt;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (Application.isEditor) return; // the editor has the simulator and link, no need
            var go = new GameObject("Head Tracking");
            DontDestroyOnLoad(go);
            go.AddComponent<HeadTracking>();
        }

        void OnEnable()
        {
            Application.onBeforeRender += Apply;
            logAt = Time.time + 3f; // then every 5 s
        }

        void OnDisable() => Application.onBeforeRender -= Apply;

        void Update()
        {
            Apply();
            if (Time.time >= logAt)
            {
                logAt = Time.time + 5f;
                // a hand subsystem that exists but isnt running: start it (the quest one didnt run)
                SubsystemManager.GetSubsystems(hands);
                foreach (var h in hands)
                    if (!h.running)
                    {
                        Debug.Log("HeadTracking: starting hand subsystem " + h.subsystemDescriptor?.id);
                        h.Start();
                    }
                InputDevices.GetDevices(devices);
                var names = new List<string>();
                foreach (var d in devices) names.Add($"{d.name} ({d.characteristics})");
                var isDevices = new List<string>();
                foreach (var d in UnityEngine.InputSystem.InputSystem.devices) isDevices.Add(d.layout);
                var hs = new List<string>();
                foreach (var h in hands)
                    hs.Add($"{h.subsystemDescriptor?.id} running={h.running} left={h.leftHand.isTracked} right={h.rightHand.isTracked}");
                var cam = Camera.main;
                Debug.Log("HeadTracking: xr devices: " + string.Join(", ", names) +
                          " | input system: " + string.Join(", ", isDevices) +
                          " | hands: " + (hs.Count == 0 ? "no hand subsystem" : string.Join("; ", hs)) +
                          " | head " + (cam != null ? cam.transform.localPosition.ToString() : "-") +
                          " | fps " + (1f / Mathf.Max(0.001f, Time.smoothDeltaTime)).ToString("F0"));
            }
        }

        [BeforeRenderOrder(100)] // before PinchRay (200) so the hand ray uses the new head
        void Apply()
        {
            var cam = Camera.main;
            if (cam == null) return;
            var head = InputDevices.GetDeviceAtXRNode(XRNode.CenterEye);
            if (!head.isValid) head = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            if (!head.isValid) return;
            if (head.TryGetFeatureValue(CommonUsages.centerEyePosition, out var pos) ||
                head.TryGetFeatureValue(CommonUsages.devicePosition, out pos))
                cam.transform.localPosition = pos;
            if (head.TryGetFeatureValue(CommonUsages.centerEyeRotation, out var rot) ||
                head.TryGetFeatureValue(CommonUsages.deviceRotation, out rot))
                cam.transform.localRotation = rot;
        }
    }
}
