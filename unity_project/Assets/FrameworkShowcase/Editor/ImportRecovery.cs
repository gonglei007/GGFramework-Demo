using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace GGFramework.Demo.Editor
{
    // Batch-only fixture. Both processes operate on the same newly allocated folder.
    public static class ImportRecovery
    {
        [Serializable] sealed class Sample
        {
            public string stage, guid, sha256, pixel;
            public int width, height;
            public bool linked;
        }

        [Serializable] sealed class Report
        {
            public string run, unity, folderGuid;
            public int rejectedWidth, rejectedHeight, writes, restores;
            public bool cleaned;
            public List<Sample> samples = new List<Sample>();
        }

        sealed class RejectedSize : Exception { }
        sealed class AcceptanceFault : Exception { }

        const ImportAssetOptions Sync = ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate;
        static string Root => "Assets/ImportProbe_" + report.run;
        static string Target => Root + "/icon.png";
        static string Candidate => Root + "/candidate.png";
        static string Panel => Root + "/panel.prefab";
        static Report report;

        static void Check(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        static byte[] Png(int width, Color color)
        {
            var texture = new Texture2D(width, 4, TextureFormat.RGBA32, false);
            try
            {
                for (int y = 0; y < 4; y++)
                    for (int x = 0; x < width; x++) texture.SetPixel(x, y, color);
                texture.Apply();
                return texture.EncodeToPNG();
            }
            finally { UnityEngine.Object.DestroyImmediate(texture); }
        }

        static Texture2D Import(string path, byte[] content)
        {
            File.WriteAllBytes(path, content);
            AssetDatabase.ImportAsset(path, Sync);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Default;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.isReadable = true;
            importer.mipmapEnabled = false;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static void Observe(string stage)
        {
            AssetDatabase.ImportAsset(Panel, Sync);
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(Target);
            var panel = AssetDatabase.LoadAssetAtPath<GameObject>(Panel);
            var importer = (TextureImporter)AssetImporter.GetAtPath(Target);
            Check(icon != null && panel != null && icon.isReadable && !importer.mipmapEnabled &&
                  importer.textureCompression == TextureImporterCompression.Uncompressed, "Import settings changed");
            string digest;
            using (var sha = SHA256.Create())
                digest = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(Target))).Replace("-", "").ToLowerInvariant();
            var row = new Sample {
                stage = stage, guid = AssetDatabase.AssetPathToGUID(Target), sha256 = digest,
                pixel = ColorUtility.ToHtmlStringRGBA(icon.GetPixel(0, 0)),
                width = icon.width, height = icon.height, linked = panel.GetComponent<RawImage>().texture == icon
            };
            Check(row.linked && row.width == 4 && row.height == 4, "Missing binding or unexpected size");
            report.samples.Add(row);
        }

        static void Publish(byte[] input, bool inject)
        {
            var texture = Import(Candidate, input);
            if (texture.width != 4 || texture.height != 4)
            {
                report.rejectedWidth = texture.width;
                report.rejectedHeight = texture.height;
                throw new RejectedSize();
            }

            // Keep the same .meta and recover the previous PNG even if post-import checks fail.
            var previous = File.ReadAllBytes(Target);
            try
            {
                report.writes++;
                File.WriteAllBytes(Target, File.ReadAllBytes(Candidate));
                AssetDatabase.ImportAsset(Target, Sync);
                Observe(inject ? "replaced" : "published");
                Check(report.samples[report.samples.Count - 1].pixel == "00FF00FF", "Stale imported texture");
                if (inject) throw new AcceptanceFault();
            }
            catch
            {
                File.WriteAllBytes(Target, previous);
                AssetDatabase.ImportAsset(Target, Sync);
                report.restores++;
                Observe("restored");
                throw;
            }
        }

        public static void Run()
        {
            string run = Environment.GetEnvironmentVariable("GG_IMPORT_RUN");
            string output = Environment.GetEnvironmentVariable("GG_IMPORT_PATH");
            Check(Application.isBatchMode && Guid.TryParseExact(run, "N", out _) &&
                  !string.IsNullOrEmpty(output), "Use tools/ci/import_recovery.py");
            report = new Report { run = run, unity = Application.unityVersion };
            if (File.Exists(output))
            {
                var prior = JsonUtility.FromJson<Report>(File.ReadAllText(output));
                Check(prior.run == run && prior.unity == report.unity && prior.samples.Count == 4 &&
                      !string.IsNullOrEmpty(prior.folderGuid) && AssetDatabase.AssetPathToGUID(Root) == prior.folderGuid,
                      "Unexpected fixture");
                report = prior;
                Observe("reopened");
                Publish(Png(4, Color.green), false);
                report.cleaned = AssetDatabase.DeleteAsset(Root) &&
                                 !Directory.Exists(Root) && !File.Exists(Root + ".meta");
                Check(report.cleaned, "Fixture cleanup failed");
            }
            else
            {
                Check(!Directory.Exists(Root) && !File.Exists(Root + ".meta"), "Fixture already exists");
                report.folderGuid = AssetDatabase.CreateFolder("Assets", Path.GetFileName(Root));
                Check(AssetDatabase.GUIDToAssetPath(report.folderGuid) == Root, "Unexpected folder");
                var icon = Import(Target, Png(4, Color.red));
                var panel = new GameObject("Panel", typeof(RectTransform), typeof(RawImage));
                try
                {
                    panel.GetComponent<RawImage>().texture = icon;
                    Check(PrefabUtility.SaveAsPrefabAsset(panel, Panel) != null, "Prefab save failed");
                }
                finally { UnityEngine.Object.DestroyImmediate(panel); }
                Observe("original");
                try { Publish(Png(8, Color.green), false); }
                catch (RejectedSize) { Observe("rejected"); }
                try { Publish(Png(4, Color.green), true); }
                catch (AcceptanceFault) { /* Deliberate failure only. */ }
                Check(report.samples.Count == 4, "Failure injection did not reach recovery");
            }
            File.WriteAllText(output, JsonUtility.ToJson(report, true));
        }
    }
}
