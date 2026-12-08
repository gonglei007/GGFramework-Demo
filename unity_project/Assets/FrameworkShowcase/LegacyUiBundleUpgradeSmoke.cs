using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Loxodon.Framework.Bundles;
using UnityEngine;
using Path = System.IO.Path;

namespace GGFramework.Demo
{
    /// <summary>Exercises installed legacy UI bundles against isolated, real baseline cache data.</summary>
    public sealed class LegacyUiBundleUpgradeSmoke : MonoBehaviour
    {
        private static readonly string[] MigratedPrefabs =
        {
            "Framework/Prefab/Framework/UIDialog.prefab",
            "Framework/Prefab/Framework/UILoading.prefab",
            "Framework/Prefab/Framework/UIWaiting.prefab",
            "Game/Prefab/Home/HomePage.prefab",
            "Game/Prefab/InGame/GamePage.prefab",
            "Game/Prefab/InGame/ResultWindow.prefab",
            "Game/Prefab/Lobby/HelpWindow.prefab",
            "Game/Prefab/Lobby/LobbyPage.prefab",
            "Game/Prefab/Lobby/ShopPage/ShopPage.prefab"
        };

        [Serializable] private sealed class Digest
        {
            public string path;
            public string sha256;
        }

        [Serializable] private sealed class Release
        {
            public string bundleRoot;
            public string version;
            public Digest[] files;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartSmoke()
        {
            string[] args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, "--legacy-ui-upgrade") < 0) return;
            var host = new GameObject("Legacy UI Bundle upgrade smoke");
            Application.runInBackground = true;
            host.AddComponent<LegacyUiBundleUpgradeSmoke>().StartCoroutine(Run(args));
        }

        private static IEnumerator Run(string[] args)
        {
            string baseline = RequireArgument(args, "--legacy-ui-old");
            string output = RequireArgument(args, "--showcase-output");
            Directory.CreateDirectory(output);
            var checks = new List<string>();
            bool passed = false;
            string report = "";
            yield return ShowcaseSmoke.RunExercise(Verify(baseline, output, checks), checks, (success, text) =>
            {
                passed = success;
                report = text;
            });
            File.WriteAllText(Path.Combine(output, "legacy-ui-upgrade-results.txt"), (passed ? "SUCCESS\n" : "FAILURE\n") + report);
            Application.Quit(passed ? 0 : 1);
        }

        private static IEnumerator Verify(string oldRelease, string output, List<string> checks)
        {
            string installed = Application.streamingAssetsPath;
            var old = ReadRelease(oldRelease);
            var current = ReadRelease(installed);
            ShowcaseSmoke.Check(old.bundleRoot == "bundles" && old.version == "1.0.0" &&
                current.bundleRoot == "bundles/ugui_v1" && current.version == "1.1.0" &&
                current.bundleRoot == BundleSetting.BundleRoot,
                "Legacy cache and installed release use different Bundle namespaces", checks);

            string sandbox = Path.Combine(output, "legacy-cache-" + Guid.NewGuid().ToString("N"));
            string installedManifest = Path.Combine(installed, current.bundleRoot, BundleSetting.ManifestFilename);
            Directory.CreateDirectory(sandbox);
            string cold = Path.Combine(sandbox, "cold");
            string warm = Path.Combine(sandbox, "warm");

            ShowcaseSmoke.Check(ResourceSystem.SelectBundleManifest(cold, installed) == installedManifest,
                "Empty cache selects the bundled upgrade manifest", checks);
            yield return LoadUi(ResourceSystem.SelectBundleManifest(cold, installed), "Cold cache", checks);

            CopyRelease(oldRelease, warm, old);
            ShowcaseSmoke.Check(ResourceSystem.SelectBundleManifest(warm, installed) == installedManifest,
                "Real old cache selects the bundled upgrade instead of the old manifest", checks);
            yield return LoadUi(ResourceSystem.SelectBundleManifest(warm, installed), "Old cache upgrade", checks);
            ShowcaseSmoke.Check(Matches(warm, old), "Old cache stays intact after loading the upgrade", checks);

            CopyRelease(installed, warm, current);
            string cachedManifest = Path.Combine(warm, current.bundleRoot, BundleSetting.ManifestFilename);
            ShowcaseSmoke.Check(ResourceSystem.SelectBundleManifest(warm, installed) == cachedManifest &&
                Matches(warm, current), "Only the rebuilt cache can supersede the installed manifest", checks);
            yield return LoadUi(cachedManifest, "Upgraded cache restart", checks);
        }

        private static IEnumerator LoadUi(string manifestPath, string scenario, List<string> checks)
        {
            var manifest = new BundleManifestLoader().Load(manifestPath);
            ShowcaseSmoke.Check(manifest?.Version == "1.1.0", scenario + " opens version 1.1.0", checks);
            manifest.ActiveVariants = new[] { "", "hd" };
            string folder = Path.GetDirectoryName(manifestPath);
            var loaded = new Dictionary<string, AssetBundle>(StringComparer.Ordinal);
            var order = new List<AssetBundle>();
            var staging = new GameObject("Inactive legacy UI validation root");
            staging.SetActive(false);
            try
            {
                foreach (string relative in MigratedPrefabs)
                {
                    string asset = "Assets/Hotfix.Bundles/" + relative;
                    var item = manifest.GetAll().Single(bundle => bundle.Assets.Contains(asset));
                    yield return Preload(item, manifest, folder, loaded, order, new HashSet<string>());
                    var request = loaded[item.Filename].LoadAssetAsync<GameObject>(asset);
                    yield return request;
                    var prefab = request.asset as GameObject;
                    if (!prefab) throw new InvalidDataException("The rebuilt Bundle is missing " + asset);

                    var instance = Instantiate(prefab, staging.transform, false);
                    bool legacyType = instance.GetComponentInChildren<global::UIBase>(true);
                    bool noMissing = instance.GetComponentsInChildren<Transform>(true)
                        .All(t => t.GetComponents<Component>().All(component => component != null));
                    ShowcaseSmoke.Check(legacyType && noMissing, scenario + " instantiates " + Path.GetFileName(relative), checks);
                }
            }
            finally
            {
                Destroy(staging);
                for (int i = order.Count - 1; i >= 0; i--) order[i].Unload(true);
            }
            yield return null;
        }

        private static IEnumerator Preload(BundleInfo bundle, BundleManifest manifest, string folder,
            Dictionary<string, AssetBundle> loaded, List<AssetBundle> order, HashSet<string> visiting)
        {
            if (loaded.ContainsKey(bundle.Filename)) yield break;
            if (!visiting.Add(bundle.Filename)) throw new InvalidDataException("Bundle dependency cycle: " + bundle.Filename);
            foreach (string name in bundle.Dependencies ?? Array.Empty<string>())
                yield return Preload(manifest.GetBundleInfo(name) ?? throw new InvalidDataException("Missing dependency " + name),
                    manifest, folder, loaded, order, visiting);
            var pending = AssetBundle.LoadFromFileAsync(Path.Combine(folder, bundle.Filename), bundle.CRC);
            yield return pending;
            var result = pending.assetBundle;
            if (!result) throw new IOException("Cannot open rebuilt Bundle " + bundle.Filename);
            loaded.Add(bundle.Filename, result);
            order.Add(result);
            visiting.Remove(bundle.Filename);
        }

        private static Release ReadRelease(string root)
        {
            var release = JsonUtility.FromJson<Release>(File.ReadAllText(Path.Combine(root, "legacy-ui-checksums.json")));
            if (release?.files == null || release.files.Length < MigratedPrefabs.Length || !Matches(root, release))
                throw new InvalidDataException("Invalid Legacy UI release checksums.");
            return release;
        }

        private static bool Matches(string root, Release release) => release.files.All(file =>
        {
            using var input = File.OpenRead(ReleaseFile(root, release.bundleRoot, file.path));
            using var sha256 = SHA256.Create();
            var actual = BitConverter.ToString(sha256.ComputeHash(input)).Replace("-", "");
            return actual.Equals(file.sha256, StringComparison.OrdinalIgnoreCase);
        });

        private static void CopyRelease(string source, string target, Release release)
        {
            foreach (var file in release.files)
            {
                string destination = ReleaseFile(target, release.bundleRoot, file.path);
                Directory.CreateDirectory(Path.GetDirectoryName(destination));
                File.Copy(ReleaseFile(source, release.bundleRoot, file.path), destination);
            }
        }

        private static string ReleaseFile(string release, string root, string relative)
        {
            string basePath = Path.GetFullPath(release).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string file = Path.GetFullPath(Path.Combine(basePath, root, relative));
            if (!file.StartsWith(basePath, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Invalid Bundle release file path.");
            return file;
        }

        private static string RequireArgument(string[] args, string name)
        {
            int index = Array.IndexOf(args, name);
            if (index < 0 || index + 1 == args.Length) throw new ArgumentException("Missing argument " + name);
            return args[index + 1];
        }
    }
}
