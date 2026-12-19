using System;

namespace ARFps
{
    [Serializable] public class RoomInfo { public string id, status, winner, end_reason; public int max_hp, damage, mag_size, fire_interval_ms, reload_ms; }
    [Serializable] public class PlayerInfo { public string id, name; public int seat, hp, ammo, hits, shots; public bool consented, ready, reloading, connected; }
    [Serializable]
    public class MatchState
    {
        public RoomInfo room; public PlayerInfo[] players; public long server_ms;
        public PlayerInfo Find(string id) { if (players == null || id == null) return null; foreach (var p in players) if (p.id == id) return p; return null; }
        public PlayerInfo Other(string id) { if (players == null || id == null) return null; foreach (var p in players) if (p.id != id) return p; return null; }
    }
    [Serializable] public class SessionInfo { public string room_id, player_id, token; }
    [Serializable] public class FireResult { public bool ok, applied; public string reason; public int damage, target_hp; public MatchState state; }
}
