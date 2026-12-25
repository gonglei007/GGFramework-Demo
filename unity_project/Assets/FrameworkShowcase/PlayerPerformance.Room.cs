#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;
using Timer = System.Diagnostics.Stopwatch;

namespace GGFramework.Demo
{
    public sealed partial class PlayerPerformance
    {
        [Serializable]
        sealed class Transition
        {
            public int round, objects, quads, litPixels, textureAfterExit, liveAfterCleanup;
            public string variant, pixels;
            public double loadMs, readyMs, unloadMs;
            public long uploadBytes, textureBytes, retainedBytes;
            public double[] sliceMs, renderMs = new double[Frames];
            public long[] draws = new long[Frames];
        }

        // Keep the three comparisons separate. Only load + spawn belong to readyMs.
        IEnumerator TransitionRun(Transition row)
        {
            const string name = "PerformanceRoom";
            bool split = row.variant == "B";
            int initialCount = SceneManager.sceneCount;
            Check(!SceneManager.GetSceneByName(name).isLoaded, "Room already active");
            long start = Timer.GetTimestamp();
            yield return SceneManager.LoadSceneAsync(name, LoadSceneMode.Additive);
            row.loadMs = Elapsed(start);
            var room = SceneManager.GetSceneByName(name);
            Check(room.isLoaded && room.rootCount == 1 && SceneManager.SetActiveScene(room), "Room missing");
            root = room.GetRootGameObjects()[0];
            Check(root.name == name, "Wrong fixture");
            var children = new GameObject[512];
            row.sliceMs = new double[split ? 8 : 1];
            for (int i = 0; i < row.sliceMs.Length; ++i)
            {
                if (i != 0) yield return null;
                long tick = Timer.GetTimestamp();
                for (int j = 0; j < children.Length / row.sliceMs.Length; ++j)
                {
                    var item = new GameObject("Spawn");
                    item.transform.SetParent(root.transform, false);
                    item.transform.localPosition = new Vector3(row.objects, 0, 0);
                    children[row.objects++] = item;
                }
                row.sliceMs[i] = Elapsed(tick);
            }
            row.readyMs = Elapsed(start);
            Check(root.transform.childCount == children.Length, "Spawn mismatch");

            // A generated, non-readable texture with a single owner outside the additive scene.
            icon = new Texture2D(1024, 1024, TextureFormat.RGBA32, false, true);
            var white = new Color32[1024 * 1024];
            Array.Fill(white, new Color32(255, 255, 255, 255));
            icon.SetPixels32(white);
            icon.Apply(false, true);
            row.uploadBytes = Profiler.GetRuntimeMemorySizeLong(icon);
            PrepareLayers(row, split ? 1 : 4);
            for (int i = 0; i < Warmup; ++i) { view.Render(); yield return null; }
            for (int i = 0; i < Frames; ++i)
            {
                long tick = Timer.GetTimestamp();
                view.Render();
                row.renderMs[i] = Elapsed(tick);
                yield return null;
                row.draws[i] = draws.LastValue;
            }
            ReadLayers(row);
            // Apply may still include transient upload allocations. Sample again after rendering.
            row.textureBytes = Profiler.GetRuntimeMemorySizeLong(icon);

            Check(SceneManager.SetActiveScene(gameObject.scene), "Cannot restore scene");
            start = Timer.GetTimestamp();
            yield return SceneManager.UnloadSceneAsync(room);
            row.unloadMs = Elapsed(start);
            target.Release();
            Destroy(target);
            Destroy(material);
            if (split) Destroy(icon);
            yield return null;
            row.textureAfterExit = icon != null ? 1 : 0;
            row.retainedBytes = icon != null ? Profiler.GetRuntimeMemorySizeLong(icon) : 0;
            if (icon != null) Destroy(icon);
            yield return null;
            foreach (var child in children) if (child != null) ++row.liveAfterCleanup;
            foreach (var owned in new UnityEngine.Object[] { root, view, target, material, icon })
                if (owned != null) ++row.liveAfterCleanup;
            Check(!room.isLoaded && SceneManager.sceneCount == initialCount && row.liveAfterCleanup == 0,
                "Transition leaked scene or owned object");
        }

        void PrepareLayers(Transition row, int layers)
        {
            view = root.AddComponent<Camera>();
            view.enabled = false;
            view.orthographic = true;
            view.orthographicSize = 9;
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = Color.black;
            view.allowHDR = false;
            view.allowMSAA = false;
            view.cullingMask = 1 << 28;
            target = new RenderTexture(640, 360, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            view.targetTexture = target;
            var shader = Resources.Load<Shader>("PerformanceLayers");
            Check(shader != null && shader.isSupported, "Missing layer shader");
            material = new Material(shader) { mainTexture = icon };
            material.SetFloat("_Gain", 128f / (255 * layers));
            var primitive = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var mesh = primitive.GetComponent<MeshFilter>().sharedMesh;
            Destroy(primitive);
            for (int i = 0; i < 128; ++i)
            for (int j = 0; j < layers; ++j)
            {
                Tile(mesh, new Vector3(i % 16 * 2 - 15, i / 16 * 2 - 7, 5), 1.6f);
                ++row.quads;
            }
        }

        void ReadLayers(Transition row)
        {
            var previous = RenderTexture.active;
            var image = new Texture2D(640, 360, TextureFormat.RGBA32, false, true);
            try
            {
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, 640, 360), 0, 0);
                foreach (var color in image.GetPixels32())
                {
                    Check(color.r == 0 && color.g == 0 && (color.b == 0 || color.b == 128), "Layer intensity");
                    if (color.b != 0) ++row.litPixels;
                }
                row.pixels = Hash128.Compute(image.GetRawTextureData()).ToString();
            }
            finally
            {
                RenderTexture.active = previous;
                Destroy(image);
            }
        }
    }
}
#endif
