using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features.Interactions;
using UnityEngine.XR.OpenXR.Features.MetaQuestSupport;

namespace Storypinner.EditorTools
{
    // quest 2 build (android, openxr), from the command line:
    //   Unity.exe -batchmode -buildTarget Android -projectPath Unity -executeMethod Storypinner.EditorTools.QuestBuild.Build -quit
    // the apk ends up in Unity/Builds/Storypinner.apk, put it on the headset with adb install -r
    public static class QuestBuild
    {
        const string ApkPath = "Builds/Storypinner.apk";
        static readonly string[] Scenes = { "Assets/Scenes/Room.unity" };

        [MenuItem("Storypinner/Build Quest APK")]
        public static void Build()
        {
            SetupAndroid();
            GrayboxSceneBuilder.BuildRoom(); // rebuild the scene from layout.json, with the intro and QuestPerf
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = Scenes,
                locationPathName = ApkPath,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.None,
            });
            Debug.Log($"Quest build: {report.summary.result}, {report.summary.totalSize / (1024 * 1024)} MB, {report.summary.totalErrors} errors");
            if (Application.isBatchMode)
                EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
        }

        // openxr on android with Meta Quest Support and the oculus touch profile (like on pc), ARM64 + IL2CPP + Vulkan
        public static void SetupAndroid()
        {
            var perTarget = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Android);
            if (perTarget == null)
            {
                EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out XRGeneralSettingsPerBuildTarget all);
                perTarget = ScriptableObject.CreateInstance<XRGeneralSettings>();
                var manager = ScriptableObject.CreateInstance<XRManagerSettings>();
                perTarget.Manager = manager;
                perTarget.name = "Android Settings";
                manager.name = "Android Providers";
                AssetDatabase.AddObjectToAsset(perTarget, all);
                AssetDatabase.AddObjectToAsset(manager, all);
                all.SetSettingsForBuildTarget(BuildTargetGroup.Android, perTarget);
                EditorUtility.SetDirty(all);
            }
            perTarget.InitManagerOnStart = true;
            XRPackageMetadataStore.AssignLoader(perTarget.Manager, "UnityEngine.XR.OpenXR.OpenXRLoader", BuildTargetGroup.Android);

            var openxr = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            foreach (var f in openxr.GetFeatures())
            {
                // quest support, controllers, and hand tracking (joints, aim ray, pinch)
                if (f is MetaQuestFeature || f is OculusTouchControllerProfile ||
                    f is UnityEngine.XR.Hands.OpenXR.HandTracking || f is UnityEngine.XR.Hands.OpenXR.MetaHandTrackingAim ||
                    f is HandInteractionProfile)
                    f.enabled = true;
                EditorUtility.SetDirty(f);
            }
            openxr.renderMode = OpenXRSettings.RenderMode.SinglePassInstanced;
            EditorUtility.SetDirty(openxr);

            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.ayletheris.storypinner");
            PlayerSettings.productName = "Storypinner";
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel32;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            // plain http only for 127.0.0.1 over the cable (adb reverse), tailscale is https anyway
            PlayerSettings.insecureHttpOption = InsecureHttpOption.AlwaysAllowed;
            EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
            AssetDatabase.SaveAssets();
            Debug.Log("Quest setup: OpenXR " + string.Join(", ",
                openxr.GetFeatures().Where(f => f.enabled).Select(f => f.GetType().Name)));
        }
    }
}
