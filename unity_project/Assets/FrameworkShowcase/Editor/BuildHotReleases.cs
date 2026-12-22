using System;
using System.IO;
using GGFramework.GGHotUpdate;
using GGFramework.GGHotUpdate.Editor;
using UnityEngine;

namespace GGFramework.Demo.Editor
{
    internal static class BuildHotReleases
    {
        internal static void Build(string bundles)
        {
            string work = Path.GetFullPath("Library/HotRelease-" + Guid.NewGuid().ToString("N"));
            string source = Path.Combine(work, "source");
            string output = Path.Combine(work, "published");
            string target = Path.Combine(bundles, "Releases");
            try
            {
                foreach (string group in new[] { "table", "asset" })
                {
                    string input = Path.Combine(source, group);
                    Directory.CreateDirectory(input);
                    File.WriteAllText(Path.Combine(input, "shared.txt"), "unchanged");
                    for (int i = 1; i <= 3; i++)
                    {
                        string version = "v" + i;
                        if (group == "table")
                            File.WriteAllText(Path.Combine(input, "items.csv"), "id,coins\n1," + i * 10 + "\n");
                        else
                        {
                            string scripts = Path.Combine(input, "Hotfix");
                            Directory.CreateDirectory(scripts);
                            File.WriteAllText(Path.Combine(scripts, "Reward_HF.lua"),
                                "Reward_HF = { Grant = function(n) return n * " + i + " end }");
                            string obsolete = Path.Combine(input, "obsolete.txt");
                            if (i == 1) File.WriteAllText(obsolete, "v1 only");
                            else if (File.Exists(obsolete)) File.Delete(obsolete);
                        }
                        string selected = ReleasePublisher.Publish(new ReleaseBuild
                        {
                            source = input, output = output, version = version, group = group,
                            clients = new[] { "1.2.*" }, zip = group == "table"
                        });
                        File.Copy(selected, Path.Combine(output, group, version + ".json"));
                    }
                }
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
