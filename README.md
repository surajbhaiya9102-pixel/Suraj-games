# AR Arena FPS: two-player live-camera AR shooter (Unity 6 / Android)

Two consenting players stand in the same place. Each phone's rear camera is the game world; the other
registered player is the only target. All shooting is virtual.

## What is implemented
- **Camera**: ARCore camera via AR Foundation, permission flow, ARCore install check, pause/resume handling, full-screen.
- **Vision**: YOLOv8n person detector on-device (Unity Sentis), IoU tracker with motion prediction, stable per-session track IDs.
- **Registration**: during the lobby both players tap CONSENT, then each aims at the other and taps LOCK OPPONENT.
  Identity = coarse clothing-colour histogram of the torso, kept only in memory. No face recognition, no biometrics,
  nothing uploaded. Unlocked people never get a box, health bar or damage.
- **Backend (Supabase)**: rooms, 2 players, consent/ready, authoritative HP/ammo/fire-rate, hit validation, reload,
  disconnect detection (opponent auto-forfeits after 45 s), rematch, reconnect (session saved on device).
- **Weapon/HUD**: procedural 3D pistol + hands, sway (gyro), recoil, muzzle flash, reload animation, synthesized sounds,
  crosshair, hit marker, floating damage numbers, health bars over the tracked opponent, damage vignette, elimination FX,
  victory/defeat screen, settings (volume, sway, recoil, FPS cap, detection rate, backend credentials).
- **Safety**: pulsing GAME ACTIVE indicator, consent gate, server rejects hits on non-consenting players.

## Phone-only build path (no PC)
1. **Supabase**: create a free project, open SQL Editor, paste `backend/supabase_schema.sql`, Run.
   Copy Project URL and the `anon` key (Settings > API).
2. **GitHub**: create a repo, upload this folder (GitHub web/app). Settings > Secrets > Actions, add:
   `SUPABASE_URL`, `SUPABASE_ANON_KEY`, `UNITY_LICENSE`, `UNITY_EMAIL`, `UNITY_PASSWORD`
   (Unity Personal license activation: https://game.ci/docs/github/activation).
3. Actions > "Build Android APK" > Run workflow. Download the `ARArenaFPS-apk` artifact, install on both phones
   (ARCore-supported Android 8+ devices; landscape).
4. Play: Player A: CREATE ROOM. Player B: enter the room ID (or SCAN QR). Both: CONSENT > LOCK OPPONENT > READY.
   If credentials were not baked in by CI, enter them in SETTINGS on each phone.

## Required externals
Supabase project; Unity license for CI; GitHub account; two ARCore-capable phones. The CI downloads YOLOv8n
(Ultralytics, **AGPL-3.0**: fine for private testing, review before distributing) and ZXing.Net for QR.

## Tuning
Server rules (damage 50, magazine 12, fire interval 250 ms, reload 1800 ms, HP 300) are columns on `rooms`:
`update rooms set damage = 25 where id = 'ABC123';`

## Known limits
- Not compiled or run by the author of this package; see the checklist in the chat reply.
- Clothing-colour matching can confuse two similarly dressed people and is lighting sensitive.
- The server cannot see camera frames, so hit claims come from the shooter's phone. It validates plausibility
  (ammo, rate, replay, confidence, track stability, identity score, consent) but a modified client could lie.
- Art is procedural primitives; swap in real models/audio for a polished look.
