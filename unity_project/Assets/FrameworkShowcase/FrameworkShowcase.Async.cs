using System;
using System.Threading;
using System.Threading.Tasks;
using GGFramework.Demo.Orchestration;
using GGFramework.GGClient.Runtime;
using UnityEngine;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        private const int AsyncTab = 13;
        private readonly ClientTaskSlot asyncSlot = new ClientTaskSlot();
        private Batch visibleBatch, cancelledBatch;

        private void DrawAsyncPanel()
        {
            Heading("CsAsync · 任务编排", "GGClient 管理启动和页面生命周期，CsAsync 负责阶段内的任务顺序与并发。");
            GUILayout.Label(StartupData?.AsyncSummary ?? "从启动页选 Start offline + CsAsync，查看串行任务的交接结果。", textStyle);
            Button("返回启动页", ShowcaseUguiNavigation.ReturnToStartup);
            GUILayout.Space(12);
            Heading("Resources · 4 项任务，最多同时占用 2 个名额",
                "直接加载可观察分批返回。选择暂留后，等两个名额占满再切页，旧请求会迟到，新页只显示自己的结果。");
            Button("并行加载 4 项资源", () => StartBatch(false), !asyncSlot.Busy);
            Button("暂留首批回调", () => StartBatch(true), !asyncSlot.Busy);
            Button("切换主页 / 背包，取消旧批次并重新加载", SwitchAsyncPage,
                asyncSlot.Busy && visibleBatch?.Started == Batch.Limit && !visibleBatch.Release.Task.IsCompleted);
            var batch = visibleBatch;
            GUILayout.Label($"当前页 {CurrentPage.Name}   主线程 {Thread.CurrentThread.ManagedThreadId}", smallStyle);
            if (batch != null)
            {
                GUILayout.Label($"已启动 {batch.Started}/4    已返回 {batch.Finished}/4    峰值 {batch.Peak}/{Batch.Limit}", textStyle);
                if (batch.Error != null) GUILayout.Label(batch.Error, textStyle);
                if (batch.Results != null)
                {
                    GUILayout.Label($"UI 更新 {batch.Writes} 次 · 线程 {batch.UiThread}", textStyle);
                    foreach (string text in batch.Results) GUILayout.Label(text, smallStyle);
                }
            }
            var old = cancelledBatch;
            if (old != null)
                GUILayout.Label($"已取消 {old.Page} · 未启动 {4 - old.Started} 项 · 忽略迟到 {Volatile.Read(ref old.Late)} 次 · UI 更新 {old.Writes} 次", smallStyle);
        }

        private void CancelAsyncPage()
        {
            // ClientScope invalidates children before page cleanup, so the slot may already be empty.
            if (visibleBatch != null && visibleBatch.Results == null && visibleBatch.Error == null)
                cancelledBatch = visibleBatch;
            visibleBatch = null;
            asyncSlot.Cancel();
        }

        private void SwitchAsyncPage()
        {
            if (CurrentPage.Name == "Home") OpenInventory();
            else Back();
            StartBatch(false);
        }

        private void StartBatch(bool hold)
        {
            var scope = asyncSlot.Begin("CsAsync resources", pageScope);
            var batch = visibleBatch = new Batch(CurrentPage.Name, hold);
            scope.Defer("Deliver pending requests", () => batch.Release.TrySetResult(true));
            _ = ObserveAsync();

            async Task ObserveAsync()
            {
                try
                {
                    var run = new LimitedBatch("页面 · " + batch.Page, BatchPriority.Normal, 4, Batch.Limit);
                    batch.Schedule = run.SchedulePageReadAsync;
                    batch.Track = run.Track;
                    try
                    {
                        await run.RunAsync(this, ct => AsyncDemo.Provider.LoadAsync(this, batch, ct), scope.Cancellation);
                    }
                    finally { batch.Schedule = null; batch.Track = null; }
                    if (scope.IsCurrent) Log($"CsAsync · {batch.Page} 的 4 项资源已在主线程 {batch.UiThread} 发布。");
                }
                catch (OperationCanceledException) when (!scope.IsCurrent) { }
                catch (Exception error)
                {
                    if (scope.IsCurrent) Log(batch.Error = "CsAsync 加载失败 · " + error.Message);
                }
                finally { scope.Dispose(); }
            }
        }

        internal async Task VerifyAsyncPanel(Action<string> pass)
        {
            int main = Thread.CurrentThread.ManagedThreadId;
            void Check(bool ok, string name)
            {
                if (!ok) throw new InvalidOperationException(name);
                pass(name);
            }
            async Task WaitFor(Func<bool> ready)
            {
                double deadline = Time.realtimeSinceStartupAsDouble + 12;
                while (!ready())
                {
                    if (visibleBatch?.Error != null || Time.realtimeSinceStartupAsDouble > deadline)
                        throw new InvalidOperationException(visibleBatch?.Error ?? "CsAsync panel timed out");
                    await Awaitable.NextFrameAsync();
                }
            }

            Check(selected == AsyncTab && StartupData.AsyncSummary ==
                "读取 Config → 校验初始金币 → 准备大厅 · GGFramework developer showcase / 128",
                "CsAsync serial configuration reaches the selected lobby panel");
            StartBatch(true);
            var first = visibleBatch;
            await WaitFor(() => first.Started == Batch.Limit);
            Check(first.Finished == 0 && first.Peak == 2 && first.Writes == 0 && first.Page == "Home",
                "CsAsync holds exactly two of four resource slots");
            SwitchAsyncPage();
            var next = visibleBatch;
            await WaitFor(() => !asyncSlot.Busy && Volatile.Read(ref first.Late) == 2);
            Check(cancelledBatch == first && first.Started == 2 && first.Writes == 0 &&
                first.Results == null && next.Page == "Inventory" && CurrentPage.Name == next.Page,
                "CsAsync switching GGUI pages cancels queued work and ignores late results");
            Check(next.Started == 4 && next.Finished == 4 && next.Peak == 2 &&
                next.Results?.Length == 4 && next.Results[0] == "Inventory · 背包清单" &&
                next.Results[1].StartsWith("Config ·") && next.Results[2].StartsWith("StartupSettings ·") &&
                next.Results[3].StartsWith("EffectRecipes ·"),
                "CsAsync loads real text assets in input order");
            Check(next.Writes == 1 && next.UiThread == main,
                "CsAsync publishes once on the Unity main thread");
            StartBatch(true);
            var last = visibleBatch;
            await WaitFor(() => last.Started == 2);
            SelectShowcaseTab(0);
            await WaitFor(() => Volatile.Read(ref last.Late) == 2);
            Check(!asyncSlot.Busy && visibleBatch == null && last.Writes == 0 && last.Started == 2,
                "CsAsync leaving the tab cancels the page batch");
        }
    }
}
