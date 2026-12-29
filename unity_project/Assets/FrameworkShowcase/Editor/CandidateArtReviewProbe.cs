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
    // Inputs are controlled fixtures in the private workspace, never project assets.
    public static class CandidateArtReviewProbe
    {
        [Serializable] sealed class Request
        {
            public string stage, image, source, state, reviewer, approvedSource, approvedImage, approvedPixels;
            public bool includeNote;
        }

        [Serializable] sealed class Observation
        {
            public string stage, content, origin, reviewContent, reviewOrigin, state, result;
            public bool reviewer;
            public string guid = "", imported = "", live = "", pixels = "";
            public string[] entries = Array.Empty<string>();
        }

        [Serializable] sealed class Evidence
        {
            public string run, unity, folderGuid;
            public bool cleaned;
            public List<Observation> samples = new List<Observation>();
        }

        const string Name = "skill.bundle";
        static string root, work;
        static string Icon => root + "/Skill.png";
        static string Live => Path.Combine(work, Name);
        const ImportAssetOptions Sync = ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport;

        static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        static string Hash(byte[] bytes)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }

        static string Source(string text) => string.IsNullOrWhiteSpace(text) ? "" : Hash(Encoding.UTF8.GetBytes(text));
        static string Digest(string file) => File.Exists(file) ? Hash(File.ReadAllBytes(file)) : "";

        static string Review(Observation row)
        {
            if (row.origin == "") return "no-source";
            if (row.state != "approved") return "pending";
            if (!row.reviewer) return "no-reviewer";
            if (row.content != row.reviewContent) return "content-changed";
            if (row.origin != row.reviewOrigin) return "source-changed";
            return "admitted";
        }

        static bool Inspect(string file, Observation row)
        {
            var bundle = AssetBundle.LoadFromFile(file);
            Require(bundle, "Cannot open built bundle");
            try
            {
                string icon = Icon.ToLowerInvariant();
                row.entries = bundle.GetAllAssetNames().OrderBy(x => x, StringComparer.Ordinal).ToArray();
                var image = bundle.LoadAsset<Texture2D>(icon);
                Require(image && image.width == 8 && image.height == 8, "Wrong icon");
                row.pixels = Hash(image.GetPixels32().SelectMany(c => new[] { c.r, c.g, c.b, c.a }).ToArray());
                return row.entries.SequenceEqual(new[] { icon }) && bundle.GetAllScenePaths().Length == 0
                    && bundle.LoadAllAssets().Length == 1;
            }
            finally { bundle.Unload(true); }
        }

        static string Build(byte[] png, Request request, Observation row)
        {
            File.WriteAllBytes(Icon, png); // import the exact bytes reviewed above
            AssetDatabase.ImportAsset(Icon, Sync);
            var texture = (TextureImporter)AssetImporter.GetAtPath(Icon);
            texture.isReadable = true;
            texture.mipmapEnabled = false;
            texture.textureCompression = TextureImporterCompression.Uncompressed;
            texture.SaveAndReimport();
            var paths = new List<string> { Icon };
            if (request.includeNote)
            {
                // Deliberately contaminate a private build with a synthetic canary.
                string note = root + "/Review.txt";
                File.WriteAllText(note, "fixture-private-note");
                AssetDatabase.ImportAsset(note, Sync);
                paths.Add(note);
            }

            string output = Directory.CreateDirectory(Path.Combine(work, row.stage)).FullName;
            var plan = new AssetBundleBuild { assetBundleName = Name, assetNames = paths.ToArray() };
            var manifest = BuildPipeline.BuildAssetBundles(output, new[] { plan },
                BuildAssetBundleOptions.UncompressedAssetBundle | BuildAssetBundleOptions.StrictMode,
                BuildTarget.StandaloneWindows64);
            Require(manifest && manifest.GetAllAssetBundles().SequenceEqual(new[] { Name }) &&
                manifest.GetAllDependencies(Name).Length == 0, "Build or dependency error");
            string file = Path.Combine(output, Name);
            if (!Inspect(file, row) || row.pixels != request.approvedPixels) return "blocked";
            File.Copy(file, Live + ".next");
            if (File.Exists(Live)) File.Replace(Live + ".next", Live, null);
            else File.Move(Live + ".next", Live);
            return "published";
        }

        static void Observe(Evidence report, Request request, bool reopen)
        {
            string path = Path.Combine(work, request.image);
            var png = File.ReadAllBytes(path);
            var row = new Observation
            {
                stage = request.stage, content = Hash(png), origin = Source(request.source),
                reviewContent = request.approvedImage, reviewOrigin = Source(request.approvedSource),
                reviewer = !string.IsNullOrWhiteSpace(request.reviewer), state = request.state
            };
            row.result = Review(row);
            if (reopen)
            {
                Require(row.result == "admitted" && Inspect(Live, row) && row.pixels == request.approvedPixels, "Reopen failed");
                row.result = "reopened";
            }
            else if (row.result == "admitted")
                row.result = Build(png, request, row);

            row.imported = Digest(Icon);
            row.guid = AssetDatabase.AssetPathToGUID(Icon, AssetPathToGUIDOptions.OnlyExistingAssets);
            row.live = Digest(Live);
            report.samples.Add(row);
        }

        public static void Run()
        {
            string run = Environment.GetEnvironmentVariable("GG_CANDIDATE_RUN");
            work = Environment.GetEnvironmentVariable("GG_CANDIDATE_WORK");
            Require(Application.isBatchMode && Guid.TryParseExact(run, "N", out _) &&
                Directory.Exists(work), "Use candidate_probe.py");
            string phase = Environment.GetEnvironmentVariable("GG_CANDIDATE_PHASE");
            root = "Assets/CandidateProbe_" + run;
            string trace = Path.Combine(work, "trace.json");
            Evidence report;
            if (phase == "produce")
            {
                Require(!File.Exists(trace) && !Directory.Exists(root) && !File.Exists(root + ".meta"), "Occupied");
                report = new Evidence { run = run, unity = Application.unityVersion,
                    folderGuid = AssetDatabase.CreateFolder("Assets", "CandidateProbe_" + run) };
                Require(AssetDatabase.GUIDToAssetPath(report.folderGuid) == root, "Folder identity");
            }
            else
            {
                report = JsonUtility.FromJson<Evidence>(File.ReadAllText(trace));
                Require(phase == "verify" && report.run == run && report.unity == Application.unityVersion &&
                    !string.IsNullOrEmpty(report.folderGuid) && AssetDatabase.GUIDToAssetPath(report.folderGuid) == root,
                    "Wrong workspace");
            }
            foreach (var line in File.ReadAllLines(Path.Combine(work, phase + ".jsonl")))
            {
                var request = JsonUtility.FromJson<Request>(line);
                Require((request.image == "a.png" || request.image == "b.png") &&
                    System.Text.RegularExpressions.Regex.IsMatch(request.stage, "^[a-z]+$"), "Invalid fixture");
                Observe(report, request, phase == "verify");
            }
            if (phase == "verify")
            {
                report.cleaned = AssetDatabase.DeleteAsset(root) && !Directory.Exists(root) && !File.Exists(root + ".meta");
                Require(report.cleaned, "Temporary assets remain");
            }
            File.WriteAllText(trace, JsonUtility.ToJson(report, true));
        }
    }
}
