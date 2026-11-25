using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR;

namespace Storypinner
{
    // quest performance: foveated rendering (edges of the image at lower resolution,
    // the lenses blur them anyway), and no post processing on the quest (bloom needs extra
    // full screen copies, the headset gpu doesnt like that)
    public class QuestPerf : MonoBehaviour
    {
        [Range(0f, 1f)] public float foveation = 1f;

        readonly List<XRDisplaySubsystem> displays = new List<XRDisplaySubsystem>();
        int tries;

        void Start()
        {
            if (Application.isMobilePlatform && Camera.main != null)
                Camera.main.GetUniversalAdditionalCameraData().renderPostProcessing = false;
        }

        void Update()
        {
            // the xr subsystem starts a few frames late, so keep trying until we find it
            SubsystemManager.GetSubsystems(displays);
            foreach (var d in displays)
            {
                if (!d.running)
                    continue;
                d.foveatedRenderingLevel = foveation;
                d.foveatedRenderingFlags = XRDisplaySubsystem.FoveatedRenderingFlags.GazeAllowed;
                Debug.Log($"QuestPerf: foveation {foveation}");
                enabled = false;
                return;
            }
            if (++tries > 600)
                enabled = false;
        }
    }
}
