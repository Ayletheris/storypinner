using UnityEditor;
using UnityEditor.Media;
using UnityEngine;

namespace Storypinner.EditorTools
{
    // the recorded showcase frames (STORYPINNER_SHOWCASE folder, f00000.jpg ...) -> an H.264 mp4 at 30 fps
    // Unity.exe -batchmode -quit -projectPath Unity -executeMethod Storypinner.EditorTools.ShowcaseEncoder.Encode
    // with STORYPINNER_SHOWCASE_OUT = the mp4 to write
    public static class ShowcaseEncoder
    {
        public static void Encode()
        {
            var dir = System.Environment.GetEnvironmentVariable("STORYPINNER_SHOWCASE");
            var output = System.Environment.GetEnvironmentVariable("STORYPINNER_SHOWCASE_OUT");
            var files = System.IO.Directory.GetFiles(dir, "f*.jpg");
            System.Array.Sort(files, System.StringComparer.Ordinal);
            if (files.Length == 0) { Debug.LogError("Showcase: no frames"); EditorApplication.Exit(1); return; }
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.LoadImage(System.IO.File.ReadAllBytes(files[0]));
            var h264 = new H264EncoderAttributes { gopSize = 30, numConsecutiveBFrames = 2, profile = VideoEncodingProfile.H264High };
            var video = new VideoTrackEncoderAttributes(h264)
            {
                frameRate = new MediaRational(30), width = (uint)tex.width, height = (uint)tex.height, targetBitRate = 6_000_000,
            };
            // a jpg loads as RGB24, the encoder wants RGBA32
            var frame = new Texture2D(tex.width, tex.height, TextureFormat.RGBA32, false);
            using (var enc = new MediaEncoder(output, video))
                foreach (var f in files)
                {
                    tex.LoadImage(System.IO.File.ReadAllBytes(f));
                    frame.SetPixels32(tex.GetPixels32());
                    frame.Apply(false);
                    enc.AddFrame(frame);
                }
            Debug.Log("Showcase: wrote " + output + " (" + files.Length + " frames)");
        }
    }
}
