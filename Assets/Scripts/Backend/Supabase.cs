using System;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace ARFps
{
    public class BackendException : Exception
    {
        public readonly string Code; public readonly bool Network;
        public BackendException(string code, bool network) : base(code) { Code = code; Network = network; }
    }

    [Serializable] class ErrBody { public string message; }

    /// <summary>Minimal Supabase PostgREST RPC client (no third-party dependencies).</summary>
    public static class Supabase
    {
        public static async Task<string> Rpc(string fn, object args, int timeoutSec = 6)
        {
            if (!Settings.BackendConfigured) throw new BackendException("backend_not_configured", false);
            string json = args == null ? "{}" : JsonUtility.ToJson(args);
            using (var req = new UnityWebRequest(Settings.BackendUrl + "/rest/v1/rpc/" + fn, "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                req.SetRequestHeader("apikey", Settings.BackendKey);
                req.SetRequestHeader("Authorization", "Bearer " + Settings.BackendKey);
                req.timeout = timeoutSec;
                var tcs = new TaskCompletionSource<bool>();
                req.SendWebRequest().completed += _ => tcs.TrySetResult(true);
                await tcs.Task;

                if (req.result == UnityWebRequest.Result.ConnectionError || req.result == UnityWebRequest.Result.DataProcessingError)
                    throw new BackendException("network", true);
                if (req.result == UnityWebRequest.Result.ProtocolError)
                {
                    string code = "http_" + req.responseCode;
                    try { var e = JsonUtility.FromJson<ErrBody>(req.downloadHandler.text); if (e != null && !string.IsNullOrEmpty(e.message)) code = e.message; } catch { }
                    throw new BackendException(code, req.responseCode >= 500);
                }
                return req.downloadHandler.text;
            }
        }
    }
}
