using System.Collections;
using UnityEngine;

namespace ARFps
{
    /// <summary>Procedural first-person pistol + hands (primitives, no external assets) with recoil, muzzle flash, sway and reload animation.</summary>
    public class GunView : MonoBehaviour
    {
        Transform gun, slide, mag, flash;
        Vector3 basePos = new Vector3(0.13f, -0.15f, 0.34f), kickPos, sway, swayTarget, reloadOffset;
        Vector3 kickRot, reloadRot;
        bool reloading;

        static Material Mat(Color c) { var m = new Material(Shader.Find("Unlit/Color")); m.color = c; return m; }
        static Transform Part(Transform p, PrimitiveType t, string n, Vector3 pos, Vector3 scale, Color c, Vector3 euler = default)
        {
            var go = GameObject.CreatePrimitive(t); Destroy(go.GetComponent<Collider>());
            go.name = n; go.transform.SetParent(p, false); go.transform.localPosition = pos; go.transform.localScale = scale;
            go.transform.localEulerAngles = euler; go.GetComponent<Renderer>().sharedMaterial = Mat(c); return go.transform;
        }

        public void Attach(Transform cam)
        {
            transform.SetParent(cam, false);
            gun = new GameObject("Gun").transform; gun.SetParent(transform, false); gun.localPosition = basePos;
            var steel = new Color(0.13f, 0.14f, 0.16f); var dark = new Color(0.07f, 0.08f, 0.09f);
            Part(gun, PrimitiveType.Cube, "body", Vector3.zero, new Vector3(0.05f, 0.07f, 0.26f), steel);
            slide = Part(gun, PrimitiveType.Cube, "slide", new Vector3(0, 0.05f, 0.01f), new Vector3(0.046f, 0.03f, 0.27f), new Color(0.2f, 0.21f, 0.24f));
            Part(gun, PrimitiveType.Cylinder, "barrel", new Vector3(0, 0.045f, 0.16f), new Vector3(0.02f, 0.09f, 0.02f), dark, new Vector3(90, 0, 0)).SetParent(slide, true);
            Part(gun, PrimitiveType.Cube, "grip", new Vector3(0, -0.095f, -0.07f), new Vector3(0.048f, 0.13f, 0.055f), dark, new Vector3(14, 0, 0));
            mag = Part(gun, PrimitiveType.Cube, "mag", new Vector3(0, -0.1f, -0.045f), new Vector3(0.036f, 0.11f, 0.045f), new Color(0.05f, 0.05f, 0.06f), new Vector3(14, 0, 0));
            Part(gun, PrimitiveType.Cube, "sightF", new Vector3(0, 0.073f, 0.13f), new Vector3(0.01f, 0.018f, 0.012f), new Color(0.1f, 1f, 0.45f));
            Part(gun, PrimitiveType.Cube, "sightR", new Vector3(0, 0.07f, -0.1f), new Vector3(0.026f, 0.016f, 0.012f), dark);
            Part(gun, PrimitiveType.Cube, "neon", new Vector3(0.0265f, 0.01f, 0.02f), new Vector3(0.004f, 0.012f, 0.2f), new Color(0.1f, 1f, 0.45f));
            // hands + sleeves
            var skin = new Color(0.78f, 0.58f, 0.46f); var sleeve = new Color(0.09f, 0.12f, 0.1f);
            Part(gun, PrimitiveType.Cube, "handR", new Vector3(0.0f, -0.085f, -0.075f), new Vector3(0.07f, 0.075f, 0.075f), skin, new Vector3(14, 0, 0));
            Part(gun, PrimitiveType.Cube, "armR", new Vector3(0.03f, -0.17f, -0.3f), new Vector3(0.075f, 0.075f, 0.38f), sleeve, new Vector3(-14, -5, 0));
            Part(gun, PrimitiveType.Cube, "handL", new Vector3(-0.005f, -0.065f, 0.0f), new Vector3(0.065f, 0.05f, 0.085f), skin, new Vector3(0, 0, 0));
            Part(gun, PrimitiveType.Cube, "armL", new Vector3(-0.09f, -0.12f, -0.16f), new Vector3(0.075f, 0.07f, 0.42f), sleeve, new Vector3(-6, 24, 0));
            flash = Part(gun, PrimitiveType.Sphere, "flash", new Vector3(0, 0.045f, 0.34f), new Vector3(0.11f, 0.11f, 0.03f), new Color(1f, 0.85f, 0.3f));
            Part(flash, PrimitiveType.Sphere, "core", Vector3.zero, new Vector3(0.55f, 0.55f, 1f), Color.white);
            flash.gameObject.SetActive(false);
        }

        public void SetVisible(bool v) { gameObject.SetActive(v); }

        public void Fire()
        {
            float r = Mathf.Lerp(0.4f, 1.6f, Settings.Recoil);
            kickPos += new Vector3(0, 0.006f, -0.045f) * r; kickRot += new Vector3(-5.5f * r, Random.Range(-1.2f, 1.2f) * r, Random.Range(-1.5f, 1.5f) * r);
            StopCoroutine(nameof(FlashRoutine)); StartCoroutine(nameof(FlashRoutine));
            StartCoroutine(SlideKick());
        }
        IEnumerator FlashRoutine() { flash.localEulerAngles = new Vector3(0, 0, Random.Range(0f, 360f)); flash.gameObject.SetActive(true); yield return new WaitForSecondsRealtime(0.05f); flash.gameObject.SetActive(false); }
        IEnumerator SlideKick() { slide.localPosition += new Vector3(0, 0, -0.05f); yield return new WaitForSecondsRealtime(0.06f); slide.localPosition = new Vector3(0, 0.05f, 0.01f); }

        public void PlayReload(float seconds) { if (!reloading) StartCoroutine(ReloadRoutine(Mathf.Max(0.6f, seconds))); }
        IEnumerator ReloadRoutine(float dur)
        {
            reloading = true; var magHome = mag.localPosition;
            float t = 0, d1 = dur * 0.2f, d2 = dur * 0.3f, d3 = dur * 0.3f, d4 = dur * 0.2f;
            while (t < d1) { t += Time.unscaledDeltaTime; float k = Mathf.SmoothStep(0, 1, t / d1); reloadOffset = new Vector3(0.02f, -0.06f, 0) * k; reloadRot = new Vector3(18, 0, -22) * k; yield return null; }
            t = 0; while (t < d2) { t += Time.unscaledDeltaTime; mag.localPosition = magHome + new Vector3(0, -0.28f * (t / d2), 0); yield return null; }
            mag.gameObject.SetActive(false); mag.localPosition = magHome + new Vector3(0, -0.28f, 0); mag.gameObject.SetActive(true);
            t = 0; while (t < d3) { t += Time.unscaledDeltaTime; mag.localPosition = Vector3.Lerp(magHome + new Vector3(0, -0.28f, 0), magHome, Mathf.SmoothStep(0, 1, t / d3)); yield return null; }
            mag.localPosition = magHome;
            slide.localPosition += new Vector3(0, 0, -0.06f); yield return new WaitForSecondsRealtime(0.08f); slide.localPosition = new Vector3(0, 0.05f, 0.01f);
            t = 0; while (t < d4) { t += Time.unscaledDeltaTime; float k = 1 - Mathf.SmoothStep(0, 1, t / d4); reloadOffset = new Vector3(0.02f, -0.06f, 0) * k; reloadRot = new Vector3(18, 0, -22) * k; yield return null; }
            reloadOffset = Vector3.zero; reloadRot = Vector3.zero; reloading = false;
        }

        void Update()
        {
            if (gun == null) return;
            Vector3 rate = Input.gyro.enabled ? (Vector3)Input.gyro.rotationRateUnbiased : Vector3.zero;
            float amt = Settings.Sway * 0.02f;
            swayTarget = new Vector3(Mathf.Clamp(-rate.y * amt, -0.04f, 0.04f), Mathf.Clamp(rate.x * amt, -0.04f, 0.04f), 0);
            sway = Vector3.Lerp(sway, swayTarget, 10f * Time.unscaledDeltaTime);
            kickPos = Vector3.Lerp(kickPos, Vector3.zero, 14f * Time.unscaledDeltaTime);
            kickRot = Vector3.Lerp(kickRot, Vector3.zero, 12f * Time.unscaledDeltaTime);
            float bob = Mathf.Sin(Time.unscaledTime * 1.6f) * 0.0015f;
            gun.localPosition = basePos + sway + kickPos + reloadOffset + new Vector3(0, bob, 0);
            gun.localRotation = Quaternion.Euler(kickRot + reloadRot + new Vector3(sway.y * 40f, sway.x * 40f, 0));
        }
    }
}
