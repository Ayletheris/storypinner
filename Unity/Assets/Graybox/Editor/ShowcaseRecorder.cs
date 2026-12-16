using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Storypinner.EditorTools
{
    // records the showcase video frames: set STORYPINNER_SHOWCASE to an empty folder, then
    // Unity.exe -batchmode -projectPath Unity -executeMethod Storypinner.EditorTools.ShowcaseRecorder.Record
    // (no -quit). it opens Room.unity, enters play mode, and ShowcaseDirector does the rest; the editor quits
    // when the director writes done.txt (or after 8 minutes). frames -> video with any encoder
    [InitializeOnLoad]
    public static class ShowcaseRecorder
    {
        const string Started = "StorypinnerShowcaseStarted";

        static ShowcaseRecorder()
        {
            if (string.IsNullOrEmpty(Dir)) return;
            EditorApplication.update += Watch;
        }

        static string Floating => System.IO.Path.Combine(Application.persistentDataPath, "floating_cards.json");

        static string Dir => System.Environment.GetEnvironmentVariable("STORYPINNER_SHOWCASE");

        public static void Record()
        {
            if (string.IsNullOrEmpty(Dir)) { Debug.LogError("Set STORYPINNER_SHOWCASE first"); EditorApplication.Exit(1); return; }
            SessionState.SetFloat(Started, (float)EditorApplication.timeSinceStartup);
            SessionState.SetBool("StorypinnerShowcaseAsync", EditorSettings.asyncShaderCompilation);
            EditorSettings.asyncShaderCompilation = false; // or the first frames show cyan placeholder shaders
            // the floating pictures you keep in the editor: saved aside, put back when the recording ends
            if (System.IO.File.Exists(Floating)) System.IO.File.Copy(Floating, Floating + ".showcase", true);
            EditorSceneManager.OpenScene("Assets/Scenes/Room.unity");
            EditorApplication.EnterPlaymode();
        }

        static void Watch()
        {
            float started = SessionState.GetFloat(Started, -1f);
            if (started < 0f) return;
            bool done = System.IO.File.Exists(System.IO.Path.Combine(Dir, "done.txt"));
            if (!done && EditorApplication.timeSinceStartup - started < 480f) return;
            SessionState.EraseFloat(Started);
            if (System.IO.File.Exists(Floating + ".showcase")) { System.IO.File.Copy(Floating + ".showcase", Floating, true); System.IO.File.Delete(Floating + ".showcase"); }
            EditorSettings.asyncShaderCompilation = SessionState.GetBool("StorypinnerShowcaseAsync", true);
            Debug.Log("Showcase: " + (done ? "done" : "timed out"));
            EditorApplication.Exit(done ? 0 : 2);
        }
    }
}
