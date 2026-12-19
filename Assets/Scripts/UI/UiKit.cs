using System;
using UnityEngine;
using UnityEngine.UI;

namespace ARFps
{
    /// <summary>Tiny uGUI builder. Everything in the game UI is created from code, so no scene/prefab files are needed.</summary>
    public static class UiKit
    {
        public static readonly Color Neon = new Color(0.1f, 1f, 0.45f, 1f);
        public static readonly Color Red = new Color(1f, 0.15f, 0.2f, 1f);
        public static readonly Color Amber = new Color(1f, 0.7f, 0.1f, 1f);
        public static readonly Color Dim = new Color(1, 1, 1, 0.65f);
        public static readonly Color Panel = new Color(0.03f, 0.05f, 0.07f, 0.82f);
        public static readonly Color BtnBg = new Color(0.04f, 0.2f, 0.12f, 0.92f);

        static Font font;
        public static Font Font { get { if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); return font; } }

        public static RectTransform At(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false); rt.anchorMin = rt.anchorMax = anchor; rt.pivot = anchor; rt.anchoredPosition = pos; rt.sizeDelta = size; return rt;
        }
        public static RectTransform Fill(string name, Transform parent)
        {
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false); rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero; return rt;
        }
        public static Image Img(RectTransform rt, Color c, Sprite s = null) { var i = rt.gameObject.AddComponent<Image>(); i.color = c; i.sprite = s; i.raycastTarget = false; return i; }
        public static Text Txt(RectTransform rt, string s, int size, Color c, TextAnchor a = TextAnchor.MiddleCenter, FontStyle st = FontStyle.Bold)
        {
            var t = rt.gameObject.AddComponent<Text>(); t.font = Font; t.text = s; t.fontSize = size; t.color = c; t.alignment = a; t.fontStyle = st;
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow; t.raycastTarget = false; return t;
        }
        public static void Glow(GameObject go, Color c, float d = 2f) { var o = go.AddComponent<Outline>(); o.effectColor = c; o.effectDistance = new Vector2(d, -d); }

        public static Button Btn(Transform parent, string label, Vector2 anchor, Vector2 pos, Vector2 size, Action cb, int fs = 36, Color? bg = null, Sprite sprite = null)
        {
            var rt = At(label, parent, anchor, pos, size);
            var img = Img(rt, bg ?? BtnBg, sprite); img.raycastTarget = true;
            var b = rt.gameObject.AddComponent<Button>(); b.targetGraphic = img;
            var cs = b.colors; cs.pressedColor = new Color(0.6f, 0.6f, 0.6f, 1); cs.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.5f); b.colors = cs;
            b.onClick.AddListener(() => cb?.Invoke());
            if (sprite == null) Glow(rt.gameObject, new Color(0.1f, 1f, 0.45f, 0.55f));
            Txt(Fill("t", rt), label, fs, Neon);
            return b;
        }
        public static void SetLabel(Button b, string s) { var t = b.GetComponentInChildren<Text>(); if (t != null) t.text = s; }

        public static InputField Input(Transform parent, string placeholder, Vector2 anchor, Vector2 pos, Vector2 size, string initial = "", int fs = 32)
        {
            var rt = At("input", parent, anchor, pos, size);
            var bg = Img(rt, new Color(0, 0, 0, 0.6f)); bg.raycastTarget = true; Glow(rt.gameObject, new Color(0.1f, 1f, 0.45f, 0.5f));
            var f = rt.gameObject.AddComponent<InputField>();
            var tr = Fill("text", rt); tr.offsetMin = new Vector2(16, 4); tr.offsetMax = new Vector2(-16, -4);
            var t = Txt(tr, "", fs, Color.white, TextAnchor.MiddleLeft, FontStyle.Normal); t.supportRichText = false;
            var pr = Fill("ph", rt); pr.offsetMin = new Vector2(16, 4); pr.offsetMax = new Vector2(-16, -4);
            var pt = Txt(pr, placeholder, fs, Dim, TextAnchor.MiddleLeft, FontStyle.Italic);
            f.targetGraphic = bg; f.textComponent = t; f.placeholder = pt; f.text = initial; return f;
        }

        public static Slider Slide(Transform parent, Vector2 anchor, Vector2 pos, Vector2 size, float value, Action<float> onChange)
        {
            var rt = At("slider", parent, anchor, pos, size);
            var s = rt.gameObject.AddComponent<Slider>();
            var bg = Fill("bg", rt); bg.anchorMin = new Vector2(0, 0.4f); bg.anchorMax = new Vector2(1, 0.6f); Img(bg, new Color(1, 1, 1, 0.18f));
            var fa = Fill("fa", rt); fa.anchorMin = new Vector2(0, 0.4f); fa.anchorMax = new Vector2(1, 0.6f);
            var fill = Fill("fill", fa); Img(fill, Neon); s.fillRect = fill;
            var ha = Fill("ha", rt); ha.offsetMin = new Vector2(18, 0); ha.offsetMax = new Vector2(-18, 0);
            var h = At("h", ha, new Vector2(0, 0.5f), Vector2.zero, new Vector2(40, 40)); var hi = Img(h, Color.white); hi.raycastTarget = true; Glow(h.gameObject, Neon);
            s.handleRect = h; s.targetGraphic = hi; s.minValue = 0; s.maxValue = 1; s.value = value;
            s.onValueChanged.AddListener(v => onChange?.Invoke(v)); return s;
        }

        static Sprite circle, vignette;
        public static Sprite Circle
        {
            get
            {
                if (circle != null) return circle;
                int n = 128; var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear }; var px = new Color32[n * n];
                for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
                { float d = Vector2.Distance(new Vector2(x + .5f, y + .5f), new Vector2(n / 2f, n / 2f)) / (n / 2f); px[y * n + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01((1f - d) * n / 2f))); }
                t.SetPixels32(px); t.Apply(); circle = Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(.5f, .5f)); return circle;
            }
        }
        public static Sprite Vignette
        {
            get
            {
                if (vignette != null) return vignette;
                int n = 256; var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear }; var px = new Color32[n * n];
                for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
                { float d = Vector2.Distance(new Vector2(x, y), new Vector2(n / 2f, n / 2f)) / (n * 0.5f); float a = Mathf.SmoothStep(0.45f, 1.1f, d); px[y * n + x] = new Color32(255, 20, 30, (byte)(255 * Mathf.Clamp01(a))); }
                t.SetPixels32(px); t.Apply(); vignette = Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(.5f, .5f)); return vignette;
            }
        }
    }
}
