using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

namespace Storypinner.EditorTools
{
    // takes the xr device simulator out of the scene when building the apk / exe.
    // on the quest it woke up before we could turn it off and removed the real hand device
    // from the input system, so the hand subsystem threw every frame and the hand meshes never drew.
    // in the editor (play mode) nothing changes, the simulator is still there for mouse testing
    class StripSimulator : IProcessSceneWithReport
    {
        public int callbackOrder => 0;

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (report == null) return; // null = entering play mode, keep the simulator
            foreach (var root in scene.GetRootGameObjects())
            {
#pragma warning disable CS0618 // XRDeviceSimulator is obsolete but its the lab one
                bool sim = root.GetComponentInChildren<XRDeviceSimulator>(true) != null ||
                           root.GetComponentInChildren<SimulatedDeviceLifecycleManager>(true) != null;
#pragma warning restore CS0618
                if (!sim) continue;
                Debug.Log("StripSimulator: removed " + root.name + " from " + scene.name);
                Object.DestroyImmediate(root);
            }
        }
    }
}
