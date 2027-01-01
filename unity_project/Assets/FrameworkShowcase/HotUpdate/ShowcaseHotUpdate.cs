using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using GGFramework.GGResource;
using GGFramework.GGResource.Versioning;
using Loxodon.Framework.Bundles;
using UnityEngine;
using Path = System.IO.Path;
using GGFramework.GGNetwork.Transport;

namespace GGFramework.Demo
{
    internal sealed class ShowcaseHotUpdate : IDisposable
    {
        internal const string Downloaded = "Hot update downloads the v1 manifest and Bundle over HTTP";
        internal const string Installed = "Hot update activates v1 and reads its real Bundle";
        internal const string Switched = "Hot update switches to v2 and keeps v1";
        internal const string Rejected = "Hot update rejects corrupt v3 and still reads v2";
        internal const string Recovered = "Hot update recovers the v1 Bundle after active v2 is lost";

        private int protectionSteps;
        internal int ProtectionSteps => Volatile.Read(ref protectionSteps);

        private long batchBytes;
        internal long BatchBytes => Interlocked.Read(ref batchBytes);

        private readonly FileDownloadClient downloads;
        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        private readonly string server;
        private readonly string cacheRoot;
        private readonly string root;
        private readonly BundleVersionStore<BundleManifest> store;
        private NativeBundleLoader currentLoader;
        internal string ReleaseRoot => Path.Combine(root, "sets");

        internal ShowcaseHotUpdate(string server, int maxDownloadRetries = 3)
        {
            this.server = server;
            cacheRoot = Path.GetFullPath(Application.temporaryCachePath).TrimEnd('/', '\\');
            root = Path.Combine(cacheRoot, "GGFrameworkShowcaseHotUpdate-" + Guid.NewGuid().ToString("N"));
            store = OpenVersionStore();
            downloads = new FileDownloadClient(maxRetries: maxDownloadRetries);
        }

        private BundleVersionStore<BundleManifest> OpenVersionStore() =>
            new BundleVersionStore<BundleManifest>(root, BundleSetting.ManifestFilename, json =>
            {
                var manifest = BundleManifest.Parse(json);
                if (manifest == null) return null;

                return new BundleVersionManifest<BundleManifest>(manifest, manifest.Version,
                    (manifest.GetAll() ?? Array.Empty<BundleInfo>()).Select(bundle => new BundleVersionEntry(
                        bundle.Name, bundle.Filename, bundle.FileSize, bundle.Dependencies)).ToArray());
            });

        internal IEnumerator Exercise(List<string> passed)
        {
            yield return ReadBundlePayload(new Uri(new Uri(server), "hot-update/v1/"), "bundle", "v1");
            ShowcaseSmoke.Check(true, "Native HTTP loader reads the loopback Bundle", passed);

            yield return DownloadAndActivate("v1", false);
            var first = store.ReadActiveVersion();
            ShowcaseSmoke.Check(first != null && first.Version == "v1" &&
                File.Exists(Path.Combine(first.DirectoryPath, BundleSetting.ManifestFilename)) &&
                File.Exists(Path.Combine(first.DirectoryPath, ShowcaseHotUpdateFixture.BundleName("v1"))) &&
                Directory.GetFiles(first.DirectoryPath, ".ggdownload-*.part").Length == 0, Downloaded, passed);
            yield return ReadPayload("v1");
            ShowcaseSmoke.Check(true, Installed, passed);

            yield return DownloadAndActivate("v2", false);
            var second = store.ReadActiveVersion();
            yield return ReadPayload("v2");
            ShowcaseSmoke.Check(second.DirectoryPath != first.DirectoryPath &&
                File.Exists(Path.Combine(first.DirectoryPath, ShowcaseHotUpdateFixture.BundleName("v1"))), Switched, passed);

            yield return DownloadAndActivate("v3", true);
            yield return ReadPayload("v2");
            ShowcaseSmoke.Check(store.ReadActiveVersion().DirectoryPath == second.DirectoryPath, Rejected, passed);

            // Simulate an incomplete active version after restart in this run's private store.
            File.Delete(Path.Combine(second.DirectoryPath, ShowcaseHotUpdateFixture.BundleName("v2")));
            yield return ReadPayload("v1");
            ShowcaseSmoke.Check(store.ReadActiveVersion().DirectoryPath == first.DirectoryPath, Recovered, passed);
            yield return ReleaseExercise.Run(server, Path.Combine(root, "releases"), passed, lifetime.Token,
                delta => Interlocked.Add(ref batchBytes, delta),
                () => Interlocked.Increment(ref protectionSteps));
        }

        internal IEnumerator InstallStartupVersion(string version, CancellationToken cancellation) =>
            DownloadAndActivate(version, false, cancellation);

        internal IEnumerator ReadStartupVersion(string version, Action<string> read) => ReadPayload(version, read);

        private IEnumerator DownloadAndActivate(string version, bool expectCorruption, CancellationToken cancellation = default)
        {
            string staging = store.CreateStagingDirectory();
            string manifest = Path.Combine(staging, BundleSetting.ManifestFilename);
            string bundleName = ShowcaseHotUpdateFixture.BundleName(version);
            string bundle = Path.Combine(staging, bundleName);
            string checksumFile = Path.Combine(staging, ShowcaseHotUpdateFixture.ChecksumsFile);
            yield return Download(version, "checksums", checksumFile, cancellation);
            yield return Download(version, "manifest", manifest, cancellation);
            yield return Download(version, "bundle", bundle, cancellation);
            cancellation.ThrowIfCancellationRequested();

            var checksums = JsonUtility.FromJson<ShowcaseHotUpdateFixture.Checksums>(File.ReadAllText(checksumFile));
            if (checksums == null) throw new InvalidDataException("Missing release checksums for " + version);
            var hashes = new Dictionary<string, string>
            {
                [BundleSetting.ManifestFilename] = checksums.manifestSha256,
                [bundleName] = checksums.bundleSha256
            };

            try
            {
                var activated = store.Activate(staging, hashes);
                if (expectCorruption || activated.Version != version)
                    throw new InvalidOperationException("Unexpected activation for " + version);
            }
            catch (InvalidDataException error) when (expectCorruption &&
                error.Message == "SHA-256 mismatch for " + bundleName)
            {
                // Both files finished downloading. The v3 Bundle differs from its published digest.
            }
        }

        private IEnumerator Download(string version, string file, string destination, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            string url = server + "hot-update/" + version + "/" + file;
            string completed = null;
            var task = downloads.Download(url, destination, complete: result => completed = result);
            using var registration = cancellation.Register(() => task.Cancel());
            if (cancellation.CanBeCanceled)
            {
                while (!task.IsDone)
                {
                    cancellation.ThrowIfCancellationRequested();
                    yield return null;
                }
            }
            else yield return ShowcaseSmoke.Until(() => task.IsDone, "Download " + url);
            cancellation.ThrowIfCancellationRequested();
            if (completed != url) throw new IOException("Download failed for " + url);
        }

        private IEnumerator ReadPayload(string version, Action<string> read = null)
        {
            var selected = OpenVersionStore().ReadActiveVersion();
            if (selected == null || selected.Version != version)
                throw new InvalidOperationException("Expected selected version " + version);
            yield return ReadBundlePayload(new Uri(selected.DirectoryPath + Path.DirectorySeparatorChar),
                ShowcaseHotUpdateFixture.BundleName(version), version, read);
        }

        private IEnumerator ReadBundlePayload(Uri directory, string bundleName, string version, Action<string> read = null)
        {
            using (var loader = new NativeBundleLoader(directory))
            {
                currentLoader = loader;
                yield return loader.Load(bundleName);
                var request = loader.GetLoadedBundle(bundleName).LoadAssetAsync<TextAsset>(ShowcaseHotUpdateFixture.AssetPath(version));
                yield return request;
                if (!(request.asset is TextAsset payload) || payload.text.Trim() != "GGFramework hot update payload " + version)
                    throw new InvalidDataException("Bundle content does not match " + version);
                read?.Invoke(payload.text.Trim());
            }
            currentLoader = null;
        }

        public void Dispose()
        {
            var cleanup = new ShowcaseCleanup();
            cleanup.Run("Release cancellation", lifetime.Cancel);
            cleanup.Run("Release lifetime", lifetime.Dispose);
            cleanup.Run("Bundle downloads", downloads.Dispose);
            cleanup.Run("Bundle loader", () => currentLoader?.Dispose());
            currentLoader = null;
            cleanup.Run("Bundle fixture", DeleteFixture);
            cleanup.ThrowIfFailed();
        }

        private void DeleteFixture()
        {
            try
            {
                var directory = new DirectoryInfo(root);
                if (directory.Exists && directory.Parent?.FullName == cacheRoot &&
                    (directory.Attributes & FileAttributes.ReparsePoint) == 0)
                    directory.Delete(true);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                Debug.LogWarning("Could not remove the showcase update fixture: " + error.Message);
            }
        }
    }

    public static class ShowcaseHotUpdateFixture
    {
        public const string ChecksumsFile = "checksums.json";

        [Serializable]
        public sealed class Checksums
        {
            public string manifestSha256;
            public string bundleSha256;
        }

        public static string BundleName(string version) => "showcasehotfix-" + (version == "v1" ? "v1" : "v2");
        public static string AssetPath(string version) => "Assets/FrameworkShowcase/HotUpdate/" +
            (version == "v1" ? "v1" : "v2") + ".txt";

        public static string Sha256(string path)
        {
            using var file = File.OpenRead(path);
            using var sha256 = SHA256.Create();
            return BitConverter.ToString(sha256.ComputeHash(file)).Replace("-", "");
        }

        internal static string ResolveFile(string root, string version, string file)
        {
            if (version != "v1" && version != "v2" && version != "v3") return null;
            if (file == "bundle") return Path.Combine(root, BundleName(version));
            if (file == "manifest") return Path.Combine(root, "HotUpdate", version, BundleSetting.ManifestFilename);
            if (file == "checksums") return Path.Combine(root, "HotUpdate", version, ChecksumsFile);
            return null;
        }
    }
}
