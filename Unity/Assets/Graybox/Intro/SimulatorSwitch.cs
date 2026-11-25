using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Management;

namespace Storypinner
{
    // the xr device simulator removes the real headset from input and adds a fake head
    // if there is a real headset (quest over link or a quest build) we turn the simulator off,
    // without one (just the editor) we keep it so you can test with mouse and keyboard
    // the openxr loader only starts when it finds a headset, so thats the earliest sign.
    // the headset display can start after the scene loads, so we also check the first few frames
    [DefaultExecutionOrder(-10000)]
    public class SimulatorSwitch : MonoBehaviour
    {
        readonly List<XRDisplaySubsystem> displays = new List<XRDisplaySubsystem>();
        float until;

        void Awake()
        {
            until = Time.unscaledTime + 5f;
            Check();
        }

        void Update()
        {
            if (Check() || Time.unscaledTime > until)
                enabled = false;
        }

        bool Check()
        {
            if (!HeadsetPresent())
                return false;
#pragma warning disable CS0618 // XRDeviceSimulator is marked obsolete but its the one from the lab
            foreach (var sim in FindObjectsByType<XRDeviceSimulator>(FindObjectsInactive.Include))
                Remove(sim.transform.root.gameObject);
#pragma warning restore CS0618
            foreach (var mgr in FindObjectsByType<SimulatedDeviceLifecycleManager>(FindObjectsInactive.Include))
                Remove(mgr.transform.root.gameObject);
            return true;
        }

        bool HeadsetPresent()
        {
            // a real build (quest apk / pc exe) never wants the simulator. on the quest the openxr
            // loader showed up ~4 s late, by then the simulator had already unhooked the real
            // headset and the camera never moved (stuck on "Nod to load in")
            if (!Application.isEditor)
                return true;
            var manager = XRGeneralSettings.Instance != null ? XRGeneralSettings.Instance.Manager : null;
            if (manager != null && manager.activeLoader != null)
                return true;
            SubsystemManager.GetSubsystems(displays);
            return displays.Exists(d => d.running);
        }

        static void Remove(GameObject go)
        {
            if (go == null || !go.activeSelf)
                return;
            go.SetActive(false);
            Destroy(go);
            Debug.Log($"SimulatorSwitch: real headset found, turned off {go.name}");
        }
    }
}
