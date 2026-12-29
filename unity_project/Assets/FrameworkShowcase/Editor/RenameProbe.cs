using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace GGFramework.Demo.Editor
{
    // Fixed, disposable fixtures only. No caller-supplied asset paths.
    public static class RenameProbe
    {
        [Serializable] sealed class Observation
        {
            public string stage, first, second, slot0, slot1, occupied;
            public int moves;
        }

        [Serializable] sealed class Report
        {
            public string run, unity, folderGuid, prefabGuid, left, right, reserved;
            public List<string> steps = new List<string>();
            public List<Observation> samples = new List<Observation>();
            public bool cleaned;
        }

        sealed class InjectedFault : Exception { }
        static Report report;
        static string Root => "Assets/RenameProbe_" + report.run;
        static string Panel => Root + "/Panel.prefab";
        static string Asset(string name) => Root + "/" + name + ".mat";
        static string GuidOf(string path) => AssetDatabase.AssetPathToGUID(path, AssetPathToGUIDOptions.OnlyExistingAssets);

        static void Check(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        static Material Create(string name)
        {
            var mat = new Material(Shader.Find("UI/Default"));
            AssetDatabase.CreateAsset(mat, Asset(name));
            return mat;
        }

        static void Setup()
        {
            Check(!Directory.Exists(Root) && !File.Exists(Root + ".meta"), "Existing fixture");
            report.folderGuid = AssetDatabase.CreateFolder("Assets", Path.GetFileName(Root));
            Check(AssetDatabase.GUIDToAssetPath(report.folderGuid) == Root, "Wrong folder");
            var left = Create("A");
            var right = Create("B");
            Create("Held");
            var go = new GameObject("Panel", typeof(MeshRenderer));
            try
            {
                go.GetComponent<MeshRenderer>().sharedMaterials = new[] { left, right };
                Check(PrefabUtility.SaveAsPrefabAsset(go, Panel) != null, "Save failed");
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
            AssetDatabase.SaveAssets();
            report.prefabGuid = GuidOf(Panel);
            report.left = GuidOf(Asset("A"));
            report.right = GuidOf(Asset("B"));
            report.reserved = GuidOf(Asset("Held"));
        }

        static void Observe(string stage, string first, string second)
        {
            AssetDatabase.ImportAsset(Panel, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            var slots = AssetDatabase.LoadAssetAtPath<GameObject>(Panel).GetComponent<MeshRenderer>().sharedMaterials;
            Check(slots.Length == 2 && slots[0] && slots[1] && GuidOf(Panel) == report.prefabGuid, "Missing prefab or slot");
            var row = new Observation {
                stage = stage, moves = report.steps.Count,
                first = Path.GetFileName(AssetDatabase.GUIDToAssetPath(report.left)),
                second = Path.GetFileName(AssetDatabase.GUIDToAssetPath(report.right)),
                slot0 = GuidOf(AssetDatabase.GetAssetPath(slots[0])),
                slot1 = GuidOf(AssetDatabase.GetAssetPath(slots[1])),
                occupied = GuidOf(Asset("Held"))
            };
            Check(row.slot0 == report.left && row.slot1 == report.right && row.occupied == report.reserved &&
                  row.first == first + ".mat" && row.second == second + ".mat", "Unexpected binding or path");
            foreach (var name in new[] { "A", "B", "T0", "T1", "Held" })
            {
                bool exists = name == first || name == second || name == "Held";
                Check(File.Exists(Asset(name)) == exists && File.Exists(Asset(name) + ".meta") == exists, "File/meta mismatch");
            }
            report.samples.Add(row);
        }

        static bool Taken(string name) => File.Exists(Asset(name)) || Directory.Exists(Asset(name)) ||
                                          File.Exists(Asset(name) + ".meta") || !string.IsNullOrEmpty(GuidOf(Asset(name)));

        static void Move(string from, string to, string guid)
        {
            Check(GuidOf(Asset(from)) == guid && !Taken(to), "Unexpected source or occupied destination");
            string error = AssetDatabase.MoveAsset(Asset(from), Asset(to));
            Check(string.IsNullOrEmpty(error), error);
            report.steps.Add(from + ">" + to);
        }

        static string Batch(string first, string second, bool inject = false)
        {
            if (StringComparer.OrdinalIgnoreCase.Equals(first, second)) return "duplicate";
            foreach (string target in new[] { first, second })
                if (target != "A" && target != "B" && Taken(target)) return "occupied";
            Check(!Taken("T0") && !Taken("T1"), "Temporary name collision");
            var undo = new Stack<Action>();
            void Apply(string from, string to, string guid)
            {
                Move(from, to, guid);
                undo.Push(() => Move(to, from, guid));
            }
            try
            {
                Apply("A", "T0", report.left);
                Apply("B", "T1", report.right);
                Apply("T0", first, report.left);
                if (inject)
                {
                    Observe("partial", first, "T1");
                    throw new InjectedFault();
                }
                Apply("T1", second, report.right);
                Observe("swapped", first, second);
                return "ok";
            }
            catch
            {
                while (undo.Count > 0) undo.Pop()();
                throw;
            }
        }

        public static void Run()
        {
            string run = Environment.GetEnvironmentVariable("GG_RENAME_RUN");
            string file = Environment.GetEnvironmentVariable("GG_RENAME_PATH");
            string phase = Environment.GetEnvironmentVariable("GG_RENAME_PHASE");
            Check(Application.isBatchMode && Guid.TryParseExact(run, "N", out _) &&
                  !string.IsNullOrEmpty(file), "Use tools/ci/rename_probe.py");
            if (phase == "fault")
            {
                Check(!File.Exists(file), "Stale trace");
                report = new Report { run = run, unity = Application.unityVersion };
                Setup();
                Observe("initial", "A", "B");
                Check(Batch("New", "new") == "duplicate", "Duplicate accepted");
                Observe("duplicate", "A", "B");
                Check(Batch("New", "Held") == "occupied", "Occupied name accepted");
                Observe("occupied", "A", "B");
                try { Batch("B", "A", true); }
                catch (InjectedFault) { Observe("restored", "A", "B"); }
                Check(report.samples.Count == 5, "Fault missed");
            }
            else
            {
                report = JsonUtility.FromJson<Report>(File.ReadAllText(file));
                Check(report.run == run && report.unity == Application.unityVersion &&
                      !string.IsNullOrEmpty(report.folderGuid) && GuidOf(Root) == report.folderGuid, "Wrong fixture");
                if (phase == "retry")
                {
                    Observe("recovered", "A", "B");
                    Check(Batch("B", "A") == "ok", "Swap rejected");
                }
                else
                {
                    Check(phase == "verify", "Unknown phase");
                    Observe("reopened", "B", "A");
                    report.cleaned = AssetDatabase.DeleteAsset(Root) && !Directory.Exists(Root) && !File.Exists(Root + ".meta");
                    Check(report.cleaned, "Temporary folder remains");
                }
            }
            File.WriteAllText(file, JsonUtility.ToJson(report, true));
        }
    }
}
