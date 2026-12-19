using System;
using UnityEngine;

namespace ARFps
{
    /// <summary>All sounds are synthesized at startup (no audio assets required).</summary>
    public static class Sfx
    {
        public static AudioClip Shot, Reload, Hit, Kill, Hurt, Eliminated, Click;
        static bool built;
        const int Rate = 44100;

        public static void Build()
        {
            if (built) return; built = true;
            var rng = new System.Random(7);
            float Noise() => (float)(rng.NextDouble() * 2 - 1);
            Shot = Make("shot", 0.45f, (t) =>
                Noise() * Mathf.Exp(-t * 38f) * 0.9f + Mathf.Sin(2 * Mathf.PI * (140f - 90f * t) * t) * Mathf.Exp(-t * 14f) * 0.9f + Noise() * Mathf.Exp(-t * 9f) * 0.12f);
            Reload = Make("reload", 1.8f, (t) => ClickEnv(t, 0.25f) + ClickEnv(t, 0.55f) * 0.7f + ClickEnv(t, 1.25f) + ClickEnv(t, 1.5f) * 1.2f, Noise);
            Hit = Make("hit", 0.12f, (t) => Mathf.Sin(2 * Mathf.PI * 1900f * t) * Mathf.Exp(-t * 45f) * 0.7f);
            Kill = Make("kill", 0.5f, (t) => (Mathf.Sin(2 * Mathf.PI * 1300f * t) + Mathf.Sin(2 * Mathf.PI * 1950f * t)) * 0.4f * Mathf.Exp(-t * 7f));
            Hurt = Make("hurt", 0.3f, (t) => Mathf.Sign(Mathf.Sin(2 * Mathf.PI * (150f - 80f * t) * t)) * Mathf.Exp(-t * 9f) * 0.5f + Noise() * Mathf.Exp(-t * 25f) * 0.4f);
            Eliminated = Make("elim", 1.2f, (t) => Mathf.Sin(2 * Mathf.PI * (520f - 420f * t) * t) * (1f - t / 1.2f) * 0.6f);
            Click = Make("click", 0.06f, (t) => Noise() * Mathf.Exp(-t * 120f) * 0.6f);
            noise = Noise;
        }

        static Func<float> noise;
        static float ClickEnv(float t, float t0) { float d = t - t0; if (d < 0 || d > 0.06f) return 0; return (noise == null ? 0 : noise()) * Mathf.Exp(-d * 90f) * 0.6f; }

        static AudioClip Make(string name, float dur, Func<float, float> f, Func<float> n = null)
        {
            if (n != null) noise = n;
            int count = (int)(Rate * dur); var d = new float[count];
            for (int i = 0; i < count; i++) d[i] = Mathf.Clamp(f(i / (float)Rate), -1f, 1f);
            var c = AudioClip.Create(name, count, 1, Rate, false); c.SetData(d, 0); return c;
        }
    }
}
