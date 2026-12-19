using System;
using System.Threading.Tasks;
using UnityEngine;

namespace ARFps
{
    /// <summary>Room/session/match client. Polls authoritative state; persists the session so a dropped player can reconnect.</summary>
    public class MatchClient : MonoBehaviour
    {
        [Serializable] class Auth { public string p_player, p_token; }
        [Serializable] class NameArg { public string p_name; }
        [Serializable] class JoinArg { public string p_room, p_name; }
        [Serializable] class BoolArg { public string p_player, p_token; public bool p_value; }
        [Serializable] class FireArg { public string p_player, p_token; public int p_seq; public bool p_hit; public float p_conf; public int p_track_ms; public float p_sig, p_aim; }

        public SessionInfo Session; public MatchState State; public bool Online = true;
        public event Action<MatchState> StateChanged; public event Action<bool> OnlineChanged;
        public bool HasSaved => Session != null && !string.IsNullOrEmpty(Session.token);
        public PlayerInfo Me => Session == null ? null : State?.Find(Session.player_id);
        public PlayerInfo Opp => Session == null ? null : State?.Other(Session.player_id);

        long lastMs; bool polling;

        public void LoadSaved()
        {
            var j = PlayerPrefs.GetString("session", "");
            if (j.Length > 0) { try { Session = JsonUtility.FromJson<SessionInfo>(j); } catch { Session = null; } }
        }
        void SaveSession() { PlayerPrefs.SetString("session", Session == null ? "" : JsonUtility.ToJson(Session)); PlayerPrefs.Save(); }
        public void ClearSession() { Session = null; State = null; lastMs = 0; SaveSession(); }

        Auth A() => new Auth { p_player = Session.player_id, p_token = Session.token };

        void Begin(string json)
        {
            Session = JsonUtility.FromJson<SessionInfo>(json); State = null; lastMs = 0; SaveSession(); StartPoll();
        }

        public async Task<string> CreateRoom(string name)
        {
            try { Begin(await Supabase.Rpc("create_room", new NameArg { p_name = name })); return null; }
            catch (BackendException e) { return e.Code; }
        }
        public async Task<string> JoinRoom(string room, string name)
        {
            try { Begin(await Supabase.Rpc("join_room", new JoinArg { p_room = room.Trim().ToUpperInvariant(), p_name = name })); return null; }
            catch (BackendException e) { return e.Code; }
        }
        public async Task<string> Resume()
        {
            if (!HasSaved) return "no_session";
            try { Apply(JsonUtility.FromJson<MatchState>(await Supabase.Rpc("get_state", A()))); StartPoll(); return null; }
            catch (BackendException e) { if (!e.Network) ClearSession(); return e.Code; }
        }

        async Task<string> CallState(string fn, object args)
        {
            if (Session == null) return "no_session";
            try { Apply(JsonUtility.FromJson<MatchState>(await Supabase.Rpc(fn, args))); return null; }
            catch (BackendException e) { return e.Code; }
        }
        public Task<string> SetConsent(bool v) => CallState("set_consent", new BoolArg { p_player = Session?.player_id, p_token = Session?.token, p_value = v });
        public Task<string> SetReady(bool v) => CallState("set_ready", new BoolArg { p_player = Session?.player_id, p_token = Session?.token, p_value = v });
        public Task<string> Reload() => CallState("reload", Session == null ? null : A());
        public Task<string> Rematch() => CallState("rematch", Session == null ? null : A());

        public async Task<FireResult> Fire(int seq, bool hit, float conf, int trackMs, float sig, float aim)
        {
            if (Session == null) return null;
            try
            {
                var r = JsonUtility.FromJson<FireResult>(await Supabase.Rpc("fire", new FireArg
                { p_player = Session.player_id, p_token = Session.token, p_seq = seq, p_hit = hit, p_conf = conf, p_track_ms = trackMs, p_sig = sig, p_aim = aim }, 4));
                if (r != null && r.state != null) Apply(r.state);
                return r;
            }
            catch (BackendException) { return null; }
        }

        /// <summary>Leave (lobby/finished) or forfeit (active). Always clears the local session.</summary>
        public async Task Leave()
        {
            if (Session != null) { try { await Supabase.Rpc("leave_room", A()); } catch (BackendException) { } }
            ClearSession();
        }

        void Apply(MatchState s)
        {
            if (s == null || s.room == null) return;
            if (s.server_ms < lastMs) return;
            lastMs = s.server_ms; State = s; StateChanged?.Invoke(s);
        }

        void SetOnline(bool v) { if (Online == v) return; Online = v; OnlineChanged?.Invoke(v); }
        void StartPoll() { if (!polling) PollLoop(); }

        async void PollLoop()
        {
            polling = true; int fails = 0;
            while (this != null && Session != null)
            {
                try
                {
                    Apply(JsonUtility.FromJson<MatchState>(await Supabase.Rpc("get_state", A(), 5)));
                    fails = 0; SetOnline(true);
                }
                catch (BackendException e)
                {
                    if (e.Code == "unauthorized") { ClearSession(); break; }
                    fails++; if (fails >= 2) SetOnline(false);
                }
                if (this == null) break;
                bool active = State != null && State.room != null && State.room.status == "active";
                int delay = fails > 0 ? Mathf.Min(3000, 500 * (fails + 1)) : (active ? 250 : 700);
                await Task.Delay(delay);
            }
            polling = false;
            if (this != null) SetOnline(true);
        }
    }
}
