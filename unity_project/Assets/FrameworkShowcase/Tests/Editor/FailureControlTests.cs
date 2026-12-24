using System;
using System.Diagnostics;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Pool;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace GGFramework.Demo.Tests
{
    // Editor-only fault injection. No switch for a broken policy in the shipping player.
    public sealed class FailureControlTests
    {
        static void Record(string name, string broken, string repaired, string expectedFault,
            string expectedGood, params string[] observations)
        {
            // Both twins see the same oracle. An unrelated failure must never count as detection.
            Assert.AreEqual(expectedFault, broken);
            Assert.AreNotEqual(expectedGood, broken);
            Assert.AreEqual(expectedGood, repaired);
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs"));
            Directory.CreateDirectory(dir);
            using var writer = new StreamWriter(Path.Combine(dir, name + ".txt"), false);
            writer.WriteLine("SUCCESS");
            writer.WriteLine($"PASS: {name} rejected {broken}");
            writer.WriteLine($"PASS: {name} accepted {repaired}");
            foreach (var row in observations) writer.WriteLine(row);
        }

        sealed class Subscriber
        {
            public int Calls;
            public void Refresh() => Calls++;
        }

        [Test]
        public void EventAfterExit()
        {
            string Run(bool unsubscribe)
            {
                var publisher = new UnityEvent();
                var screen = new Subscriber();
                int delivered = 0;
                publisher.AddListener(screen.Refresh);
                publisher.AddListener(() => delivered++);
                publisher.Invoke();
                Assert.AreEqual(1, screen.Calls);
                if (unsubscribe) publisher.RemoveListener(screen.Refresh);
                publisher.Invoke();
                Assert.AreEqual(2, delivered, "The surviving listener must still receive the event");
                return $"lateCalls={screen.Calls - 1}";
            }
            Record(nameof(EventAfterExit), Run(false), Run(true), "lateCalls=1", "lateCalls=0");
        }

        [Test]
        public void PoolReuse()
        {
            string Run(bool reset)
            {
                var pool = new ObjectPool<GameObject>(() => new GameObject("token"),
                    actionOnRelease: go => { if (reset) go.transform.localScale = Vector3.one; },
                    actionOnDestroy: go => Object.DestroyImmediate(go));
                var first = pool.Get();
                first.transform.localScale = Vector3.one * 3;
                pool.Release(first);
                var second = pool.Get();
                try
                {
                    Assert.AreSame(first, second);
                    return $"scale={second.transform.localScale.x}";
                }
                finally
                {
                    pool.Release(second);
                    pool.Clear();
                }
            }
            Record(nameof(PoolReuse), Run(false), Run(true), "scale=3", "scale=1");
        }

        [Test]
        public void ClosedPage()
        {
            string Run(bool guard)
            {
                var panel = new GameObject("Inventory");
                var payload = new TextAsset("old item");
                int generation = 1, ticket = generation, writes = 0, completions = 0;
                void Complete()
                {
                    completions++;
                    if (guard && ticket != generation)
                    {
                        Object.DestroyImmediate(payload);
                        return;
                    }
                    panel.name = payload.text;
                    writes++;
                }
                try
                {
                    // Explicit completion barrier: a close and reopen always precede delivery.
                    Action pending = Complete;
                    panel.SetActive(false);
                    generation++;
                    panel.SetActive(true);
                    pending();
                    Assert.AreEqual(1, completions);
                    Assert.AreEqual(guard ? "Inventory" : "old item", panel.name);
                    return $"writes={writes} holds={(payload ? 1 : 0)}";
                }
                finally
                {
                    if (payload) Object.DestroyImmediate(payload);
                    Object.DestroyImmediate(panel);
                }
            }
            Record(nameof(ClosedPage), Run(false), Run(true), "writes=1 holds=1", "writes=0 holds=0");
        }

        [Test]
        public void MixedRelease()
        {
            string Run(bool staged, string script)
            {
                var tableFile = Path.GetTempFileName();
                var scriptFile = Path.GetTempFileName();
                try
                {
                    File.WriteAllText(tableFile, "2");
                    File.WriteAllText(scriptFile, script);
                    var live = (table: "1", lua: "1");
                    string table = File.ReadAllText(tableFile);
                    if (!staged) live.table = table;
                    string lua = File.ReadAllText(scriptFile);
                    if (lua == table) live = (table, lua);
                    return $"table={live.table} script={live.lua}";
                }
                finally
                {
                    File.Delete(tableFile);
                    File.Delete(scriptFile);
                }
            }
            Assert.AreEqual("table=2 script=2", Run(true, "2"), "Rejecting every candidate is not a fix");
            Record(nameof(MixedRelease), Run(false, "corrupt"), Run(true, "corrupt"),
                "table=2 script=1", "table=1 script=1");
        }

        [Test]
        public void UiBatch()
        {
            const int size = 64;
            var cells = new Image[size];
            var root = new GameObject("grid", typeof(RectTransform));
            var state = new Color[size];
            int Measure(bool batch, out long ticks)
            {
                Array.Clear(state, 0, state.Length);
                foreach (var cell in cells) cell.color = Color.clear;
                int writes = 0;
                var clock = Stopwatch.StartNew();
                for (int i = 0; i < size; i++)
                {
                    state[i] = Color.green;
                    if (batch && i != size - 1) continue;
                    for (int j = 0; j < size; j++)
                    {
                        cells[j].color = state[j];
                        writes++;
                    }
                }
                clock.Stop();
                ticks = clock.ElapsedTicks;
                foreach (var cell in cells) Assert.AreEqual(Color.green, cell.color);
                return writes;
            }

            try
            {
                for (int i = 0; i < size; i++)
                {
                    var go = new GameObject("cell", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                    go.transform.SetParent(root.transform, false);
                    cells[i] = go.GetComponent<Image>();
                }
                Measure(false, out _);
                Measure(true, out _);
                long[] before = new long[8], after = new long[8];
                int broken = 0, repaired = 0;
                for (int i = 0; i < before.Length; i++)
                {
                    if (i % 2 == 0)
                    {
                        broken = Measure(false, out before[i]);
                        repaired = Measure(true, out after[i]);
                    }
                    else
                    {
                        repaired = Measure(true, out after[i]);
                        broken = Measure(false, out before[i]);
                    }
                    Assert.AreEqual(4096, broken);
                    Assert.AreEqual(64, repaired);
                }
                Record(nameof(UiBatch), $"writes={broken}", $"writes={repaired}", "writes=4096", "writes=64",
                    $"Hz {Stopwatch.Frequency}", "before " + string.Join(",", before), "after " + string.Join(",", after));
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
