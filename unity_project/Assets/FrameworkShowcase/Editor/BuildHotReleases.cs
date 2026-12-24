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
            string current = Path.Combine(root, "current.json");
            if (File.Exists(descriptor)) throw new IOException("Duplicate fixture: " + descriptor);
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    if (File.Exists(descriptor))
                        select(); // Rollback / RollbackSet revalidates the immutable files.
                    else
                        publish();
                    if (File.ReadAllText(descriptor) != File.ReadAllText(current))
                        throw new InvalidDataException("Fixture selection mismatch: " + descriptor);
                    return current;
                }
                catch (IOException error) when (attempt < 4 && error.GetType() == typeof(IOException))
                {
                    Debug.LogWarning($"Retry fixture selection {attempt + 1}: {error.Message}");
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

        internal static void Build(string bundles)
        {
            string work = Path.GetFullPath("Library/HotRelease-" + Guid.NewGuid().ToString("N"));
            string source = Path.Combine(work, "source");
            string output = Path.Combine(work, "published");
            string target = Path.Combine(bundles, "Releases");
            try
            {
                // Only v2 remains compatible after a 1.2 -> 1.3 client upgrade.
                string[] Clients(string id) => id == "v2" ? new[] { "1.2.*", "1.3.*" } : new[] { "1.2.*" };
                foreach (string group in new[] { "table", "asset" })
                {
                    string input = Path.Combine(source, group);
                    Directory.CreateDirectory(input);
                    File.WriteAllText(Path.Combine(input, "shared.txt"), "unchanged");
                    for (int i = 1; i <= 4; i++)
                    {
                        string version = "v" + i;
                        if (group == "table")
                            File.WriteAllText(Path.Combine(input, "items.csv"), i == 4 ? "wrong,schema\n1,40\n" : "id,coins\n1," + i * 10 + "\n");
                        else
                        {
                            string scripts = Path.Combine(input, "Hotfix");
                            Directory.CreateDirectory(scripts);
                            File.WriteAllText(Path.Combine(scripts, "Reward_HF.lua"), i == 4 ? "Reward_HF = { Grant = function(" :
                                "Reward_HF = { Grant = function(n) return n * " + i + " end }");
                            string obsolete = Path.Combine(input, "obsolete.txt");
                            if (i == 1) File.WriteAllText(obsolete, "v1 only");
                            else if (File.Exists(obsolete)) File.Delete(obsolete);
                        }
                        string selected = PublishGroup(new ReleaseBuild
                        {
                            source = input, output = output, version = version, group = group,
                            clients = Clients(version), zip = group == "table"
                        });
                        File.Copy(selected, Path.Combine(output, group, version + ".json"));
                    }
                }
                foreach (string version in new[] { "v1", "v2", "v3" })
                {
                    string input = Path.Combine(source, "bundle", version);
                    Directory.CreateDirectory(input);
                    string name = ShowcaseHotUpdateFixture.BundleName(version);
                    string manifest = Loxodon.Framework.Bundles.BundleSetting.ManifestFilename;
                    File.Copy(Path.Combine(bundles, name), Path.Combine(input, name));
                    File.Copy(Path.Combine(bundles, "HotUpdate", version, manifest), Path.Combine(input, manifest));
                    PublishGroup(new ReleaseBuild { source = input, output = output, group = "bundle",
                        version = version, clients = Clients(version) });
                }
                void Set(string id, string tableVersion, string bundleVersion, string scriptVersion)
                {
                    string root = Path.Combine(output, "release-sets");
                    var groups = new Dictionary<string, string>
                    {
                        ["table"] = tableVersion, ["bundle"] = bundleVersion, ["asset"] = scriptVersion
                    };
                    PublishFixture(root, Path.Combine(root, id + ".json"),
                        () => ReleasePublisher.PublishSet(output, id, groups),
                        () => ReleasePublisher.RollbackSet(output, id));
                }
                Set("baseline", "v1", "v1", "v1");
                Set("v1", "v1", "v1", "v1");
                Set("bad-table", "v4", "v1", "v1");
                Set("bad-bundle", "v1", "v3", "v1");
                Set("bad-digest", "v1", "v1", "v3");
                Set("bad-lua", "v1", "v1", "v4");
                Set("v2", "v2", "v2", "v2");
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
            finally { if (Directory.Exists(work)) Directory.Delete(work, true); }
        }
    }
}
