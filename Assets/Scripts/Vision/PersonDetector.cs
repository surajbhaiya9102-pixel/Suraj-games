using System;
using System.Collections.Generic;
using Unity.Sentis;
using UnityEngine;

namespace ARFps
{
    public struct Detection { public Rect Box; public float Score; }   // Box: normalized image coords, origin top-left

    /// <summary>On-device person detector: YOLOv8n (COCO class 0 "person") ONNX via Unity Sentis. No faces, no identity.</summary>
    public class PersonDetector : IDisposable
    {
        public const int Size = 320;   // must match: yolo export ... imgsz=320
        public bool Ready { get; private set; } public string Error { get; private set; }
        Worker worker;

        public PersonDetector()
        {
            try
            {
                var asset = Resources.Load<ModelAsset>("person_detector");
                if (asset == null) { Error = "person_detector.onnx missing from Assets/Resources"; return; }
                var model = ModelLoader.Load(asset);
                try { worker = new Worker(model, BackendType.GPUCompute); }
                catch { worker = new Worker(model, BackendType.CPU); }
                Ready = true;
            }
            catch (Exception e) { Error = e.Message; Debug.LogError(e); }
        }

        public List<Detection> Detect(Texture tex, float threshold = 0.45f)
        {
            var result = new List<Detection>();
            if (!Ready) return result;
            using (var input = TextureConverter.ToTensor(tex, Size, Size, 3))
            {
                worker.Schedule(input);
                var o = worker.PeekOutput() as Tensor<float>;
                if (o == null) return result;
                var sh = o.shape;
                bool chanFirst = sh[1] < sh[2];                 // [1, 84, N] (usual) or [1, N, 84]
                int C = chanFirst ? sh[1] : sh[2], N = chanFirst ? sh[2] : sh[1];
                var d = o.DownloadToArray();
                var cand = new List<Detection>();
                for (int i = 0; i < N; i++)
                {
                    float s = chanFirst ? d[4 * N + i] : d[i * C + 4];          // class 0 = person
                    if (s < threshold) continue;
                    float cx = chanFirst ? d[i] : d[i * C], cy = chanFirst ? d[N + i] : d[i * C + 1];
                    float w = chanFirst ? d[2 * N + i] : d[i * C + 2], h = chanFirst ? d[3 * N + i] : d[i * C + 3];
                    float x0 = Mathf.Clamp01((cx - w / 2) / Size), y0 = Mathf.Clamp01((cy - h / 2) / Size);
                    float x1 = Mathf.Clamp01((cx + w / 2) / Size), y1 = Mathf.Clamp01((cy + h / 2) / Size);
                    if (x1 - x0 < 0.05f || y1 - y0 < 0.12f) continue;
                    cand.Add(new Detection { Box = Rect.MinMaxRect(x0, y0, x1, y1), Score = s });
                }
                cand.Sort((a, b) => b.Score.CompareTo(a.Score));
                foreach (var c in cand)
                {
                    bool keep = true;
                    foreach (var k in result) if (IoU(c.Box, k.Box) > 0.5f) { keep = false; break; }
                    if (keep) result.Add(c);
                    if (result.Count >= 6) break;
                }
            }
            return result;
        }

        public static float IoU(Rect a, Rect b)
        {
            float x0 = Mathf.Max(a.xMin, b.xMin), y0 = Mathf.Max(a.yMin, b.yMin), x1 = Mathf.Min(a.xMax, b.xMax), y1 = Mathf.Min(a.yMax, b.yMax);
            float inter = Mathf.Max(0, x1 - x0) * Mathf.Max(0, y1 - y0);
            float u = a.width * a.height + b.width * b.height - inter;
            return u <= 0 ? 0 : inter / u;
        }

        public void Dispose() { worker?.Dispose(); worker = null; Ready = false; }
    }
}
