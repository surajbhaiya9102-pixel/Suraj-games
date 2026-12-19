using System.Collections;
using Unity.Collections;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
#if UNITY_ANDROID
using UnityEngine.Android;
#endif

namespace ARFps
{
    /// <summary>Owns the ARCore camera: permission, availability, lifecycle, CPU frame capture, image<->screen mapping.</summary>
    public class CameraFeed : MonoBehaviour
    {
        public enum Status { Starting, NeedsPermission, Unsupported, Running, Error }
        public Status State = Status.Starting; public string Message = "Starting camera...";
        public Camera Cam { get; private set; }

        ARSession session; ARCameraManager camMgr; float aspect = 4f / 3f; bool booting;

        public IEnumerator Boot()
        {
            if (booting) yield break;
            booting = true; State = Status.Starting; Message = "Starting camera...";
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!Permission.HasUserAuthorizedPermission(Permission.Camera))
            {
                bool done = false; var cb = new PermissionCallbacks();
                cb.PermissionGranted += _ => done = true;
                cb.PermissionDenied += _ => done = true;
                cb.PermissionDeniedAndDontAskAgain += _ => done = true;
                Permission.RequestUserPermission(Permission.Camera, cb);
                while (!done) yield return null;
                yield return null;
            }
            if (!Permission.HasUserAuthorizedPermission(Permission.Camera))
            {
                State = Status.NeedsPermission; Message = "Camera permission is required. The camera is the game world."; booting = false; yield break;
            }
#endif
            if (Cam == null)
            {
                var cg = new GameObject("AR Camera") { tag = "MainCamera" };
                DontDestroyOnLoad(cg);
                Cam = cg.AddComponent<Camera>();
                Cam.clearFlags = CameraClearFlags.SolidColor; Cam.backgroundColor = Color.black;
                Cam.nearClipPlane = 0.05f; Cam.farClipPlane = 20f; Cam.depth = -1;
                cg.AddComponent<AudioListener>();
                camMgr = cg.AddComponent<ARCameraManager>();
                camMgr.requestedFacingDirection = CameraFacingDirection.World;
                cg.AddComponent<ARCameraBackground>();
            }
            if (session == null)
            {
                var sg = new GameObject("AR Session"); sg.SetActive(false); DontDestroyOnLoad(sg);
                session = sg.AddComponent<ARSession>();
            }
            yield return ARSession.CheckAvailability();
            if (ARSession.state == ARSessionState.NeedsInstall) yield return ARSession.Install();
            if (ARSession.state == ARSessionState.Unsupported || ARSession.state == ARSessionState.NeedsInstall || ARSession.state == ARSessionState.None)
            {
                State = Status.Unsupported;
                Message = ARSession.state == ARSessionState.NeedsInstall ? "Google Play Services for AR (ARCore) must be installed." : "AR camera is not available on this device (ARCore required).";
                booting = false; yield break;
            }
            session.gameObject.SetActive(true); session.enabled = true;
            State = Status.Running; Message = ""; booting = false;
        }

        public void Retry() { if (!booting) StartCoroutine(Boot()); }

        public void OpenAppSettings()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var up = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var act = up.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var uriCls = new AndroidJavaClass("android.net.Uri"))
                using (var uri = uriCls.CallStatic<AndroidJavaObject>("fromParts", "package", act.Call<string>("getPackageName"), null))
                using (var intent = new AndroidJavaObject("android.content.Intent", "android.settings.APPLICATION_DETAILS_SETTINGS", uri))
                { intent.Call<AndroidJavaObject>("addFlags", 0x10000000); act.Call("startActivity", intent); }
            }
            catch (System.Exception e) { Debug.LogWarning(e); }
#endif
        }

        void OnApplicationPause(bool paused) { if (session != null && State == Status.Running) session.enabled = !paused; }

        void OnApplicationFocus(bool focus)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (focus && State == Status.Running && !Permission.HasUserAuthorizedPermission(Permission.Camera))
            { State = Status.NeedsPermission; Message = "Camera permission was revoked."; }
            else if (focus && State == Status.NeedsPermission && Permission.HasUserAuthorizedPermission(Permission.Camera)) Retry();
#endif
        }

        /// <summary>Copies the newest camera frame into 'tex' (RGBA32, upright, bottom-left origin) downscaled to w x h.</summary>
        public bool TryCapture(int w, int h, ref Texture2D tex)
        {
            if (State != Status.Running || camMgr == null) return false;
            if (!camMgr.TryAcquireLatestCpuImage(out XRCpuImage img)) return false;
            try
            {
                aspect = (float)img.width / img.height;
                var cp = new XRCpuImage.ConversionParams
                {
                    inputRect = new RectInt(0, 0, img.width, img.height),
                    outputDimensions = new Vector2Int(w, h),
                    outputFormat = TextureFormat.RGBA32,
                    transformation = XRCpuImage.Transformation.MirrorY
                };
                if (tex == null || tex.width != w || tex.height != h) tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                var buf = new NativeArray<byte>(img.GetConvertedDataSize(cp), Allocator.Temp);
                img.Convert(cp, buf);
                tex.LoadRawTextureData(buf); tex.Apply(false);
                buf.Dispose();
                return true;
            }
            finally { img.Dispose(); }
        }

        // The background is drawn aspect-fill (cropped). These map normalized image coords (origin top-left) <-> screen pixels (origin bottom-left).
        void Layout(out float ox, out float oy, out float dw, out float dh)
        {
            float sw = Screen.width, sh = Screen.height;
            float s = Mathf.Max(sw / aspect, sh / 1f);
            dw = aspect * s; dh = s; ox = (sw - dw) * 0.5f; oy = (sh - dh) * 0.5f;
        }
        public Vector2 ImageToScreen(Vector2 n) { Layout(out var ox, out var oy, out var dw, out var dh); return new Vector2(ox + n.x * dw, Screen.height - (oy + n.y * dh)); }
        public Vector2 ScreenToImage(Vector2 p) { Layout(out var ox, out var oy, out var dw, out var dh); return new Vector2((p.x - ox) / dw, ((Screen.height - p.y) - oy) / dh); }
    }
}
