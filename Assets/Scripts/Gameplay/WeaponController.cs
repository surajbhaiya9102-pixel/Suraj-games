using UnityEngine;

namespace ARFps
{
    /// <summary>Client-side weapon state (predicted for instant feedback; reconciled against the authoritative server state).</summary>
    public class WeaponController
    {
        public int Mag = 12, Ammo = 12, IntervalMs = 250, ReloadMs = 1800;
        public bool Reloading;
        float reloadEnd, lastFire = -10f;

        public void Configure(RoomInfo r) { Mag = r.mag_size; IntervalMs = r.fire_interval_ms; ReloadMs = r.reload_ms; }
        public void Reset() { Ammo = Mag; Reloading = false; lastFire = -10f; }
        public bool CanFire => !Reloading && Ammo > 0 && Time.unscaledTime - lastFire >= IntervalMs / 1000f;
        public bool CanReload => !Reloading && Ammo < Mag;
        public void Fired() { Ammo = Mathf.Max(0, Ammo - 1); lastFire = Time.unscaledTime; }
        public void BeginReload() { Reloading = true; reloadEnd = Time.unscaledTime + ReloadMs / 1000f + 0.15f; }
        public void Tick() { if (Reloading && Time.unscaledTime >= reloadEnd) { Reloading = false; Ammo = Mag; } }

        public void Sync(PlayerInfo me, bool shotsInFlight)
        {
            if (me == null || shotsInFlight) return;
            if (me.reloading && !Reloading) BeginReload();
            if (!Reloading) Ammo = me.ammo;
        }
    }
}
