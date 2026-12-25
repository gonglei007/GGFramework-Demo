#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Timer = System.Diagnostics.Stopwatch;

namespace GGFramework.Demo
{
    // Isolated from the normal startup, smoke and lifecycle flows.
    public sealed partial class PlayerPerformance : MonoBehaviour
    {
        const int Warmup = 16, Frames = 100, Count = 128, Cells = 24 * 16;
        const string Asset = "FrameworkShowcase/Shop/Crystal";
        static readonly string[] Cases = { "pool", "ui", "effects", "grid" };

        [Serializable]
        sealed class Block
        {
            public string scenario, variant, pixels;
            public int round, work, created, loads, dirty, liveAfterUnload, litPixels;
            public double prepareMs, loadCallMs, loadReadyMs;
            public double[] cpuMs = new double[Frames], intervalMs = new double[Frames];
            public long[] allocated = new long[Frames], draws = new long[Frames], frameGc = new long[Frames];
        }

        [Serializable]
        sealed class Report
        {
            public string revision, unity, cpu, gpu, driver, os, backend, startedUtc, finishedUtc;
            public long threadProbe, frameProbe;
            public int width, height, warmup = Warmup, frames = Frames, vSync, targetFps;
            public Transition[] transitions = new Transition[8];
            public Block[] blocks = new Block[Cases.Length * 8];
        }

        GameObject root, template;
        readonly GameObject[] slots = new GameObject[Count];
        readonly RawImage[] images = new RawImage[Count];
        Texture2D icon;
        Camera view;
        RenderTexture target;
        Mesh combined;
        Material material;
        ProfilerRecorder draws, frameGc;
        string output;
        bool optimized;

        static void Check(bool condition, string reason)
        {
            if (!condition) throw new InvalidOperationException(reason);
        }

        IEnumerator Start()
        {
            // The wrapper also catches nested coroutine exceptions and exits nonzero.
            var stack = new System.Collections.Generic.Stack<IEnumerator>();
            stack.Push(Measure());
            while (stack.Count > 0)
            {
                object next;
                try
                {
                    var step = stack.Peek();
                    if (!step.MoveNext()) { stack.Pop(); continue; }
                    next = step.Current;
                    if (next is IEnumerator nested) { stack.Push(nested); continue; }
                }
                catch (Exception error)
                {
                    Debug.LogException(error);
                    Application.Quit(1);
                    yield break;
                }
                yield return next;
            }
            Application.Quit(0);
        }

        IEnumerator Measure()
        {
            string[] args = Environment.GetCommandLineArgs();
            output = args[Array.IndexOf(args, "--performance-output") + 1];
            Directory.CreateDirectory(output);
            Check(Debug.isDebugBuild && SystemInfo.graphicsDeviceType == GraphicsDeviceType.Direct3D11,
                "A D3D11 development Player is required");
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            Debug.Log("Performance: D3D11 Player ready");
            // SplashScreen.isFinished can remain false when a hidden or batch Player skips the splash.
            double deadline = Time.realtimeSinceStartupAsDouble + 5;
            while (!Application.isBatchMode && !SplashScreen.isFinished &&
                   Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            for (int i = 0; i < 30; ++i) yield return null;
            var report = new Report {
                revision = Environment.GetEnvironmentVariable("GG_PERFORMANCE_REVISION"),
                unity = Application.unityVersion, os = SystemInfo.operatingSystem,
                cpu = SystemInfo.processorType, gpu = SystemInfo.graphicsDeviceName,
                driver = SystemInfo.graphicsDeviceVersion, backend = "Windows x64 Mono Development",
                width = Screen.width, height = Screen.height, vSync = QualitySettings.vSyncCount,
                targetFps = Application.targetFrameRate, startedUtc = DateTime.UtcNow.ToString("o")
            };
            draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            Check(draws.Valid, "Draw Calls Count missing");
            frameGc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            Check(frameGc.Valid, "Frame allocation counter missing");
            yield return null;
            long before = GC.GetAllocatedBytesForCurrentThread();
            byte[] probe = new byte[65536];
            report.threadProbe = GC.GetAllocatedBytesForCurrentThread() - before;
            yield return null;
            report.frameProbe = frameGc.LastValue;
            GC.KeepAlive(probe);
            Debug.Log($"Performance: allocation probes thread={report.threadProbe} frame={report.frameProbe}");
            int index = 0;
            foreach (string scenario in Cases)
            {
                for (int round = 0; round < 4; ++round)
                for (int side = 0; side < 2; ++side)
                {
                    optimized = (side ^ (round & 1)) != 0;
                    var block = new Block { scenario = scenario, variant = optimized ? "B" : "A", round = round };
                    report.blocks[index++] = block;
                    Debug.Log($"Performance: {scenario} {block.variant} round {round} begin");
                    yield return Sample(block);
                    Debug.Log($"Performance: {scenario} {block.variant} round {round} done, draws={block.draws[99]}");
                }
            }
            for (int i = 0; i < report.transitions.Length; ++i)
            {
                int round = i / 2;
                var row = new Transition { round = round, variant = ((i ^ round) & 1) == 0 ? "A" : "B" };
                report.transitions[i] = row;
                Debug.Log($"Performance: additive room {row.variant} round {round}");
                yield return TransitionRun(row);
            }
            draws.Dispose();
            frameGc.Dispose();
            report.finishedUtc = DateTime.UtcNow.ToString("o");
            File.WriteAllText(Path.Combine(output, "performance.json"), JsonUtility.ToJson(report));
        }

        IEnumerator Sample(Block b)
        {
            var scene = SceneManager.CreateScene("Perf_" + b.scenario + b.round + b.variant);
            root = new GameObject("Measured root");
            SceneManager.MoveGameObjectToScene(root, scene);
            Check(SceneManager.SetActiveScene(scene), "Cannot activate measurement scene");
            if (b.scenario == "effects")
            {
                var t = Timer.GetTimestamp();
                if (optimized)
                {
                    var request = Resources.LoadAsync<Texture2D>(Asset);
                    b.loadCallMs = Elapsed(t);
                    yield return request;
                    icon = (Texture2D)request.asset;
                }
                else
                {
                    icon = Resources.Load<Texture2D>(Asset);
                    b.loadCallMs = Elapsed(t);
                }
                b.loadReadyMs = Elapsed(t);
                Check(icon != null, "Crystal fixture missing");
            }
            long start = Timer.GetTimestamp();
            Prepare(b);
            b.prepareMs = Elapsed(start);
            for (int i = 0; i < Warmup; ++i) { Work(b, i); yield return null; }
            b.work = b.created = b.loads = b.dirty = 0;
            for (int i = 0; i < Frames; ++i)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                start = Timer.GetTimestamp();
                Work(b, i);
                b.cpuMs[i] = Elapsed(start);
                b.allocated[i] = GC.GetAllocatedBytesForCurrentThread() - before;
                yield return null;
                b.intervalMs[i] = Elapsed(start);
                b.draws[i] = draws.LastValue;
                b.frameGc[i] = frameGc.LastValue;
            }
            if (view != null) ReadGrid(b);
            if (b.scenario == "ui" || b.scenario == "effects")
                for (int i = 0; i < Count; ++i)
                    Check(b.scenario == "ui" ? images[i].color == Tint(i, Frames - 1) : images[i].texture == icon,
                        "Visible output changed");
            Check(SceneManager.SetActiveScene(gameObject.scene), "Cannot restore startup scene");
            yield return SceneManager.UnloadSceneAsync(scene);
            b.liveAfterUnload = root != null ? 1 : 0;
            for (int i = 0; i < Count; ++i)
                if (slots[i] != null || images[i] != null) ++b.liveAfterUnload;
            if (target != null) { target.Release(); Destroy(target); }
            if (combined != null) Destroy(combined);
            if (material != null) Destroy(material);
            if (icon != null) Resources.UnloadAsset(icon);
            yield return null;
            Check(!scene.isLoaded && b.liveAfterUnload == 0 && template == null && view == null &&
                target == null && material == null && combined == null && icon == null, "Owned objects survived teardown");
        }

        static double Elapsed(long start) => (Timer.GetTimestamp() - start) * 1000.0 / Timer.Frequency;
        static Color Tint(int index, int frame) =>
            ((frame + 8 - (index % 8)) / 8) % 2 == 0 ? Color.green : Color.yellow;

        void Prepare(Block b)
        {
            if (b.scenario == "pool")
            {
                template = new GameObject("Hit");
                template.SetActive(false);
                if (optimized) for (int i = 0; i < Count; ++i) slots[i] = Instantiate(template);
            }
            else if (b.scenario == "grid") PrepareGrid();
            else
            {
                var canvas = root.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                for (int i = 0; i < Count; ++i)
                {
                    var item = new GameObject("Slot", typeof(RectTransform), typeof(RawImage));
                    item.transform.SetParent(root.transform, false);
                    RawImage image = images[i] = item.GetComponent<RawImage>();
                    image.rectTransform.sizeDelta = new Vector2(28, 28);
                    image.rectTransform.anchoredPosition = new Vector2((i % 16 - 7.5f) * 32, (i / 16 - 3.5f) * 32);
                    image.color = Tint(i, -1);
                }
            }
        }

        void Work(Block b, int frame)
        {
            if (b.scenario == "grid")
            {
                view.Render();
                b.work += Cells;
                return;
            }
            for (int i = 0; i < Count; ++i)
            {
                if (b.scenario == "pool")
                {
                    if (!optimized) { slots[i] = Instantiate(template); ++b.created; }
                    var hit = slots[i];
                    hit.transform.localPosition = new Vector3(i, frame, 0);
                    hit.SetActive(true);
                    hit.SetActive(false);
                    if (!optimized) Destroy(hit);
                }
                else if (b.scenario == "ui")
                {
                    if (!optimized || frame % 8 == i % 8)
                    {
                        images[i].color = Tint(i, frame);
                        images[i].SetVerticesDirty();
                        ++b.dirty;
                    }
                }
                else
                {
                    Texture2D sprite = icon;
                    if (!optimized) { sprite = Resources.Load<Texture2D>(Asset); ++b.loads; }
                    images[i].texture = sprite;
                    images[i].rectTransform.localRotation = Quaternion.Euler(0, 0, frame + i);
                }
                ++b.work;
            }
            if (b.scenario != "pool") Canvas.ForceUpdateCanvases();
        }

        void PrepareGrid()
        {
            view = root.AddComponent<Camera>();
            view.enabled = false;
            view.orthographic = true;
            view.orthographicSize = 9;
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = Color.black;
            view.allowHDR = false;
            view.cullingMask = 1 << 28;
            target = new RenderTexture(640, 360, 24, RenderTextureFormat.ARGB32);
            view.targetTexture = target;
            var shader = Resources.Load<Shader>("PerformanceGrid");
            Check(shader != null && shader.isSupported, "Missing grid shader");
            material = new Material(shader);
            var primitive = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var mesh = primitive.GetComponent<MeshFilter>().sharedMesh;
            Destroy(primitive);
            var instances = new CombineInstance[Cells];
            for (int i = 0; i < Cells; ++i)
            {
                var point = new Vector3(i % 24 - 11.5f, i / 24 - 7.5f, 5);
                if (!optimized) Tile(mesh, point, 0.8f);
                else instances[i] = new CombineInstance {
                    mesh = mesh, transform = Matrix4x4.TRS(point, Quaternion.identity, Vector3.one * 0.8f)
                };
            }
            if (optimized)
            {
                combined = new Mesh();
                combined.CombineMeshes(instances, true, true);
                Tile(combined, Vector3.zero, 1f);
            }
        }

        void Tile(Mesh mesh, Vector3 point, float size)
        {
            var tile = new GameObject("Tile", typeof(MeshFilter), typeof(MeshRenderer));
            tile.layer = 28;
            tile.transform.position = point;
            tile.transform.localScale = Vector3.one * size;
            tile.GetComponent<MeshFilter>().sharedMesh = mesh;
            tile.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        void ReadGrid(Block b)
        {
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            var pixels = new Texture2D(640, 360, TextureFormat.RGBA32, false);
            pixels.ReadPixels(new Rect(0, 0, 640, 360), 0, 0);
            pixels.Apply();
            RenderTexture.active = previous;
            foreach (var color in pixels.GetPixels32()) if (color.b > 64) ++b.litPixels;
            b.pixels = Hash128.Compute(pixels.GetRawTextureData()).ToString();
            Destroy(pixels);
        }
    }
}
#endif
