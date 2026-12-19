using UnityEngine;
#if ZXING_PRESENT
using ZXing;
using ZXing.Common;
using ZXing.QrCode;
#endif

namespace ARFps
{
    /// <summary>QR generate/scan. Needs Assets/Plugins/zxing.unity.dll (CI fetches it and defines ZXING_PRESENT). Room-ID joining always works.</summary>
    public static class QrKit
    {
#if ZXING_PRESENT
        public static bool Available => true;
        public static Texture2D Make(string text, int size = 256)
        {
            var w = new BarcodeWriter { Format = BarcodeFormat.QR_CODE, Options = new QrCodeEncodingOptions { Width = size, Height = size, Margin = 1 } };
            var px = w.Write(text);
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            t.SetPixels32(px); t.Apply(); return t;
        }
        static BarcodeReader reader;
        public static string Decode(Texture2D t)
        {
            if (reader == null) reader = new BarcodeReader { AutoRotate = true, Options = new DecodingOptions { TryHarder = true } };
            var r = reader.Decode(t.GetPixels32(), t.width, t.height);
            return r == null ? null : r.Text;
        }
#else
        public static bool Available => false;
        public static Texture2D Make(string text, int size = 256) => null;
        public static string Decode(Texture2D t) => null;
#endif
    }
}
