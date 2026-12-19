using UnityEngine;

namespace ARFps
{
    [System.Serializable] class BackendCfg { public string url; public string anonKey; }

    /// <summary>Persistent user settings + backend credentials (PlayerPrefs override > Resources/BackendConfig.json).</summary>
    public static class Settings
    {
        public static float Volume { get => PlayerPrefs.GetFloat("vol", 0.8f); set { PlayerPrefs.SetFloat("vol", value); AudioListener.volume = value; } }
        public static float Sway { get => PlayerPrefs.GetFloat("sway", 0.5f); set => PlayerPrefs.SetFloat("sway", value); }
        public static float Recoil { get => PlayerPrefs.GetFloat("recoil", 0.6f); set => PlayerPrefs.SetFloat("recoil", value); }
        public static int TargetFps { get => PlayerPrefs.GetInt("fps", 60); set { PlayerPrefs.SetInt("fps", value); Application.targetFrameRate = value; } }
        public static int DetectHz { get => PlayerPrefs.GetInt("dhz", 10); set => PlayerPrefs.SetInt("dhz", value); }
        public static string PlayerName { get => PlayerPrefs.GetString("pname", "Player"); set => PlayerPrefs.SetString("pname", (value ?? "").Trim()); }

        static BackendCfg file;
        static BackendCfg File()
        {
            if (file == null)
            {
                var ta = Resources.Load<TextAsset>("BackendConfig");
                try { file = ta != null ? JsonUtility.FromJson<BackendCfg>(ta.text) : null; } catch { file = null; }
                if (file == null) file = new BackendCfg();
            }
            return file;
        }
        public static string BackendUrl
        {
            get { var s = PlayerPrefs.GetString("burl", ""); return (s.Length > 0 ? s : (File().url ?? "")).Trim().TrimEnd('/'); }
            set => PlayerPrefs.SetString("burl", (value ?? "").Trim());
        }
        public static string BackendKey
        {
            get { var s = PlayerPrefs.GetString("bkey", ""); return (s.Length > 0 ? s : (File().anonKey ?? "")).Trim(); }
            set => PlayerPrefs.SetString("bkey", (value ?? "").Trim());
        }
        public static bool BackendConfigured => BackendUrl.StartsWith("http") && BackendKey.Length > 20;

        public static void Apply() { AudioListener.volume = Volume; Application.targetFrameRate = TargetFps; }
    }
}
