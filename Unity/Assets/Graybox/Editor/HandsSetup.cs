using System.Linq;
using UnityEditor;
using UnityEditor.PackageManager.UI;
using UnityEngine;
using UnityEngine.XR.Hands.OpenXR;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features.Interactions;

namespace Storypinner.EditorTools
{
    // hand tracking with xr hands (no controllers):
    //  - imports the HandVisualizer (xr hands) and Hands Interaction Demo (xri) samples, plus TMP essentials
    //  - turns on in openxr, for pc and quest: Hand Tracking Subsystem, Meta Hand Tracking Aim, Hand Interaction Profile
    // after that, Build Room Scene puts the "XR Origin Hands" rig in the scene
    //   Unity.exe -batchmode -projectPath Unity -executeMethod Storypinner.EditorTools.HandsSetup.Run -quit
    public static class HandsSetup
    {
        [MenuItem("Storypinner/Setup Hand Tracking")]
        public static void Run()
        {
            ImportSample("com.unity.xr.hands", "HandVisualizer");
            ImportSample("com.unity.xr.interaction.toolkit", "Hands Interaction Demo");
            // TMP essential resources (the Hands Interaction Demo needs them), from the ugui package
            const string tmp = "Packages/com.unity.ugui/Package Resources/TMP Essential Resources.unitypackage";
            if (!AssetDatabase.IsValidFolder("Assets/TextMesh Pro"))
                AssetDatabase.ImportPackage(System.IO.Path.GetFullPath(tmp), false);

            foreach (var group in new[] { BuildTargetGroup.Standalone, BuildTargetGroup.Android })
            {
                var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(group);
                if (settings == null)
                    continue;
                foreach (var f in settings.GetFeatures())
                {
                    if (f is HandTracking || f is MetaHandTrackingAim || f is HandInteractionProfile)
                    {
                        f.enabled = true;
                        EditorUtility.SetDirty(f);
                    }
                }
                EditorUtility.SetDirty(settings);
                Debug.Log($"HandsSetup {group}: " + string.Join(", ",
                    settings.GetFeatures().Where(f => f.enabled).Select(f => f.GetType().Name)));
            }
            AssetDatabase.SaveAssets();
        }

        static void ImportSample(string package, string name)
        {
            var sample = Sample.FindByPackage(package, null).FirstOrDefault(s => s.displayName == name);
            if (string.IsNullOrEmpty(sample.displayName))
            {
                Debug.LogWarning($"HandsSetup: nu gasesc sample-ul {name} din {package}");
                return;
            }
            if (!sample.isImported)
                sample.Import(Sample.ImportOptions.HideImportWindow);
            Debug.Log($"HandsSetup: {name} -> {sample.importPath}");
        }
    }
}
