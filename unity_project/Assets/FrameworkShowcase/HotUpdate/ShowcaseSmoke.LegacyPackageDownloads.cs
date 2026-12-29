using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using RunState = PackageSystem.RunState;
using Path = System.IO.Path;

namespace GGFramework.Demo
{
    public static partial class ShowcaseSmoke
    {
        private static IEnumerator ExerciseLegacyPackageDownloads(string bundleDirectory, List<string> passed)
        {
            string directory = Path.GetFullPath(Path.Combine(Application.temporaryCachePath,
                "GGFrameworkLegacyPackage-" + Guid.NewGuid().ToString("N")));
            string previousRoot = Global.PersistentDataPath;
            bool wasQuitting = SingletonLifetime.IsQuitting;
            var host = new GameObject("Legacy PackageSystem download probe");
            var package = host.AddComponent<PackageSystem>();
            try
            {
                using var server = new ShowcaseServer(bundleDirectory);
                Global.PersistentDataPath = directory;
                Directory.CreateDirectory(directory);
                int startupCallbacks = 0;
                void StartupComplete(bool success, Exception error)
                {
                    if (!success || error != null) throw new InvalidOperationException("Legacy startup callback failed.");
                    startupCallbacks++;
                }

                package.Run("table", StartupComplete);
                package.Run("asset", StartupComplete);
                Check(startupCallbacks == 2 && package.CurrentState == RunState.None && server.LegacyPackageRequests == 0,
                    "Legacy PackageSystem startup callbacks still complete immediately", passed);

                string root = SeedLegacyPackageCache(directory, "retry");
                var states = new List<RunState>();
                var progress = new List<(int completed, int total)>();
                int finishCount = 0;
                Exception failure = null;
                bool updated = false;
                package.OnStateChange = states.Add;
                package.OnProcess = (done, total, state) => { if (state == RunState.DownloadAssets) progress.Add((done, total)); };
                BeginLegacyPackageFixture(package, server, "retry", (success, error) =>
                {
                    updated = success;
                    failure = error;
                    finishCount++;
                });
                yield return Until(() => finishCount > 0, "Legacy package manifest, retry and sync", 25);
                Check(server.LegacyPackageRetryAttempts == 2 && updated && failure == null &&
                    File.ReadAllText(PackageAssetPath(root)) == ShowcaseServer.LegacyPackagePayload &&
                    File.ReadAllText(Path.Combine(root, Global.AssetPlistName)) == ShowcaseServer.LegacyPackageManifest &&
                    File.ReadAllText(Path.Combine(root, "table_version.txt")) == "2" && OldBundleNamespaceIntact(root),
                    "Legacy PackageSystem retries and syncs the manifest, file and version", passed);
                Check(finishCount == 1 && progress.SequenceEqual(new[] { (1, 1) }) && package.DownloadNumber == 1 &&
                    states.SequenceEqual(new[] { RunState.PrepareAssetDownload, RunState.DownloadAssets,
                        RunState.SyncAssetFiles, RunState.Finish }),
                    "Legacy PackageSystem preserves its progress and completion callbacks", passed);

                root = SeedLegacyPackageCache(directory, "cancel");
                states.Clear();
                progress.Clear();
                finishCount = 0;
                BeginLegacyPackageFixture(package, server, "cancel", (_, __) => finishCount++);
                yield return Until(() => package.CurrentState == RunState.DownloadAssets && StagedPartHasBytes(root),
                    "Legacy package transfer writes partial bytes");
                package.enabled = false;
                server.ReleaseHeldDownload();
                yield return new WaitForSecondsRealtime(.3f);
                Check(finishCount == 0 && progress.Count == 0 && !states.Contains(RunState.SyncAssetFiles) &&
                    PackageCacheIntact(root) && !StagedParts(root).Any(),
                    "Legacy PackageSystem cancels a partial transfer and preserves the installed cache", passed);

                root = SeedLegacyPackageCache(directory, "failure");
                states.Clear();
                progress.Clear();
                finishCount = 0;
                failure = null;
                string staged = PackageAssetPath(Path.Combine(root, "Temp", "Download"));
                package.OnStateChange = state =>
                {
                    states.Add(state);
                    if (state != RunState.DownloadAssets) return;
                    Directory.CreateDirectory(Path.GetDirectoryName(staged));
                    File.WriteAllText(staged, "previous-staged-file");
                };
                package.enabled = true;
                BeginLegacyPackageFixture(package, server, "failure", (success, error) =>
                {
                    updated = success;
                    failure = error;
                    finishCount++;
                });
                yield return WaitForExhaustion(() => server.LegacyPackageFailureAttempts,
                    () => finishCount > 0, () => Time.realtimeSinceStartupAsDouble, package: true);
                yield return null;
                Check(server.LegacyPackageFailureAttempts == 4 && finishCount == 1 && !updated && failure is IOException &&
                    progress.Count == 0 && !states.Contains(RunState.SyncAssetFiles) && PackageCacheIntact(root) &&
                    File.ReadAllText(staged) == "previous-staged-file" && !StagedParts(root).Any(),
                    "Legacy PackageSystem reports failure once and preserves staged and installed files", passed);
            }
            finally
            {
                package.enabled = false;
                UnityEngine.Object.DestroyImmediate(host);
                SingletonLifetime.IsQuitting = wasQuitting;
                Global.PersistentDataPath = previousRoot;
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }

        private static void BeginLegacyPackageFixture(PackageSystem package, ShowcaseServer server,
            string scenario, Action<bool, Exception> completed)
        {
            // Run keeps the legacy startup shortcut. Seed the later update states with a loopback release.
            package.Run("table", (_, error) => { if (error != null) throw error; });
            package.OnFinish = completed;
            package.remoteVersion = "2";
            const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(PackageSystem).GetField("isHotfixOn", fields).SetValue(package, true);
            typeof(PackageSystem).GetField("downloadUrl", fields).SetValue(package, server.Address + "legacy-package-check/" + scenario + "/");
            typeof(PackageSystem).GetField("plistName", fields).SetValue(package, Global.AssetPlistName);
            package.ChangeState(RunState.PrepareAssetDownload, true);
        }

        private const string PriorPackageManifest = ShowcaseServer.LegacyPackageAsset + "|prior|14";

        private static string SeedLegacyPackageCache(string directory, string scenario)
        {
            string root = Path.Combine(directory, scenario);
            string asset = PackageAssetPath(root);
            Directory.CreateDirectory(Path.GetDirectoryName(asset));
            File.WriteAllText(asset, "previous-cache");
            File.WriteAllText(Path.Combine(root, "bundles", "manifest.dat"), "old-cache-namespace");
            File.WriteAllText(Path.Combine(root, Global.AssetPlistName), PriorPackageManifest);
            File.WriteAllText(Path.Combine(root, "table_version.txt"), "1");
            Global.PersistentDataPath = root;
            return root;
        }

        private static string PackageAssetPath(string root) => Path.Combine(root, ShowcaseServer.LegacyPackageAsset.TrimStart('/'));
        private static bool OldBundleNamespaceIntact(string root) =>
            File.ReadAllText(Path.Combine(root, "bundles", "manifest.dat")) == "old-cache-namespace";
        private static bool PackageCacheIntact(string root) =>
            File.ReadAllText(PackageAssetPath(root)) == "previous-cache" &&
            File.ReadAllText(Path.Combine(root, Global.AssetPlistName)) == PriorPackageManifest &&
            File.ReadAllText(Path.Combine(root, "table_version.txt")) == "1" && OldBundleNamespaceIntact(root);

        private static IEnumerable<string> StagedParts(string root) =>
            Directory.GetFiles(Path.Combine(root, "Temp", "Download"), ".ggdownload-*.part", SearchOption.AllDirectories);
        private static bool StagedPartHasBytes(string root) => StagedParts(root).Any(file => new FileInfo(file).Length > 0);
    }
}
