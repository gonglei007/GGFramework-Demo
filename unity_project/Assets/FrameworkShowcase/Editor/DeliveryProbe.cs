using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace GGFramework.Demo.Editor
{
    // Batch-only fixture. Only assets inside the freshly created folder are deliverables.
    public static class DeliveryProbe
    {
        [Serializable] sealed class Stamp
        {
            public string name, guid, source, meta;
        }

        [Serializable] sealed class Sample
        {
            public string stage, changed, missing, verdict, live, pixel;
            public string[] paths, slots, fingerprints;
            public int[] versions;
        }

        [Serializable] sealed class Report
        {
            public string run, unity, folderGuid;
            public List<Stamp> stamps = new List<Stamp>();
            public List<Sample> samples = new List<Sample>();
            public bool cleaned;
        }

        static Report report;
        static string manifest;
        static readonly string[] Items = { "A", "B", "C" };
        static readonly string[] Files = { "A.prefab", "B.prefab", "C.prefab", "A.mat", "B.mat", "C.mat",
                                           "Shared.png", "Solo.png", "Draft.png" };
        static string Root => "Assets/DeliveryProbe_" + report.run;
        static string At(string name) => Root + "/" + name;
        const ImportAssetOptions Sync = ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate;

        static void Check(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        static string Digest(byte[] input)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "").ToLowerInvariant();
        }

        static Texture2D WriteImage(string name, Color color)
        {
            var texture = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            try
            {
                texture.SetPixels(Enumerable.Repeat(color, 16).ToArray());
                texture.Apply();
                File.WriteAllBytes(At(name), texture.EncodeToPNG());
            }
            finally { UnityEngine.Object.DestroyImmediate(texture); }
            AssetDatabase.ImportAsset(At(name), Sync);
            var importer = (TextureImporter)AssetImporter.GetAtPath(At(name));
            importer.isReadable = true;
            importer.mipmapEnabled = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(At(name));
        }

        static void Setup()
        {
            Check(!Directory.Exists(Root) && !File.Exists(Root + ".meta") && !File.Exists(manifest), "Existing fixture");
            report.folderGuid = AssetDatabase.CreateFolder("Assets", Path.GetFileName(Root));
            Check(AssetDatabase.GUIDToAssetPath(report.folderGuid) == Root, "Unexpected folder");
            WriteImage("Draft.png", Color.black);
            var solo = WriteImage("Solo.png", Color.blue);
            var shared = WriteImage("Shared.png", Color.red);
            foreach (var id in Items)
            {
                var mat = new Material(Shader.Find("UI/Default")) { mainTexture = id == "C" ? solo : shared };
                AssetDatabase.CreateAsset(mat, At(id + ".mat"));
                var go = new GameObject(id, typeof(MeshRenderer));
                try
                {
                    go.GetComponent<MeshRenderer>().sharedMaterial = mat;
                    Check(PrefabUtility.SaveAsPrefabAsset(go, At(id + ".prefab")) != null, "Missing prefab");
                }
                finally { UnityEngine.Object.DestroyImmediate(go); }
            }
            AssetDatabase.SaveAssets();
        }

        static int Capture(string name)
        {
            var path = At(name);
            string guid = AssetDatabase.AssetPathToGUID(path);
            string source = Digest(File.ReadAllBytes(path));
            string meta = Digest(File.ReadAllBytes(path + ".meta"));
            int i = report.stamps.FindIndex(x => x.name == name && x.guid == guid && x.source == source && x.meta == meta);
            if (i >= 0) return i;
            report.stamps.Add(new Stamp { name = name, guid = guid, source = source, meta = meta });
            return report.stamps.Count - 1;
        }

        static void Observe(string stage, bool approve = false, bool omitShared = false)
        {
            var previous = report.samples.LastOrDefault();
            var row = new Sample { stage = stage, paths = new string[3], slots = new string[3],
                                   fingerprints = new string[3], changed = "" };
            var offered = new HashSet<string>(Files);
            if (omitShared) offered.Remove("Shared.png");
            var missing = new SortedSet<string>(StringComparer.Ordinal);
            bool valid = true;
            foreach (string id in Items) AssetDatabase.ImportAsset(At(id + ".prefab"), Sync);
            row.versions = Files.Select(Capture).ToArray();
            for (int i = 0; i < Items.Length; i++)
            {
                string id = Items[i], prefab = At(id + ".prefab");
                var deps = AssetDatabase.GetDependencies(prefab, true)
                    .Where(p => p.StartsWith(Root + "/", StringComparison.Ordinal))
                    .Select(p => p.Substring(Root.Length + 1)).OrderBy(p => p, StringComparer.Ordinal).ToArray();
                row.paths[i] = string.Join(",", deps);
                missing.UnionWith(deps.Where(name => !offered.Contains(name)));
                var mat = AssetDatabase.LoadAssetAtPath<GameObject>(prefab).GetComponent<MeshRenderer>().sharedMaterial;
                string texture = id == "C" ? "Solo.png" : "Shared.png";
                row.slots[i] = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(mat.mainTexture));
                valid &= AssetDatabase.GetAssetPath(mat) == At(id + ".mat") &&
                         AssetDatabase.GetAssetPath(mat.mainTexture) == At(texture) &&
                         deps.SequenceEqual(new[] { id + ".mat", id + ".prefab", texture });
                var lines = deps.Select(name => {
                    var x = report.stamps[row.versions[Array.IndexOf(Files, name)]];
                    return string.Join("|", x.name, x.guid, x.source, x.meta);
                });
                row.fingerprints[i] = Digest(Encoding.UTF8.GetBytes(string.Join("\n", lines)));
                if (previous == null || row.fingerprints[i] != previous.fingerprints[i]) row.changed += id;
            }
            row.pixel = ColorUtility.ToHtmlStringRGBA(AssetDatabase.LoadAssetAtPath<Texture2D>(At("Shared.png")).GetPixel(0, 0));
            row.missing = string.Join(",", missing);
            row.verdict = !valid ? "binding" : missing.Count > 0 ? "missing" : approve ? "accepted" : "review";
            if (row.verdict == "accepted")
            {
                File.WriteAllBytes(manifest + ".tmp", Encoding.UTF8.GetBytes(string.Join("\n", row.fingerprints)));
                if (File.Exists(manifest)) File.Replace(manifest + ".tmp", manifest, null);
                else File.Move(manifest + ".tmp", manifest);
            }
            row.live = Digest(File.ReadAllBytes(manifest));
            report.samples.Add(row);
        }

        static void Edit(string name, Action<Material> update)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(At(name));
            update(mat);
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
        }

        public static void Run()
        {
            string run = Environment.GetEnvironmentVariable("GG_DELIVERY_RUN");
            string file = Environment.GetEnvironmentVariable("GG_DELIVERY_PATH");
            Check(Application.isBatchMode && Guid.TryParseExact(run, "N", out _) &&
                  !string.IsNullOrEmpty(file), "Use tools/ci/delivery_probe.py");
            manifest = file + ".accepted";
            if (Environment.GetEnvironmentVariable("GG_DELIVERY_PHASE") == "produce")
            {
                Check(!File.Exists(file), "Existing trace");
                report = new Report { run = run, unity = Application.unityVersion };
                Setup();
                Observe("baseline", true);
                WriteImage("Draft.png", Color.white);
                Observe("outside");
                Edit("A.mat", mat => mat.color = Color.yellow);
                Observe("private");
                WriteImage("Shared.png", Color.green);
                Observe("shared");
                var importer = (TextureImporter)AssetImporter.GetAtPath(At("Shared.png"));
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.SaveAndReimport();
                Observe("settings");
                Observe("omitted", true, true);
                Edit("B.mat", mat => mat.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(At("Solo.png")));
                Observe("misbound", true);
                Edit("B.mat", mat => mat.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(At("Shared.png")));
                Observe("fixed", true);
            }
            else
            {
                report = JsonUtility.FromJson<Report>(File.ReadAllText(file));
                Check(Environment.GetEnvironmentVariable("GG_DELIVERY_PHASE") == "verify" &&
                      report.run == run && report.unity == Application.unityVersion && report.samples.Count == 8 &&
                      !string.IsNullOrEmpty(report.folderGuid) && AssetDatabase.AssetPathToGUID(Root) == report.folderGuid,
                      "Wrong fixture");
                Observe("reopened");
                report.cleaned = AssetDatabase.DeleteAsset(Root) && !Directory.Exists(Root) && !File.Exists(Root + ".meta");
                Check(report.cleaned, "Cleanup failed");
            }
            File.WriteAllText(file, JsonUtility.ToJson(report, true));
        }
    }
}
