using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using Loxodon.Framework.Bundles;
using Loxodon.Framework.Bundles.Editors;
using UnityEditor;
using UnityEngine;
using Path = System.IO.Path;

namespace GGFramework.Demo.Editor
{
    public static class LegacyUiBundleUpgradeTools
    {
        [Serializable] private sealed class Digest
        {
            public string path;
            public string sha256;
        }

        [Serializable] private sealed class Checksums
        {
            public string bundleRoot;
            public string version;
            public Digest[] files;
        }

        // Build the regular labeled legacy assets and dependencies into new, isolated output.
        public static void Build()
        {
            string output = Path.GetFullPath(Argument("--legacy-bundle-output"));
            string version = Argument("--legacy-bundle-version");
            if (!Version.TryParse(version, out _)) throw new ArgumentException("Invalid Bundle content version.");
            if (Directory.Exists(output) || File.Exists(output))
                throw new IOException("Use a new legacy Bundle output path.");
            Directory.CreateDirectory(output);

            const BuildTarget target = BuildTarget.StandaloneWindows64;
            var builder = new BundleBuilder();
            var staging = Path.Combine(output, "build");
            builder.Build(staging, target, BuildAssetBundleOptions.ChunkBasedCompression, version,
                new List<IBundleModifier> { new PublishBundleModifier(_ => true), new HashFilenameBundleModifier() });
            var release = Path.Combine(output, "release");
            var folder = Directory.CreateDirectory(Path.Combine(release, BundleSetting.BundleRoot));
            var manifest = builder.CopyAssetBundleAndManifest(
                new DirectoryInfo(builder.GetVersionOutput(staging, target, version)), folder);
            if (manifest == null || manifest.Version != version || manifest.GetAll().Length == 0)
                throw new InvalidDataException("The legacy Bundle manifest did not describe a full release.");

            AssetBuilder.BuildResourcePList(new[] { release }, new[] { BundleSetting.BundleRoot },
                Path.Combine(release, Global.AssetPlistName));
            var digests = new List<Digest> { Hash(folder.FullName, BundleSetting.ManifestFilename) };
            foreach (var bundle in manifest.GetAll()) digests.Add(Hash(folder.FullName, bundle.Filename));
            File.WriteAllText(Path.Combine(release, "legacy-ui-checksums.json"), JsonUtility.ToJson(new Checksums
            {
                bundleRoot = BundleSetting.BundleRoot,
                version = version,
                files = digests.ToArray()
            }, true));
            Debug.Log($"Built legacy Bundle release {version} under {BundleSetting.BundleRoot} with {manifest.GetAll().Length} bundles.");
        }

        private static Digest Hash(string folder, string relativePath)
        {
            using var stream = File.OpenRead(Path.Combine(folder, relativePath));
            using var sha256 = SHA256.Create();
            return new Digest
            {
                path = relativePath,
                sha256 = BitConverter.ToString(sha256.ComputeHash(stream)).Replace("-", "").ToLowerInvariant()
            };
        }

        private static string Argument(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, name);
            if (index < 0 || index + 1 == args.Length) throw new ArgumentException("Missing argument " + name);
            return args[index + 1];
        }
    }
}
