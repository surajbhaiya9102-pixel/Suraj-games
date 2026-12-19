using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ARFps
{
    public enum Pane { None, Menu, Lobby, Hud, Result, Settings, Scan }

    public class HoldButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public Action Down, Up; bool held;
        public void OnPointerDown(PointerEventData e) { held = true; Down?.Invoke(); }
        public void OnPointerUp(PointerEventData e) { if (held) { held = false; Up?.Invoke(); } }
        public void OnPointerExit(PointerEventData e) { if (held) { held = false; Up?.Invoke(); } }
    }

    public class BoxFrame
    {
        public RectTransform Rt; readonly Image[] edges = new Image[4];
        public BoxFrame(Transform parent, Color c, float th = 4f)
        {
            Rt = UiKit.At("frame", parent, new Vector2(.5f, .5f), Vector2.zero, new Vector2(100, 100));
            edges[0] = Edge(new Vector2(0, 1), new Vector2(1, 1), new Vector2(.5f, 1), new Vector2(0, th), c);
            edges[1] = Edge(new Vector2(0, 0), new Vector2(1, 0), new Vector2(.5f, 0), new Vector2(0, th), c);
            edges[2] = Edge(new Vector2(0, 0), new Vector2(0, 1), new Vector2(0, .5f), new Vector2(th, 0), c);
            edges[3] = Edge(new Vector2(1, 0), new Vector2(1, 1), new Vector2(1, .5f), new Vector2(th, 0), c);
            Rt.gameObject.SetActive(false);
        }
        Image Edge(Vector2 amin, Vector2 amax, Vector2 piv, Vector2 size, Color c)
        {
            var r = new GameObject("e", typeof(RectTransform)).GetComponent<RectTransform>(); r.SetParent(Rt, false);
            r.anchorMin = amin; r.anchorMax = amax; r.pivot = piv; r.sizeDelta = size; r.anchoredPosition = Vector2.zero;
            var i = r.gameObject.AddComponent<Image>(); i.color = c; i.raycastTarget = false; return i;
        }
        public void SetColor(Color c) { foreach (var e in edges) e.color = c; }
    }

    class Bar
    {
        public RectTransform Root, FillRt; public Text Label; Image fillImg;
        public Bar(Transform p, Vector2 anchor, Vector2 pos, Vector2 size, int fs)
        {
            Root = UiKit.At("bar", p, anchor, pos, size); UiKit.Img(Root, new Color(0, 0, 0, 0.55f)); UiKit.Glow(Root.gameObject, new Color(0.1f, 1f, 0.45f, 0.6f));
            FillRt = UiKit.Fill("fill", Root); FillRt.offsetMin = new Vector2(3, 3); FillRt.offsetMax = new Vector2(-3, -3); fillImg = UiKit.Img(FillRt, UiKit.Neon);
            Label = UiKit.Txt(UiKit.Fill("lab", Root), "", fs, Color.white); UiKit.Glow(Label.gameObject, Color.black, 1.5f);
        }
        public void Set(float f, string text)
        {
            f = Mathf.Clamp01(f); FillRt.anchorMax = new Vector2(f, 1);
            fillImg.color = f > 0.5f ? UiKit.Neon : f > 0.25f ? UiKit.Amber : UiKit.Red; Label.text = text;
        }
    }

    /// <summary>All screens + HUD, built from code. GameManager wires the callbacks.</summary>
    public class Ui : MonoBehaviour
    {
        public Action<string> OnCreate; public Action<string, string> OnJoin;
        public Action OnScan, OnCancelScan, OnResume, OnConsent, OnLock, OnReady, OnLeave, OnRematch, OnToMenu, OnReload, OnRetryCamera, OnAppSettings, OnFireDown, OnFireUp;

        Canvas canvas; RectTransform root; readonly Dictionary<Pane, GameObject> panes = new Dictionary<Pane, GameObject>();
        // menu
        InputField nameIn, roomIn; Text menuStatus; Button resumeBtn, scanBtn;
        // lobby
        Text lobbyCode, lobbyPlayers, lobbyHint; RawImage qrImg; Button consentBtn, lockBtn, readyBtn; BoxFrame lobbyFrame; Text lobbyFrameLabel;
        // hud
        Text indicator, ammoText, oppName; Bar myBar, oppBar; Bar targetBar; BoxFrame targetFrame; RectTransform targetRoot; Text targetName;
        Image[] cross = new Image[4]; Image crossDot; float crossGap = 16f; RectTransform hitMarker; Image[] hitLines = new Image[4]; float hitAlpha;
        Image vignette; float vigAlpha; Button lockHudBtn, reloadBtn, leaveBtn; Text reloadText, noticeText; float leaveArmedUntil;
        // overlays
        Text banner; float bannerUntil; Text connText, elimText; GameObject camLayer; Text camText; Button camRetry, camSettings; Text scanText;
        // result / settings
        Text resultTitle, resultStats; Text fpsLbl, hzLbl; InputField urlIn, keyIn;

        public static Ui Create() { var go = new GameObject("UI", typeof(RectTransform)); DontDestroyOnLoad(go); var u = go.AddComponent<Ui>(); u.Build(); return u; }

        // ---------- helpers ----------
        public Vector2 S2C(Vector2 s) => new Vector2((s.x - Screen.width / 2f) / canvas.scaleFactor, (s.y - Screen.height / 2f) / canvas.scaleFactor);
        RectTransform NewPane(Pane p, Color bg) { var rt = UiKit.Fill(p.ToString(), root); var i = UiKit.Img(rt, bg); i.raycastTarget = bg.a > 0.01f; panes[p] = rt.gameObject; return rt; }
        static Vector2 A(float x, float y) => new Vector2(x, y);
        Text Label(Transform p, string s, int fs, Vector2 anchor, Vector2 pos, Vector2 size, Color c, TextAnchor al = TextAnchor.MiddleCenter) => UiKit.Txt(UiKit.At("lbl", p, anchor, pos, size), s, fs, c, al);

        void Build()
        {
            canvas = gameObject.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 10;
            var cs = gameObject.AddComponent<CanvasScaler>(); cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; cs.referenceResolution = new Vector2(1920, 1080);
            cs.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight; cs.matchWidthOrHeight = 0.5f;
            gameObject.AddComponent<GraphicRaycaster>(); root = (RectTransform)transform;
            BuildMenu(); BuildLobby(); BuildHud(); BuildResult(); BuildSettings(); BuildScan(); BuildOverlays();
            Show(Pane.Menu);
        }

        // ---------- MENU ----------
        void BuildMenu()
        {
            var p = NewPane(Pane.Menu, new Color(0, 0, 0, 0.62f));
            var t = Label(p, "AR ARENA", 120, A(.5f, 1), A(0, -40), A(1400, 150), UiKit.Neon); UiKit.Glow(t.gameObject, new Color(0.1f, 1f, 0.45f, 0.35f), 4);
            Label(p, "TWO-PLAYER LIVE-CAMERA AR SHOOTER", 34, A(.5f, 1), A(0, -190), A(1400, 50), UiKit.Dim);
            nameIn = UiKit.Input(p, "Your callsign", A(.5f, .5f), A(0, 150), A(720, 84), Settings.PlayerName);
            nameIn.characterLimit = 20;
            UiKit.Btn(p, "CREATE ROOM", A(.5f, .5f), A(0, 40), A(720, 90), () => OnCreate?.Invoke(nameIn.text));
            roomIn = UiKit.Input(p, "ROOM ID", A(.5f, .5f), A(-190, -70), A(340, 84)); roomIn.characterLimit = 6; roomIn.contentType = InputField.ContentType.Alphanumeric;
            UiKit.Btn(p, "JOIN", A(.5f, .5f), A(190, -70), A(340, 84), () => OnJoin?.Invoke(roomIn.text, nameIn.text));
            scanBtn = UiKit.Btn(p, "SCAN QR TO JOIN", A(.5f, .5f), A(0, -175), A(720, 84), () => OnScan?.Invoke());
            resumeBtn = UiKit.Btn(p, "RESUME LAST MATCH", A(.5f, .5f), A(0, -280), A(720, 84), () => OnResume?.Invoke(), 34, new Color(0.25f, 0.18f, 0.02f, 0.92f));
            menuStatus = Label(p, "", 30, A(.5f, .5f), A(0, -375), A(1300, 60), UiKit.Amber);
            UiKit.Btn(p, "SETTINGS", A(0, 0), A(40, 40), A(260, 76), () => Show(Pane.Settings), 30);
            Label(p, "All shooting is virtual. Only registered, consenting players can ever be targets.", 26, A(.5f, 0), A(0, 40), A(1500, 50), UiKit.Dim);
        }
        public void SetMenuStatus(string s) { if (menuStatus != null) menuStatus.text = s ?? ""; }
        public void SetCanResume(bool v) { resumeBtn.gameObject.SetActive(v); }
        public void SetScanAvailable(bool v) { scanBtn.gameObject.SetActive(v); }
        public string RoomInput { get => roomIn.text; set => roomIn.text = value; }

        // ---------- LOBBY ----------
        void BuildLobby()
        {
            var p = NewPane(Pane.Lobby, new Color(0, 0, 0, 0));
            lobbyFrame = new BoxFrame(p, Color.white); lobbyFrameLabel = Label(lobbyFrame.Rt, "", 30, A(.5f, 1), A(0, 40), A(500, 44), Color.white);
            var panel = UiKit.At("panel", p, A(1, .5f), A(-24, 0), A(780, 1040)); UiKit.Img(panel, UiKit.Panel); UiKit.Glow(panel.gameObject, new Color(0.1f, 1f, 0.45f, 0.4f));
            Label(panel, "ROOM CODE", 30, A(.5f, 1), A(0, -16), A(700, 40), UiKit.Dim);
            lobbyCode = Label(panel, "------", 104, A(.5f, 1), A(0, -56), A(700, 120), UiKit.Neon);
            var qr = UiKit.At("qr", panel, A(.5f, 1), A(0, -180), A(240, 240)); qrImg = qr.gameObject.AddComponent<RawImage>(); qrImg.color = Color.white; qrImg.raycastTarget = false;
            lobbyPlayers = Label(panel, "", 32, A(.5f, 1), A(0, -430), A(720, 150), Color.white, TextAnchor.UpperLeft);
            lobbyHint = Label(panel, "", 26, A(.5f, 1), A(0, -585), A(720, 76), UiKit.Amber);
            consentBtn = UiKit.Btn(panel, "I CONSENT TO PLAY", A(.5f, 1), A(0, -665), A(700, 78), () => OnConsent?.Invoke(), 32);
            lockBtn = UiKit.Btn(panel, "LOCK OPPONENT (AIM AT THEM)", A(.5f, 1), A(0, -751), A(700, 78), () => OnLock?.Invoke(), 30);
            readyBtn = UiKit.Btn(panel, "READY", A(.5f, 1), A(0, -837), A(700, 78), () => OnReady?.Invoke(), 34);
            UiKit.Btn(panel, "LEAVE ROOM", A(.5f, 1), A(0, -923), A(700, 78), () => OnLeave?.Invoke(), 30, new Color(0.25f, 0.04f, 0.05f, 0.92f));
            Label(p, "● GAME ACTIVE · VIRTUAL SHOOTING ONLY", 28, A(0, 1), A(40, -20), A(1000, 44), UiKit.Red, TextAnchor.MiddleLeft);
        }
        public void SetLobby(string code, string players, string hint, Texture qr, bool consentOn, bool canConsent, bool canLock, bool locked, bool canReady, bool readyOn)
        {
            lobbyCode.text = code; lobbyPlayers.text = players; lobbyHint.text = hint;
            qrImg.texture = qr; qrImg.gameObject.SetActive(qr != null);
            UiKit.SetLabel(consentBtn, consentOn ? "CONSENT GIVEN (TAP TO WITHDRAW)" : "I CONSENT TO PLAY"); consentBtn.interactable = canConsent;
            UiKit.SetLabel(lockBtn, locked ? "OPPONENT LOCKED (RE-LOCK)" : "LOCK OPPONENT (AIM AT THEM)"); lockBtn.interactable = canLock;
            UiKit.SetLabel(readyBtn, readyOn ? "READY - WAITING FOR OPPONENT" : "READY"); readyBtn.interactable = canReady;
        }
        public void SetLobbyFrame(bool vis, Vector2 screenCenter, Vector2 screenSize, bool locked, string label)
        {
            lobbyFrame.Rt.gameObject.SetActive(vis); if (!vis) return;
            lobbyFrame.Rt.anchoredPosition = S2C(screenCenter); lobbyFrame.Rt.sizeDelta = screenSize / canvas.scaleFactor;
            var c = locked ? UiKit.Neon : Color.white; lobbyFrame.SetColor(c); lobbyFrameLabel.color = c; lobbyFrameLabel.text = label;
        }

        // ---------- HUD ----------
        void BuildHud()
        {
            var p = NewPane(Pane.Hud, new Color(0, 0, 0, 0));
            vignette = UiKit.Img(UiKit.Fill("vig", p), new Color(1, 1, 1, 0), UiKit.Vignette);
            indicator = Label(p, "● GAME ACTIVE · VIRTUAL SHOOTING · REGISTERED PLAYERS ONLY", 28, A(.5f, 1), A(0, -14), A(1300, 44), UiKit.Red);
            myBar = new Bar(p, A(0, 1), A(40, -70), A(600, 46), 30);
            Label(p, "YOU", 24, A(0, 1), A(40, -122), A(300, 30), UiKit.Dim, TextAnchor.MiddleLeft);
            oppBar = new Bar(p, A(1, 1), A(-40, -70), A(600, 46), 30);
            oppName = Label(p, "OPPONENT", 24, A(1, 1), A(-40, -122), A(500, 30), UiKit.Dim, TextAnchor.MiddleRight);
            noticeText = Label(p, "", 30, A(.5f, 1), A(0, -130), A(1200, 50), UiKit.Amber);
            // crosshair
            for (int i = 0; i < 4; i++) { var r = UiKit.At("c" + i, p, A(.5f, .5f), Vector2.zero, i < 2 ? A(30, 4) : A(4, 30)); cross[i] = UiKit.Img(r, new Color(0.9f, 1f, 0.95f, 0.95f)); UiKit.Glow(r.gameObject, new Color(0, 0, 0, 0.8f), 1.5f); }
            crossDot = UiKit.Img(UiKit.At("dot", p, A(.5f, .5f), Vector2.zero, A(8, 8)), UiKit.Red, UiKit.Circle);
            // hit marker
            hitMarker = UiKit.At("hit", p, A(.5f, .5f), Vector2.zero, A(80, 80));
            for (int i = 0; i < 4; i++) { var r = UiKit.At("h" + i, hitMarker, A(.5f, .5f), Vector2.zero, A(5, 22)); r.localEulerAngles = new Vector3(0, 0, 45 + 90 * i); r.anchoredPosition = Quaternion.Euler(0, 0, 45 + 90 * i) * new Vector3(0, 22, 0); hitLines[i] = UiKit.Img(r, Color.white); }
            hitMarker.gameObject.SetActive(false);
            // opponent target overlay
            targetFrame = new BoxFrame(p, UiKit.Neon, 3);
            targetRoot = UiKit.At("tbar", p, A(.5f, .5f), Vector2.zero, A(320, 64));
            targetBar = new Bar(targetRoot, A(.5f, 0), A(0, 0), A(320, 30), 20);
            targetName = Label(targetRoot, "", 24, A(.5f, 1), Vector2.zero, A(320, 30), UiKit.Neon); UiKit.Glow(targetName.gameObject, Color.black, 1.5f);
            targetRoot.gameObject.SetActive(false);
            // buttons
            var fire = UiKit.Btn(p, "FIRE", A(1, 0), A(-70, 70), A(250, 250), null, 44, new Color(0.5f, 0.05f, 0.08f, 0.8f), UiKit.Circle);
            var hb = fire.gameObject.AddComponent<HoldButton>(); hb.Down = () => OnFireDown?.Invoke(); hb.Up = () => OnFireUp?.Invoke();
            reloadBtn = UiKit.Btn(p, "RELOAD", A(1, 0), A(-350, 90), A(170, 170), () => OnReload?.Invoke(), 28, new Color(0.04f, 0.2f, 0.12f, 0.8f), UiKit.Circle);
            reloadText = reloadBtn.GetComponentInChildren<Text>();
            ammoText = Label(p, "12 / 12", 96, A(1, 0), A(-70, 340), A(560, 120), Color.white, TextAnchor.MiddleRight); UiKit.Glow(ammoText.gameObject, new Color(0.1f, 1f, 0.45f, 0.4f), 3);
            lockHudBtn = UiKit.Btn(p, "LOCK TARGET", A(.5f, 0), A(0, 70), A(420, 80), () => OnLock?.Invoke(), 32, new Color(0.25f, 0.18f, 0.02f, 0.92f));
            leaveBtn = UiKit.Btn(p, "LEAVE MATCH", A(0, 0), A(40, 40), A(260, 70), () =>
            {
                if (Time.unscaledTime < leaveArmedUntil) { leaveArmedUntil = 0; UiKit.SetLabel(leaveBtn, "LEAVE MATCH"); OnLeave?.Invoke(); }
                else { leaveArmedUntil = Time.unscaledTime + 3f; UiKit.SetLabel(leaveBtn, "TAP AGAIN: FORFEIT"); }
            }, 24, new Color(0.25f, 0.04f, 0.05f, 0.85f));
        }
        public void SetHud(int hp, int max, int ammo, int mag, bool reloading, string oppNameStr, int oppHp, bool oppKnown)
        {
            myBar.Set(hp / (float)max, hp + " / " + max);
            oppBar.Root.gameObject.SetActive(oppKnown); oppName.gameObject.SetActive(oppKnown);
            if (oppKnown) { oppBar.Set(oppHp / (float)max, oppHp + " / " + max); oppName.text = oppNameStr; }
            ammoText.text = reloading ? "RELOADING" : ammo + " / " + mag; ammoText.color = (ammo == 0 || reloading) ? UiKit.Red : Color.white; ammoText.fontSize = reloading ? 64 : 96;
            if (Time.unscaledTime > leaveArmedUntil) UiKit.SetLabel(leaveBtn, "LEAVE MATCH");
        }
        public void SetNotice(string s) { noticeText.text = s ?? ""; }
        public void SetLockAvailable(bool v) { lockHudBtn.gameObject.SetActive(v); }
        public void SetTarget(bool vis, Vector2 screenCenter, Vector2 screenSize, string name, float frac, int hp)
        {
            targetFrame.Rt.gameObject.SetActive(vis); targetRoot.gameObject.SetActive(vis); if (!vis) return;
            targetFrame.Rt.anchoredPosition = S2C(screenCenter); targetFrame.Rt.sizeDelta = screenSize / canvas.scaleFactor;
            targetRoot.anchoredPosition = S2C(screenCenter + new Vector2(0, screenSize.y / 2f + 46));
            targetBar.Set(frac, hp.ToString()); targetName.text = name;
        }
        public void CrosshairKick() { crossGap = 40f; }
        public void HitMarker(bool kill) { hitAlpha = 1f; foreach (var l in hitLines) l.color = kill ? UiKit.Red : Color.white; hitMarker.gameObject.SetActive(true); }
        public void Vignette() { vigAlpha = 1f; }
        public void Float(string text, Vector2 screenPos, Color c, int size = 64) { StartCoroutine(FloatRoutine(text, S2C(screenPos), c, size)); }
        IEnumerator FloatRoutine(string text, Vector2 pos, Color c, int size)
        {
            var rt = UiKit.At("dmg", panes[Pane.Hud].transform, A(.5f, .5f), pos, A(400, 100)); var t = UiKit.Txt(rt, text, size, c); UiKit.Glow(t.gameObject, Color.black, 2);
            float drift = UnityEngine.Random.Range(-60f, 60f);
            for (float k = 0; k < 1f; k += Time.unscaledDeltaTime / 0.95f)
            {
                rt.anchoredPosition = pos + new Vector2(drift * k, 150f * k); rt.localScale = Vector3.one * (1f + 0.5f * Mathf.Sin(Mathf.Min(1f, k * 4f) * Mathf.PI * 0.5f));
                var cc = c; cc.a = 1f - k * k; t.color = cc; yield return null;
            }
            Destroy(rt.gameObject);
        }
        public void EliminationFx(Vector2 screenPos, bool me) { StartCoroutine(ElimRoutine(screenPos, me)); }
        IEnumerator ElimRoutine(Vector2 screenPos, bool me)
        {
            elimText.text = me ? "YOU WERE ELIMINATED" : "TARGET ELIMINATED"; elimText.color = me ? UiKit.Red : UiKit.Neon;
            var ring = UiKit.At("ring", panes[Pane.Hud].transform, A(.5f, .5f), me ? Vector2.zero : S2C(screenPos), A(60, 60)); var ri = UiKit.Img(ring, UiKit.Neon, UiKit.Circle);
            elimText.gameObject.SetActive(true);
            for (float k = 0; k < 1f; k += Time.unscaledDeltaTime / 1.6f)
            {
                ring.sizeDelta = Vector2.one * Mathf.Lerp(60, 900, k); var c = me ? UiKit.Red : UiKit.Neon; c.a = (1f - k) * 0.5f; ri.color = c;
                elimText.rectTransform.localScale = Vector3.one * (1f + 0.15f * Mathf.Sin(k * 20f) * (1f - k)); yield return null;
            }
            Destroy(ring.gameObject); yield return new WaitForSecondsRealtime(0.6f); elimText.gameObject.SetActive(false);
        }

        // ---------- RESULT ----------
        void BuildResult()
        {
            var p = NewPane(Pane.Result, new Color(0, 0, 0, 0.8f));
            resultTitle = Label(p, "", 170, A(.5f, .5f), A(0, 200), A(1600, 220), UiKit.Neon);
            resultStats = Label(p, "", 40, A(.5f, .5f), A(0, 20), A(1200, 200), Color.white);
            UiKit.Btn(p, "REMATCH", A(.5f, .5f), A(-210, -190), A(400, 90), () => OnRematch?.Invoke());
            UiKit.Btn(p, "MAIN MENU", A(.5f, .5f), A(210, -190), A(400, 90), () => OnToMenu?.Invoke(), 36, new Color(0.25f, 0.04f, 0.05f, 0.92f));
        }
        public void SetResult(bool won, string stats) { resultTitle.text = won ? "VICTORY" : "DEFEAT"; resultTitle.color = won ? UiKit.Neon : UiKit.Red; resultStats.text = stats; }

        // ---------- SETTINGS ----------
        void BuildSettings()
        {
            var p = NewPane(Pane.Settings, new Color(0.01f, 0.02f, 0.03f, 0.95f));
            Label(p, "SETTINGS", 80, A(.5f, 1), A(0, -30), A(900, 100), UiKit.Neon);
            float y = 150;
            Label(p, "MASTER VOLUME", 30, A(0, 1), A(120, -y), A(500, 40), Color.white, TextAnchor.MiddleLeft);
            UiKit.Slide(p, A(0, 1), A(640, -y), A(900, 40), Settings.Volume, v => Settings.Volume = v); y += 80;
            Label(p, "GUN SWAY SENSITIVITY", 30, A(0, 1), A(120, -y), A(500, 40), Color.white, TextAnchor.MiddleLeft);
            UiKit.Slide(p, A(0, 1), A(640, -y), A(900, 40), Settings.Sway, v => Settings.Sway = v); y += 80;
            Label(p, "RECOIL STRENGTH", 30, A(0, 1), A(120, -y), A(500, 40), Color.white, TextAnchor.MiddleLeft);
            UiKit.Slide(p, A(0, 1), A(640, -y), A(900, 40), Settings.Recoil, v => Settings.Recoil = v); y += 100;
            Button fb = null, hbtn = null;
            fb = UiKit.Btn(p, "", A(0, 1), A(120, -y), A(600, 76), () => { Settings.TargetFps = Settings.TargetFps == 60 ? 30 : 60; UiKit.SetLabel(fb, "TARGET FPS: " + Settings.TargetFps + "  (graphics)"); }, 30);
            UiKit.SetLabel(fb, "TARGET FPS: " + Settings.TargetFps + "  (graphics)");
            hbtn = UiKit.Btn(p, "", A(0, 1), A(760, -y), A(700, 76), () => { int c = Settings.DetectHz; Settings.DetectHz = c == 5 ? 10 : c == 10 ? 15 : 5; UiKit.SetLabel(hbtn, "PLAYER DETECTION: " + Settings.DetectHz + " Hz"); }, 30);
            UiKit.SetLabel(hbtn, "PLAYER DETECTION: " + Settings.DetectHz + " Hz"); y += 120;
            Label(p, "SUPABASE URL", 26, A(0, 1), A(120, -y), A(500, 36), UiKit.Dim, TextAnchor.MiddleLeft);
            urlIn = UiKit.Input(p, "https://xxxx.supabase.co", A(0, 1), A(120, -y - 40), A(1500, 70), Settings.BackendUrl, 28); y += 130;
            Label(p, "SUPABASE ANON KEY", 26, A(0, 1), A(120, -y), A(500, 36), UiKit.Dim, TextAnchor.MiddleLeft);
            keyIn = UiKit.Input(p, "eyJ...", A(0, 1), A(120, -y - 40), A(1500, 70), Settings.BackendKey, 24);
            UiKit.Btn(p, "SAVE & BACK", A(.5f, 0), A(0, 40), A(500, 90), () => { Settings.BackendUrl = urlIn.text; Settings.BackendKey = keyIn.text; Settings.PlayerName = nameIn.text; Show(Pane.Menu); SetMenuStatus(Settings.BackendConfigured ? "" : "Backend not configured yet."); });
        }

        // ---------- SCAN ----------
        void BuildScan()
        {
            var p = NewPane(Pane.Scan, new Color(0, 0, 0, 0));
            var box = UiKit.At("frame", p, A(.5f, .5f), Vector2.zero, A(520, 520)); var bf = new BoxFrame(p, UiKit.Neon, 6); bf.Rt.sizeDelta = A(520, 520); bf.Rt.gameObject.SetActive(true);
            scanText = Label(p, "Point the camera at the room QR code", 44, A(.5f, 1), A(0, -60), A(1500, 70), UiKit.Neon); UiKit.Glow(scanText.gameObject, Color.black, 2);
            UiKit.Btn(p, "CANCEL", A(.5f, 0), A(0, 60), A(400, 84), () => OnCancelScan?.Invoke(), 34, new Color(0.25f, 0.04f, 0.05f, 0.92f));
            Destroy(box.gameObject);
        }
        public void SetScanText(string s) { scanText.text = s; }

        // ---------- OVERLAYS ----------
        void BuildOverlays()
        {
            elimText = Label(root, "", 110, A(.5f, .5f), A(0, 120), A(1700, 160), UiKit.Neon); UiKit.Glow(elimText.gameObject, Color.black, 3); elimText.gameObject.SetActive(false);
            banner = Label(root, "", 40, A(.5f, 1), A(0, -190), A(1500, 70), UiKit.Neon); UiKit.Glow(banner.gameObject, Color.black, 2); banner.gameObject.SetActive(false);
            var c = UiKit.At("conn", root, A(.5f, .5f), A(0, -240), A(900, 70)); UiKit.Img(c, new Color(0, 0, 0, 0.75f)); var cr = UiKit.Fill("t", c); connText = UiKit.Txt(cr, "", 34, UiKit.Amber); connText.transform.parent.gameObject.SetActive(true);
            c.gameObject.name = "connBox"; connBox = c.gameObject; connBox.SetActive(false);
            var cl = UiKit.Fill("camLayer", root); UiKit.Img(cl, new Color(0, 0, 0, 0.9f)).raycastTarget = true; camLayer = cl.gameObject;
            camText = Label(cl, "Starting camera...", 44, A(.5f, .5f), A(0, 80), A(1500, 200), Color.white);
            camRetry = UiKit.Btn(cl, "RETRY", A(.5f, .5f), A(-230, -100), A(400, 90), () => OnRetryCamera?.Invoke());
            camSettings = UiKit.Btn(cl, "APP SETTINGS", A(.5f, .5f), A(230, -100), A(400, 90), () => OnAppSettings?.Invoke(), 32);
        }
        GameObject connBox;
        public void Banner(string s, Color c, float seconds) { banner.text = s; banner.color = c; banner.gameObject.SetActive(true); bannerUntil = Time.unscaledTime + seconds; }
        public void SetConn(string s) { connBox.SetActive(!string.IsNullOrEmpty(s)); if (!string.IsNullOrEmpty(s)) connText.text = s; }
        public void SetCamStatus(CameraFeed.Status s, string msg)
        {
            camLayer.SetActive(s != CameraFeed.Status.Running);
            if (s == CameraFeed.Status.Running) return;
            camText.text = msg; camRetry.gameObject.SetActive(s != CameraFeed.Status.Starting); camSettings.gameObject.SetActive(s == CameraFeed.Status.NeedsPermission);
        }

        // ---------- navigation / animation ----------
        public Pane Current { get; private set; }
        public void Show(Pane p)
        {
            Current = p; foreach (var kv in panes) kv.Value.SetActive(kv.Key == p);
            if (p == Pane.Settings) { urlIn.text = Settings.BackendUrl; keyIn.text = Settings.BackendKey; }
        }

        void Update()
        {
            if (banner != null && banner.gameObject.activeSelf && Time.unscaledTime > bannerUntil) banner.gameObject.SetActive(false);
            if (Current != Pane.Hud) return;
            var ic = indicator.color; ic.a = 0.6f + 0.4f * Mathf.Sin(Time.unscaledTime * 4f); indicator.color = ic;
            crossGap = Mathf.Lerp(crossGap, 16f, 12f * Time.unscaledDeltaTime);
            cross[0].rectTransform.anchoredPosition = A(-(crossGap + 15), 0); cross[1].rectTransform.anchoredPosition = A(crossGap + 15, 0);
            cross[2].rectTransform.anchoredPosition = A(0, crossGap + 15); cross[3].rectTransform.anchoredPosition = A(0, -(crossGap + 15));
            if (hitAlpha > 0) { hitAlpha -= Time.unscaledDeltaTime * 4f; foreach (var l in hitLines) { var c = l.color; c.a = Mathf.Max(0, hitAlpha); l.color = c; } if (hitAlpha <= 0) hitMarker.gameObject.SetActive(false); }
            if (vigAlpha > 0) { vigAlpha -= Time.unscaledDeltaTime * 1.6f; var c = vignette.color; c.a = Mathf.Max(0, vigAlpha) * 0.85f; vignette.color = c; }
        }
    }
}
