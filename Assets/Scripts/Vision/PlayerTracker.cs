using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;

namespace ARFps
{
    public class Track
    {
        public int Id; public Rect Box; public Vector2 Vel; public float Conf, Born, LastSeen, SigScore; public float[] Sig;
    }

    /// <summary>
    /// Multi-person tracker (IoU association + motion prediction) plus session-only "registered opponent" matching.
    /// Identity is a coarse clothing-colour histogram of the torso captured when the opponent is locked during
    /// the consented lobby calibration. It is NOT face recognition / biometrics, lives only in memory, is never
    /// uploaded, and is discarded when the match ends or consent is withdrawn.
    /// </summary>
    public class PlayerTracker
    {
        public readonly List<Track> Tracks = new List<Track>();
        public int OpponentId = -1; public float LastDetectionTime;
        int nextId = 1; float[] reference; float opponentSince, lowSigSince = -1, lastUpdate;

        public bool HasReference => reference != null;
        public Track Opponent => OpponentId < 0 ? null : Tracks.Find(t => t.Id == OpponentId);
        public bool IsFresh(float now, float maxAge = 0.4f) => now - LastDetectionTime <= maxAge;
        public float TrackedSeconds(Track t, float now) => now - Mathf.Max(t.Born, opponentSince);

        public void ClearLock() { reference = null; OpponentId = -1; Tracks.Clear(); lowSigSince = -1; }

        public Rect Predict(Track t, float now)
        {
            float dt = Mathf.Clamp(now - LastDetectionTime, 0f, 0.3f);
            var b = t.Box; b.position += t.Vel * dt; return b;
        }

        public void Update(List<Detection> dets, Texture2D img, float now)
        {
            float dt = Mathf.Max(0.001f, now - lastUpdate); lastUpdate = now; LastDetectionTime = now;
            var prev = new Dictionary<Track, Vector2>();
            foreach (var t in Tracks) { prev[t] = t.Box.center; var b = t.Box; b.position += t.Vel * dt; t.Box = b; }

            // greedy IoU association
            var pairs = new List<(float iou, Track t, int d)>();
            foreach (var t in Tracks)
                for (int i = 0; i < dets.Count; i++)
                {
                    float iou = PersonDetector.IoU(t.Box, dets[i].Box);
                    if (iou >= 0.2f) pairs.Add((iou, t, i));
                }
            pairs.Sort((a, b) => b.iou.CompareTo(a.iou));
            var usedT = new HashSet<Track>(); var usedD = new HashSet<int>();
            foreach (var p in pairs)
            {
                if (usedT.Contains(p.t) || usedD.Contains(p.d)) continue;
                usedT.Add(p.t); usedD.Add(p.d);
                var det = dets[p.d];
                var nv = (det.Box.center - prev[p.t]) / dt;
                p.t.Vel = Vector2.Lerp(p.t.Vel, nv, 0.5f);
                var nb = det.Box; nb.position = Vector2.Lerp(p.t.Box.position, det.Box.position, 0.7f); nb.size = Vector2.Lerp(p.t.Box.size, det.Box.size, 0.5f);
                p.t.Box = nb; p.t.Conf = det.Score; p.t.LastSeen = now;
            }
            for (int i = 0; i < dets.Count; i++)
                if (!usedD.Contains(i)) Tracks.Add(new Track { Id = nextId++, Box = dets[i].Box, Conf = dets[i].Score, Born = now, LastSeen = now, SigScore = 0 });

            // drop stale tracks
            for (int i = Tracks.Count - 1; i >= 0; i--)
            {
                var t = Tracks[i]; float age = now - t.LastSeen;
                if (age > 0) t.Vel *= 0.9f;
                if (age > (t.Id == OpponentId ? 1.5f : 0.6f)) { if (t.Id == OpponentId) OpponentId = -1; Tracks.RemoveAt(i); }
            }

            // appearance signature for visible tracks
            var raw = img.GetRawTextureData<Color32>();
            foreach (var t in Tracks)
            {
                if (t.LastSeen != now) continue;
                t.Sig = Signature(raw, img.width, img.height, t.Box);
                if (reference != null && t.Sig != null) t.SigScore = Mathf.Lerp(t.SigScore, Similarity(t.Sig, reference), 0.5f);
            }

            if (reference != null)
            {
                var opp = Opponent;
                if (opp == null)   // re-acquire after occlusion by appearance only
                {
                    Track best = null;
                    foreach (var t in Tracks) if (t.LastSeen == now && t.SigScore >= 0.75f && (best == null || t.SigScore > best.SigScore)) best = t;
                    if (best != null) { OpponentId = best.Id; opponentSince = now; lowSigSince = -1; }
                }
                else if (opp.SigScore < 0.35f)
                {
                    if (lowSigSince < 0) lowSigSince = now; else if (now - lowSigSince > 1f) { OpponentId = -1; lowSigSince = -1; }
                }
                else lowSigSince = -1;
            }
        }

        /// <summary>Calibration: bind the person nearest to 'p' (normalized image coords) as the registered opponent.</summary>
        public bool LockOpponentNearest(Vector2 p, float now)
        {
            Track best = null; float bd = 0.4f;
            foreach (var t in Tracks)
            {
                if (t.Sig == null || t.LastSeen != LastDetectionTime) continue;
                float d = t.Box.Contains(p) ? 0f : Vector2.Distance(t.Box.center, p);
                if (d < bd) { bd = d; best = t; }
            }
            if (best == null) return false;
            reference = (float[])best.Sig.Clone(); OpponentId = best.Id; opponentSince = now; best.SigScore = 1f; lowSigSince = -1;
            return true;
        }

        public Track NearestCandidate(Vector2 p)
        {
            Track best = null; float bd = 0.4f;
            foreach (var t in Tracks)
            {
                if (t.LastSeen != LastDetectionTime) continue;
                float d = t.Box.Contains(p) ? 0f : Vector2.Distance(t.Box.center, p);
                if (d < bd) { bd = d; best = t; }
            }
            return best;
        }

        static float[] Signature(NativeArray<Color32> raw, int W, int H, Rect b)
        {
            int x0 = Mathf.Clamp((int)((b.x + b.width * 0.25f) * W), 0, W - 1), x1 = Mathf.Clamp((int)((b.x + b.width * 0.75f) * W), 0, W - 1);
            int y0 = Mathf.Clamp((int)((b.y + b.height * 0.20f) * H), 0, H - 1), y1 = Mathf.Clamp((int)((b.y + b.height * 0.55f) * H), 0, H - 1);
            if (x1 <= x0 || y1 <= y0) return null;
            var h = new float[64]; float n = 0;
            for (int y = y0; y <= y1; y++)
            {
                int row = (H - 1 - y) * W;            // texture row 0 is the bottom of the image
                for (int x = x0; x <= x1; x++) { var c = raw[row + x]; h[(c.r >> 6) * 16 + (c.g >> 6) * 4 + (c.b >> 6)]++; n++; }
            }
            if (n <= 0) return null;
            for (int i = 0; i < 64; i++) h[i] /= n;
            return h;
        }

        static float Similarity(float[] a, float[] b) { float s = 0; for (int i = 0; i < 64; i++) s += Mathf.Sqrt(a[i] * b[i]); return s; }   // Bhattacharyya
    }
}
