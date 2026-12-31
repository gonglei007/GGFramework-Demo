using System;
using System.Collections.Generic;
using System.IO;
using GGFramework.GGHotUpdate;
using GGFramework.GGHotUpdate.Editor;
using UnityEngine;

namespace GGFramework.Demo.Editor
{
    internal static class BuildHotReleases
    {
        // A fresh, single-writer fixture tree. The publisher may commit an immutable
        // version before Windows allows it to replace current.json.
        private static string PublishFixture(string root, string descriptor, Action publish, Action select)
        {
            if (File.Exists(descriptor)) throw new IOException("Duplicate fixture: " + descriptor);
            return SelectFixture(root, descriptor, () =>
            {
                // A failed pointer swap can leave the immutable version committed.
                if (File.Exists(descriptor)) select();
                else publish();
            });
        }

        // Only for the private, single-writer fixture tree. Never delete the old
        // pointer on failure. Rollback / RollbackSet revalidate the target each time.
        private static string SelectFixture(string root, string descriptor, Action select)
        {
            string current = Path.Combine(root, "current.json");
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    select();
                    if (File.ReadAllText(descriptor) != File.ReadAllText(current))
                        throw new InvalidDataException("Fixture selection mismatch: " + descriptor);
                    return current;
                }
                catch (IOException error) when (attempt < 4 && error.GetType() == typeof(IOException))
                {
                    Debug.LogWarning($"Retry fixture selection {Path.GetFileName(root)} #{attempt + 1} " +
                        $"in {100 << attempt}ms (0x{error.HResult:X8})");
                    System.Threading.Thread.Sleep(100 << attempt);
                }
            }
        }

        private static string PublishGroup(ReleaseBuild build)
        {
            string root = Path.Combine(build.output, build.group);
            return PublishFixture(root, Path.Combine(root, build.version, "release.json"),
                () => ReleasePublisher.Publish(build),
                () => ReleasePublisher.Rollback(build.output, build.group, build.version));
        }

        [UnityEditor.MenuItem("GGFramework/Demo/Hot Update/Open v1 Release Profile")]
        public static void OpenFirst() => ReleaseManagerWindow.OpenProfile("HotReleaseProfiles/v1.json");

        [UnityEditor.MenuItem("GGFramework/Demo/Hot Update/Open v2 Release Profile")]
        public static void OpenSecond() => ReleaseManagerWindow.OpenProfile("HotReleaseProfiles/v2.json");

        private static void Prepare(string bundles, string source, int number)
        {
            string version = "v" + number;
            foreach (string group in new[] { "table", "asset" })
            {
                string input = Path.Combine(source, group);
                Directory.CreateDirectory(input);
                File.WriteAllText(Path.Combine(input, "shared.txt"), "unchanged");
                if (group == "table")
                {
                    if (number <= 2)
                        File.Copy($"Assets/FrameworkShowcase/Resources/FrameworkShowcase/Shop/V{number}.json",
                            Path.Combine(input, "shop.json"), true);
                    File.WriteAllText(Path.Combine(input, "items.csv"), number == 4 ? "wrong,schema\n1,40\n" : "id,coins\n1," + number * 10 + "\n");
                }
                else
                {
                    string scripts = Path.Combine(input, "Hotfix");
                    Directory.CreateDirectory(scripts);
                    File.WriteAllText(Path.Combine(scripts, "Reward_HF.lua"), number == 4 ? "Reward_HF = { Grant = function(" :
                        "Reward_HF = { Grant = function(n) return n * " + number + " end }");
                    if (number == 1) File.WriteAllText(Path.Combine(input, "obsolete.txt"), "v1 only");
                }
            }
            if (number > 3) return;
            string bundle = Path.Combine(source, "bundle");
            Directory.CreateDirectory(bundle);
            string name = ShowcaseHotUpdateFixture.BundleName(version);
            string manifest = Loxodon.Framework.Bundles.BundleSetting.ManifestFilename;
            File.Copy(Path.Combine(bundles, name), Path.Combine(bundle, name), true);
            File.Copy(Path.Combine(bundles, "HotUpdate", version, manifest), Path.Combine(bundle, manifest), true);
        }

        private static void CheckPreview(ReleasePreview preview, string version)
        {
            var table = Array.Find(preview.Groups, r => r.Name == "table");
            var asset = Array.Find(preview.Groups, r => r.Name == "asset");
            var bundle = Array.Find(preview.Groups, r => r.Name == "bundle");
            if (preview.Groups.Length != 3 || table == null || asset == null || bundle == null ||
                Array.Exists(preview.Groups, r => r.To != version || r.Reuse) ||
                (version == "v2" && (table.From != "v1" || !Array.Exists(table.Changed, f => f == "items.csv") ||
                    !Array.Exists(table.Changed, f => f == "shop.json") ||
                    !Array.Exists(asset.Removed, f => f == "obsolete.txt") ||
                    !Array.Exists(asset.Changed, f => f == "Hotfix/Reward_HF.lua") ||
                    !Array.Exists(bundle.Added, f => f == ShowcaseHotUpdateFixture.BundleName("v2")))))
                throw new InvalidDataException("Unexpected release profile diff for " + version);
            Debug.Log($"Release profile {version}: table/bundle/asset verified, loose bytes={preview.DownloadBytes}");
        }

        internal static void Build(string bundles)
        {
            string work = "Library/H-" + Guid.NewGuid().ToString("N");
            string output = work + "/published";
            string target = Path.Combine(bundles, "Releases");
            string sets = Path.Combine(output, "release-sets");
            Exception buildError = null;
            try
            {
                for (int i = 1; i <= 4; i++)
                {
                    string version = "v" + i;
                    string source = i <= 2 ? "Library/ShowcaseReleaseInputs/" + version : work + "/" + version;
                    Prepare(bundles, source, i);
                    if (i <= 2)
                    {
                        var profile = ReleaseProfile.Load("HotReleaseProfiles/" + version + ".json");
                        profile.output = output; // Isolate CI fixtures from interactive publication history.
                        var preview = ReleasePublisher.Preview(profile);
                        CheckPreview(preview, version);
                        PublishFixture(sets, Path.Combine(sets, version + ".json"),
                            () => ReleasePublisher.PublishProfile(profile, preview),
                            () => ReleasePublisher.RollbackSet(output, version));
                    }
                    foreach (string group in new[] { "table", "asset", "bundle" })
                    {
                        if (group == "bundle" && i == 4) continue;
                        string root = Path.Combine(output, group);
                        if (i <= 2)
                        {
                            // Legacy single-group routes have their own pointers and delta baselines.
                            SelectFixture(root, Path.Combine(root, version, "release.json"),
                                () => ReleasePublisher.Rollback(output, group, version));
                        }
                        else
                            PublishGroup(new ReleaseBuild { source = Path.Combine(source, group), output = output,
                                version = version, group = group, clients = new[] { "1.2.*" }, zip = group == "table" });
                        if (group != "bundle")
                            File.Copy(Path.Combine(root, version, "release.json"), Path.Combine(root, version + ".json"));
                    }
                }
                void Set(string id, string tableVersion, string bundleVersion, string scriptVersion)
                {
                    var groups = new Dictionary<string, string>
                    {
                        ["table"] = tableVersion, ["bundle"] = bundleVersion, ["asset"] = scriptVersion
                    };
                    PublishFixture(sets, Path.Combine(sets, id + ".json"),
                        () => ReleasePublisher.PublishSet(output, id, groups),
                        () => ReleasePublisher.RollbackSet(output, id));
                }
                Set("baseline", "v1", "v1", "v1");
                Set("bad-table", "v4", "v1", "v1");
                Set("bad-bundle", "v1", "v3", "v1");
                Set("bad-digest", "v1", "v1", "v3");
                Set("bad-lua", "v1", "v1", "v4");
                SelectFixture(sets, Path.Combine(sets, "v2.json"),
                    () => ReleasePublisher.RollbackSet(output, "v2"));
                // A pre-framework descriptor and two-column plist, with no SHA-256 extensions.
                string old = Path.Combine(output, "legacy");
                Directory.CreateDirectory(old);
                string table = Path.Combine(old, "items.csv");
                File.WriteAllText(table, "id,coins\n1,5\n");
                string plist = Path.Combine(old, "tables.txt");
                File.WriteAllText(plist, "/items.csv|" + ContentFile.Digest(table, true) + "\n");
                File.WriteAllText(Path.Combine(output, "legacy.json"), JsonUtility.ToJson(new HotfixResponse
                {
                    code = 200,
                    data = new ReleaseInfo
                    {
                        version = "old", plistName = "tables.txt", tablesMD5 = ContentFile.Digest(plist, true),
                        enableClientVersions = new[] { "1.*.*" }, dataUrlList = new[] { "./legacy/" }
                    }
                }));
                foreach (string path in Directory.GetFiles(output, "*", SearchOption.AllDirectories))
                {
                    if (Path.GetFileName(path) == ".publish") continue;
                    string file = Path.Combine(target, path.Substring(output.Length + 1));
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    File.Copy(path, file, true);
                }
            }
            catch (Exception error)
            {
                buildError = error;
                throw;
            }
            finally
            {
                // An open pointer can also block cleanup. Keep both failure sites.
                try { if (Directory.Exists(work)) Directory.Delete(work, true); }
                catch (Exception cleanupError) when (buildError != null)
                {
                    throw new AggregateException("Fixture build and cleanup failed.", buildError, cleanupError);
                }
            }
        }
    }
}
