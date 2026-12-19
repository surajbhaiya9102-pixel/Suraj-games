using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ARFps
{
    /// <summary>Entry point (auto-created at startup, so the scene can be empty). Orchestrates camera, vision, backend, weapon and UI.</summary>
    public class GameManager : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot() { if (FindFirstObjectByType<GameManager>() == null) new GameObject("ARFps").AddComponent<GameManager>(); }

        Ui ui; CameraFeed feed; MatchClient client; PersonDetector detector; readonly PlayerTracker tracker = new PlayerTracker();
        readonly WeaponController weapon = new WeaponController(); GunView gun; AudioSource audioSrc;
        Texture2D detTex, scanTex, qrTex; string qrFor;
        Pane pane = Pane.Menu; float nextDetect, nextScan; bool detectorFailed, fireHeld, joining, resultShown, elimFx, notifiedLost;
        int seq, inFlight, prevMyHp = -1; float resultAt = -1f;

        void Awake()
        {
            DontDestroyOnLoad(gameObject);
            Settings.Apply(); Screen.orientation = ScreenOrientation.LandscapeLeft; Screen.sleepTimeout = SleepTimeout.NeverSleep;
            Input.gyro.enabled = true; Sfx.Build();
            if (FindFirstObjectByType<EventSystem>() == null) new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
            audioSrc = gameObject.AddComponent<AudioSource>();
            feed = gameObject.AddComponent<CameraFeed>(); client = gameObject.AddComponent<MatchClient>(); client.LoadSaved();
            ui = Ui.Create();
            ui.OnCreate = n => Create(n); ui.OnJoin = (r, n) => Join(r, n); ui.OnScan = StartScan; ui.OnCancelScan = () => { pane = Pane.Menu; ui.Show(Pane.Menu); };
            ui.OnResume = Resume; ui.OnConsent = Consent; ui.OnLock = Lock; ui.OnReady = Ready; ui.OnLeave = Leave; ui.OnRematch = Rematch; ui.OnToMenu = ToMenu;
            ui.OnReload = DoReload; ui.OnFireDown = () => fireHeld = true; ui.OnFireUp = () => fireHeld = false;
            ui.OnRetryCamera = feed.Retry; ui.OnAppSettings = feed.OpenAppSettings;
            client.StateChanged += OnState; client.OnlineChanged += ok => ui.SetConn(ok ? null : "CONNECTION LOST - RECONNECTING...");
            ui.SetCanResume(client.HasSaved); ui.SetScanAvailable(QrKit.Available);
            if (!Settings.BackendConfigured) ui.SetMenuStatus("Backend not configured: open SETTINGS and enter your Supabase URL + anon key.");
            StartCoroutine(feed.Boot());
        }

        void Play(AudioClip c, float v = 1f) { if (c != null) audioSrc.PlayOneShot(c, v); }
        string Describe(string code)
        {
            switch (code)
            {
                case "room_not_found": return "Room not found.";
                case "room_full": return "Room is full.";
                case "room_not_joinable": return "That match has already started.";
                case "backend_not_configured": return "Backend not configured: open SETTINGS.";
                case "network": return "No connection to the game server.";
                case "unauthorized": return "Session expired.";
                case "consent_required": return "Both players must consent first.";
                default: return "Error: " + code;
            }
        }

        // ---------------- menu actions ----------------
        async void Create(string name)
        {
            Settings.PlayerName = name; ui.SetMenuStatus("Creating room...");
            var err = await client.CreateRoom(Settings.PlayerName);
            if (err != null) { ui.SetMenuStatus(Describe(err)); return; }
            ui.SetMenuStatus(""); EnterLobby();
        }
        async void Join(string room, string name)
        {
            if (joining) return;
            if (string.IsNullOrWhiteSpace(room) || room.Trim().Length != 6) { ui.SetMenuStatus("Enter the 6-character room ID."); return; }
            joining = true; Settings.PlayerName = name; ui.SetMenuStatus("Joining...");
            var err = await client.JoinRoom(room, Settings.PlayerName); joining = false;
            if (err != null) { ui.SetMenuStatus(Describe(err)); return; }
            ui.SetMenuStatus(""); EnterLobby();
        }
        async void Resume()
        {
            ui.SetMenuStatus("Reconnecting...");
            var err = await client.Resume();
            if (err != null) { ui.SetMenuStatus(Describe(err)); ui.SetCanResume(client.HasSaved); return; }
            ui.SetMenuStatus(""); Route(client.State, true);
        }
        void StartScan() { if (feed.State != CameraFeed.Status.Running) return; pane = Pane.Scan; ui.Show(Pane.Scan); ui.SetScanText("Point the camera at the room QR code"); }
        void RunScan()
        {
            if (Time.unscaledTime < nextScan) return; nextScan = Time.unscaledTime + 0.35f;
            if (!feed.TryCapture(640, 480, ref scanTex)) return;
            var text = QrKit.Decode(scanTex);
            if (!string.IsNullOrEmpty(text) && text.StartsWith("ARFPS:") && text.Length == 12)
            { pane = Pane.Menu; ui.Show(Pane.Menu); Join(text.Substring(6), Settings.PlayerName); }
        }

        // ---------------- lobby ----------------
        void EnterLobby()
        {
            pane = Pane.Lobby; ui.Show(Pane.Lobby); gun?.SetVisible(false); fireHeld = false; resultShown = false; resultAt = -1f; elimFx = false;
            RefreshLobby();
        }
        void RefreshLobby()
        {
            var me = client.Me; var opp = client.Opp; var room = client.State?.room;
            string code = client.Session != null ? client.Session.room_id : "------";
            if (qrFor != code) { qrFor = code; qrTex = QrKit.Available ? QrKit.Make("ARFPS:" + code) : null; }
            if (me == null || room == null) { ui.SetLobby(code, "Connecting...", "", qrTex, false, false, false, false, false, false); return; }
            string L(PlayerInfo p, string tag) => tag + "  " + p.name + (p.connected ? "" : "  (offline)") + "\n     consent: " + (p.consented ? "YES" : "no") + "   ready: " + (p.ready ? "YES" : "no");
            string players = L(me, "YOU ") + "\n" + (opp != null ? L(opp, "FOE ") : "FOE   waiting for opponent to join...");
            bool locked = tracker.OpponentId >= 0 && tracker.HasReference;
            bool oppConsent = opp != null && opp.consented;
            string hint = !me.consented ? "Read & tap CONSENT: you agree to be a virtual target and to use your camera."
                : opp == null ? "Share the room code or QR with your opponent."
                : !oppConsent ? "Waiting for your opponent to consent..."
                : !locked ? "Stand so your opponent is in view, aim at them, tap LOCK OPPONENT."
                : me.ready ? "Waiting for opponent to be ready..." : "Locked. Tap READY.";
            ui.SetLobby(code, players, hint, qrTex, me.consented, true, me.consented && oppConsent && feed.State == CameraFeed.Status.Running, locked, me.consented && oppConsent && locked, me.ready);
        }
        async void Consent()
        {
            var me = client.Me; if (me == null) return;
            bool v = !me.consented; if (!v) tracker.ClearLock();
            var err = await client.SetConsent(v); if (err != null) ui.Banner(Describe(err), UiKit.Red, 2.5f); RefreshLobby();
        }
        void Lock()
        {
            if (feed.State != CameraFeed.Status.Running) return;
            var opp = client.Opp; if (opp == null || !opp.consented) { ui.Banner("Opponent must consent first", UiKit.Red, 2f); return; }
            var c = feed.ScreenToImage(new Vector2(Screen.width / 2f, Screen.height / 2f));
            if (tracker.LockOpponentNearest(c, Time.unscaledTime)) { ui.Banner("OPPONENT LOCKED", UiKit.Neon, 1.5f); Play(Sfx.Click); }
            else ui.Banner("No person found near the crosshair", UiKit.Red, 2f);
            RefreshLobby();
        }
        async void Ready()
        {
            var me = client.Me; if (me == null) return;
            if (tracker.OpponentId < 0) { ui.Banner("Lock your opponent first", UiKit.Red, 2f); return; }
            var err = await client.SetReady(!me.ready); if (err != null) ui.Banner(Describe(err), UiKit.Red, 2.5f); RefreshLobby();
        }
        async void Leave()
        {
            fireHeld = false; tracker.ClearLock(); await client.Leave(); GoMenu("");
        }
        async void Rematch()
        {
            tracker.ClearLock(); var err = await client.Rematch(); if (err != null) { ui.Banner(Describe(err), UiKit.Red, 2.5f); return; }
            EnterLobby();
        }
        async void ToMenu() { tracker.ClearLock(); await client.Leave(); GoMenu(""); }
        void GoMenu(string status)
        {
            pane = Pane.Menu; ui.Show(Pane.Menu); gun?.SetVisible(false); ui.SetCanResume(client.HasSaved); ui.SetMenuStatus(status); ui.SetConn(null);
        }

        // ---------------- state routing ----------------
        void OnState(MatchState s) { if (pane == Pane.Lobby || pane == Pane.Hud || pane == Pane.Result) Route(s, false); }

        void Route(MatchState s, bool force)
        {
            if (s == null || s.room == null) return;
            switch (s.room.status)
            {
                case "lobby": if (pane != Pane.Lobby) EnterLobby(); else RefreshLobby(); break;
                case "active": if (pane != Pane.Hud) EnterMatch(s); HandleMatchChanges(); break;
                case "finished":
                    if (pane == Pane.Hud)
                    {
                        HandleMatchChanges();
                        if (resultAt < 0 && !resultShown) resultAt = Time.unscaledTime + (s.room.end_reason == "elimination" ? 2.4f : 0.3f);
                    }
                    else if (pane != Pane.Result) ShowResult();
                    break;
            }
        }

        void EnterMatch(MatchState s)
        {
            pane = Pane.Hud; ui.Show(Pane.Hud); weapon.Configure(s.room); weapon.Reset();
            seq = 0; inFlight = 0; prevMyHp = -1; resultShown = false; resultAt = -1f; elimFx = false; notifiedLost = false; fireHeld = false;
            if (gun != null) gun.SetVisible(true);
            ui.Banner("MATCH START", UiKit.Neon, 1.6f); Play(Sfx.Click);
        }

        void HandleMatchChanges()
        {
            var me = client.Me; var opp = client.Opp; if (me == null) return;
            if (prevMyHp >= 0 && me.hp < prevMyHp)
            { ui.Vignette(); Play(Sfx.Hurt); ui.Float("-" + (prevMyHp - me.hp), new Vector2(Screen.width / 2f, Screen.height * 0.3f), UiKit.Red, 80); }
            prevMyHp = me.hp;
            weapon.Sync(me, inFlight > 0);
            if (!elimFx && (me.hp <= 0 || (opp != null && opp.hp <= 0)))
            {
                elimFx = true; bool mine = me.hp <= 0; Play(mine ? Sfx.Eliminated : Sfx.Kill);
                Vector2 pos = new Vector2(Screen.width / 2f, Screen.height / 2f);
                var t = tracker.Opponent; if (!mine && t != null) pos = feed.ImageToScreen(tracker.Predict(t, Time.unscaledTime).center);
                ui.EliminationFx(pos, mine);
            }
            ui.SetNotice(opp != null && !opp.connected && client.State.room.status == "active" ? "OPPONENT CONNECTION LOST - MATCH ENDS AUTOMATICALLY IN 45s" : "");
        }

        void ShowResult()
        {
            resultShown = true; pane = Pane.Result; fireHeld = false; var me = client.Me;
            bool won = me != null && client.State != null && client.State.room.winner == me.id;
            string reason = client.State?.room.end_reason;
            string why = reason == "forfeit" ? "Opponent left the match" : reason == "opponent_timeout" ? "Opponent disconnected" : "Elimination";
            int shots = me?.shots ?? 0, hits = me?.hits ?? 0;
            ui.SetResult(won, why + "\nShots " + shots + "   Hits " + hits + "   Accuracy " + (shots > 0 ? Mathf.RoundToInt(100f * hits / shots) : 0) + "%\nHP left: " + (me?.hp ?? 0));
            ui.Show(Pane.Result); gun?.SetVisible(false); tracker.ClearLock();
        }

        // ---------------- per-frame ----------------
        void Update()
        {
            ui.SetCamStatus(feed.State, feed.Message);
            if (gun == null && feed.Cam != null) { gun = new GameObject("GunView").AddComponent<GunView>(); gun.Attach(feed.Cam.transform); gun.SetVisible(false); DontDestroyOnLoad(gun.gameObject); }
            if (feed.State != CameraFeed.Status.Running) return;

            if (pane == Pane.Scan) RunScan();
            bool lobbyVision = pane == Pane.Lobby && client.Me != null && client.Me.consented && client.Opp != null && client.Opp.consented;
            if ((pane == Pane.Hud || lobbyVision) && Time.unscaledTime >= nextDetect) RunDetection();
            if (pane == Pane.Lobby) UpdateLobbyOverlay();
            if (pane == Pane.Hud) { UpdateHud(); if (fireHeld) TryFire(); }
            if (resultAt > 0 && Time.unscaledTime >= resultAt) { resultAt = -1f; if (!resultShown) ShowResult(); }
        }

        void RunDetection()
        {
            nextDetect = Time.unscaledTime + 1f / Mathf.Max(1, Settings.DetectHz);
            if (detector == null) detector = new PersonDetector();
            if (!detector.Ready) { if (!detectorFailed) { detectorFailed = true; ui.Banner("Vision model unavailable: " + detector.Error, UiKit.Red, 8f); } return; }
            if (!feed.TryCapture(320, 240, ref detTex)) return;
            tracker.Update(detector.Detect(detTex), detTex, Time.unscaledTime);
        }

        void UpdateLobbyOverlay()
        {
            var c = feed.ScreenToImage(new Vector2(Screen.width / 2f, Screen.height / 2f));
            var opp = tracker.Opponent; Track t = opp ?? (tracker.HasReference ? null : tracker.NearestCandidate(c));
            if (t == null || !tracker.IsFresh(Time.unscaledTime, 1f) || client.Opp == null || !client.Opp.consented) { ui.SetLobbyFrame(false, default, default, false, ""); return; }
            Frame(tracker.Predict(t, Time.unscaledTime), out var ctr, out var size);
            ui.SetLobbyFrame(true, ctr, size, opp != null, opp != null ? "LOCKED: " + client.Opp.name : "CANDIDATE");
            if (Time.frameCount % 15 == 0) RefreshLobby();
        }

        void Frame(Rect box, out Vector2 center, out Vector2 size)
        {
            var a = feed.ImageToScreen(new Vector2(box.xMin, box.yMin)); var b = feed.ImageToScreen(new Vector2(box.xMax, box.yMax));
            center = (a + b) / 2f; size = new Vector2(Mathf.Abs(a.x - b.x), Mathf.Abs(a.y - b.y));
        }

        void UpdateHud()
        {
            weapon.Tick(); var me = client.Me; var oi = client.Opp; var room = client.State?.room; if (me == null || room == null) return;
            ui.SetHud(me.hp, room.max_hp, weapon.Ammo, weapon.Mag, weapon.Reloading, oi != null ? oi.name : "", oi != null ? oi.hp : 0, oi != null);
            var opp = tracker.Opponent; ui.SetLockAvailable(opp == null && tracker.OpponentId < 0 && !tracker.HasReference);
            if (opp != null && oi != null && oi.hp > 0 && tracker.IsFresh(Time.unscaledTime, 1f))
            {
                Frame(tracker.Predict(opp, Time.unscaledTime), out var ctr, out var size);
                ui.SetTarget(true, ctr, new Vector2(Mathf.Max(80, size.x), Mathf.Max(120, size.y)), oi.name, oi.hp / (float)room.max_hp, oi.hp);
            }
            else ui.SetTarget(false, default, default, "", 0, 0);
            if (tracker.HasReference && opp == null && !notifiedLost) { notifiedLost = true; ui.SetNotice("TARGET LOST - FACE YOUR OPPONENT TO RE-ACQUIRE"); }
            else if (opp != null) notifiedLost = false;
        }

        // ---------------- weapon ----------------
        void DoReload()
        {
            weapon.Tick(); if (pane != Pane.Hud || !weapon.CanReload) return;
            weapon.BeginReload(); gun?.PlayReload(weapon.ReloadMs / 1000f); Play(Sfx.Reload); ReloadRpc();
        }
        async void ReloadRpc() { await client.Reload(); }

        void TryFire()
        {
            weapon.Tick();
            if (!weapon.CanFire) { if (weapon.Ammo <= 0 && !weapon.Reloading) DoReload(); return; }
            var me = client.Me; if (me == null || me.hp <= 0) return;
            bool hit = false; float conf = 0, sig = 0, aim = 9f; int trackMs = 0; Vector2 targetScreen = new Vector2(Screen.width / 2f, Screen.height / 2f);
            var opp = tracker.Opponent;
            if (opp != null && tracker.IsFresh(Time.unscaledTime))
            {
                var box = tracker.Predict(opp, Time.unscaledTime);
                var c = feed.ScreenToImage(new Vector2(Screen.width / 2f, Screen.height / 2f));
                if (box.Contains(c))
                {
                    hit = true; conf = opp.Conf; sig = opp.SigScore; trackMs = (int)(tracker.TrackedSeconds(opp, Time.unscaledTime) * 1000f);
                    var bc = box.center; aim = Mathf.Max(Mathf.Abs(c.x - bc.x) / (box.width / 2f), Mathf.Abs(c.y - bc.y) / (box.height / 2f));
                    targetScreen = feed.ImageToScreen(bc);
                }
            }
            weapon.Fired(); gun?.Fire(); Play(Sfx.Shot, 0.9f); ui.CrosshairKick();
            FireRpc(hit, conf, trackMs, sig, aim, targetScreen);
            if (weapon.Ammo <= 0) DoReload();
        }

        async void FireRpc(bool hit, float conf, int trackMs, float sig, float aim, Vector2 targetScreen)
        {
            int s = ++seq; inFlight++; FireResult r = null;
            try { r = await client.Fire(s, hit, conf, trackMs, sig, aim); } finally { inFlight--; }
            if (this == null || r == null) return;
            if (r.ok && r.applied)
            {
                bool kill = r.target_hp <= 0; ui.HitMarker(kill); Play(kill ? Sfx.Kill : Sfx.Hit);
                ui.Float("-" + r.damage, targetScreen + new Vector2(0, 60), kill ? UiKit.Red : Color.white, kill ? 84 : 64);
            }
            else if (r.reason == "reloading" && !weapon.Reloading) weapon.BeginReload();
        }

        void OnDestroy() { detector?.Dispose(); }
    }
}
