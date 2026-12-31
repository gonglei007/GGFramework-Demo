using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GGFramework.Demo.Orchestration;
using GGFramework.GGHotUpdate;
using UnityEngine;

namespace GGFramework.Demo
{
    // One record per startup request. Never keep callbacks, leases or a Unity owner in the lobby.
    internal sealed class StartupUpdate
    {
        private readonly Stopwatch clock = new Stopwatch();
        private string phase = "Waiting";
        private DownloadProgress transfer;
        internal string Backend { get; private set; }
        internal int Completed { get; private set; }
        internal bool RolledBack { get; private set; }
        internal long Received => transfer?.ReceivedBytes ?? 0;
        internal int Retries => transfer?.Retries ?? 0;
        internal string Version { get; private set; }
        internal ReleaseShop Shop { get; private set; }
        internal string Range { get; private set; }
        internal int CacheHits { get; private set; }
        internal int Requests { get; private set; }
        internal string PlanSummary { get; private set; }
        internal string Summary => $"{Backend} · {phase} · {Completed}/3 · {clock.Elapsed.TotalSeconds:F1}s" +
            $" · {Received} B received · {Retries} retries" +
            (transfer?.RemainingBytes >= 0 ? $" · {transfer.RemainingBytes} B left" : "") +
            (Range == null ? "" : $" · Range {Range}") +
            (PlanSummary == null ? "" : "\n" + PlanSummary);
        internal float Fraction => transfer?.PlannedBytes > 0
            ? Mathf.Clamp01(1f - (float)transfer.RemainingBytes / transfer.PlannedBytes) : 0f;

        internal async Task RunAsync(MonoBehaviour owner, CancellationToken token, params Func<Task>[] stages)
        {
            var provider = AsyncDemo.Provider;
            Backend = provider == null ? "Coroutine" : "CsAsync";
            clock.Start();
            try
            {
                if (provider != null) await provider.RunStagesAsync(owner, stages, token);
                else await StartupShowcase.DriveAsync(Serial(), CancellationToken.None);
                token.ThrowIfCancellationRequested();
            }
            catch (OperationCanceledException) { phase = "Cancelled"; throw; }
            catch { phase = "Failed"; throw; }
            finally { clock.Stop(); }

            // Match Waterfall's drain semantics even if cancellation happens between frames.
            IEnumerator Serial()
            {
                foreach (var stage in stages)
                {
                    token.ThrowIfCancellationRequested();
                    var pending = stage();
                    while (!pending.IsCompleted) yield return null;
                    pending.GetAwaiter().GetResult();
                }
            }
        }

        internal void Observe(UpdateOptions options, CancellationToken token)
        {
            options.ReviewPlan = (plan, cancellation) =>
            {
                cancellation.ThrowIfCancellationRequested();
                token.ThrowIfCancellationRequested();
                // Keep only the summary after handoff, never the per-file inventory.
                string Bytes(long n) => n >= 1048576 ? $"{n / 1048576.0:F1} MiB" : $"{n} B";
                int Count(FileChange kind) => plan.Files.Count(f => f.Change == kind);
                PlanSummary = $"新增 {Count(FileChange.Added)} · 修改 {Count(FileChange.Changed)} · 移除 {Count(FileChange.Removed)}" +
                    $" · 下载 {Bytes(plan.DownloadBytes)} · 需 {Bytes(plan.RequiredBytes)} / 可用 {Bytes(plan.AvailableBytes)}" +
                    $" · 可清理 {plan.Retired.Count} 版 ({Bytes(plan.ReclaimableBytes)})";
                if (plan.ShortfallBytes > 0)
                {
                    PlanSummary += $" · 缺 {Bytes(plan.ShortfallBytes)}";
                    // Only opt in if the retired installations could cover the shortfall.
                    // GGHotUpdate measures real free space again before any transfer.
                    if (plan.ReclaimableBytes >= plan.ShortfallBytes)
                        return Task.FromResult(PlanDecision.CleanRetiredAndProceed);
                }
                return Task.FromResult(PlanDecision.Proceed);
            };
            options.Progress = (name, _, __) =>
            {
                if (!token.IsCancellationRequested && clock.IsRunning)
                    phase = (Completed == 0 ? "Baseline" : "Candidate") + " / " + name;
            };
            options.TransferProgress = value =>
            {
                if (!token.IsCancellationRequested && clock.IsRunning) transfer = value;
            };
        }

        internal void Baseline(string version)
        {
            Version = version;
            PlanSummary = null;
            Completed = 1;
            transfer = null;
        }

        internal void Candidate(bool rollback)
        {
            RolledBack = rollback;
            Completed = 2;
            phase = "Read active release";
        }

        internal void Finish(string version, ReleaseShop shop)
        {
            Shop = shop;
            Completed = 3;
            Version = version;
            phase = (RolledBack ? "Rolled back to " : "Ready ") + version;
        }

        internal void Record(TransferOrigin origin)
        {
            Range = origin.ProbeRange;
            Requests = origin.Count("/asset/continuation.bin");
            CacheHits = origin.Count("/table/items.csv") == 0 ? 1 : 0;
        }

        internal const int Size = 512 * 1024;
        // Use the built sample files, with one deterministic extra payload large enough to interrupt.
        internal static TransferOrigin OpenOrigin(string mode)
        {
            var origin = new TransferOrigin { Mode = mode };
            try
            {
                ReleaseInfo Group(string name)
                {
                    var dir = Path.Combine(ShowcaseFiles.Root, "ShowcaseBundles", "Releases", name, "v2");
                    var files = new Dictionary<string, byte[]>();
                    foreach (string row in File.ReadAllLines(Path.Combine(dir, "files.txt")))
                    {
                        string path = row.Split('|')[0];
                        files.Add(path, File.ReadAllBytes(Path.Combine(dir, path)));
                    }
                    if (name == "table")
                    {
                        if (mode == "mismatch")
                            files["shop.json"] = File.ReadAllBytes(Path.Combine(dir, "..", "v1", "shop.json"));
                        if (mode == "broken")
                            files["shop.json"] = UnityEngine.Resources.Load<UnityEngine.TextAsset>("FrameworkShowcase/Shop/Broken").bytes;
                    }
                    if (name == "asset")
                    {
                        var bytes = new byte[Size];
                        new System.Random(mode == "changed" ? 52 : 51).NextBytes(bytes);
                        files.Add("continuation.bin", bytes);
                    }
                    var group = origin.Group(name, "v2", files);
                    // Corrupt the served bytes only after the manifest has been calculated.
                    if (name == "table" && mode == "digest") files["shop.json"][0] ^= 1;
                    return group;
                }
                origin.Publish("v2", Group("table"), Group("bundle"), Group("asset"));
                return origin;
            }
            catch { origin.Dispose(); throw; }
        }
    }
}
