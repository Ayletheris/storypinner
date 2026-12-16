using UnityEngine;
using UnityEngine.Networking;

namespace Storypinner
{
    // the small web helpers every panel uses
    public static class Http
    {
        [System.Serializable] class ErrorBody { public string error; }

        // a request with a json body (POST, PUT). use it in a using block and yield return SendWebRequest()
        public static UnityWebRequest Json(string url, string method, string json, int timeout)
        {
            var req = new UnityWebRequest(url, method)
            {
                uploadHandler = new UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes(json)),
                downloadHandler = new DownloadHandlerBuffer(),
                timeout = timeout,
            };
            req.SetRequestHeader("Content-Type", "application/json");
            return req;
        }

        public static UnityWebRequest Post(string url, object body, int timeout) => Json(url, "POST", JsonUtility.ToJson(body), timeout);

        public static bool Ok(UnityWebRequest req) => req.result == UnityWebRequest.Result.Success;

        // the server's own message ({"error": "..."}) when it sent one, else the network error
        public static string ErrorOf(UnityWebRequest req)
        {
            try
            {
                var e = JsonUtility.FromJson<ErrorBody>(req.downloadHandler?.text ?? "");
                if (!string.IsNullOrEmpty(e?.error)) return e.error;
            }
            catch { }
            return req.error;
        }

        // png/jpg bytes to a texture with mipmaps + trilinear + aniso, otherwise a big picture on a small card
        // shimmers and looks grainy on the quest. null if the bytes are not a picture
        public static Texture2D Picture(byte[] bytes)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true);
            if (!tex.LoadImage(bytes)) { Object.Destroy(tex); return null; }
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Trilinear;
            tex.anisoLevel = 8;
            return tex;
        }
    }
}
