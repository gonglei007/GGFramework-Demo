using System;
using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        private const int TasksTab = 15;
        private CancellationTokenSource demonstration;
        private bool holdDemoReads;
        private int releaseOne;
        private bool showOlder;

        private void DrawTasks()
        {
            var budget = BatchBudget.Shared;
            Heading("异步任务监控", "大厅预加载、商店、切场与页面共享名额。空位优先分给关键任务，同级按申请顺序执行。");
            if (StartupData?.UpdateSummary != null)
                GUILayout.Label("启动热更新 · " + StartupData.UpdateSummary, smallStyle);
            int queued = 0;
            foreach (var batch in budget.Active) queued += batch.Queued;
            GUILayout.Label($"{(Orchestration.AsyncDemo.Provider == null ? "Unity 协程" : "CsAsync")}    " +
                $"全局占用 {budget.Occupied}/{BatchBudget.Capacity}    等待读取结束 {budget.Draining}    峰值 {budget.Peak}    排队 {queued}    活动批次 {budget.Active.Count}", textStyle);
            GUILayout.BeginHorizontal();
            Button("演练并发竞争", () => _ = DemonstrateAsync(false), demonstration == null);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Button("演练 3 秒超时", () => _ = DemonstrateAsync(true), demonstration == null);
#endif
            Button("放行一项", () => releaseOne++, holdDemoReads);
            Button("全部放行", () => holdDemoReads = false, holdDemoReads);
            Button("取消演练", CancelDemonstration, demonstration != null);
            GUILayout.EndHorizontal();
            GUILayout.Label("演练会暂留真实读取结果。等三批都出现后放行一项，观察关键批次先获得空位。离开此页自动取消演练。", smallStyle);
            LimitedBatch cancel = null;
            foreach (var batch in budget.Active)
            {
                GUILayout.BeginHorizontal();
                DrawBatch(batch.Report);
                Button("取消本批", () => cancel = batch);
                GUILayout.EndHorizontal();
            }
            cancel?.Cancel();
            int failed = 0, timeout = 0, cancelled = 0, late = 0, duplicates = 0;
            foreach (var item in budget.History)
            {
                if (item.State == BatchState.Failed) failed++;
                if (item.State == BatchState.TimedOut) timeout++;
                if (item.State == BatchState.Cancelled) cancelled++;
                late += item.Late;
                duplicates += item.Duplicates;
            }
            GUILayout.Space(8);
            GUILayout.Label($"最近 {budget.History.Count} 批    失败 {failed}    超时 {timeout}    取消 {cancelled}    迟到 {late}    重复 {duplicates}", textStyle);
            showOlder = GUILayout.Toggle(showOlder, "展开全部历史（最多 24 批）");
            for (int i = budget.History.Count - 1; i >= Math.Max(0, budget.History.Count - (showOlder ? BatchBudget.HistoryLimit : 4)); i--)
                DrawBatch(budget.History[i]);
        }

        private void DrawBatch(BatchReport item)
        {
            string priority = item.Priority switch
            {
                BatchPriority.Critical => "关键", BatchPriority.Normal => "普通", _ => "后台"
            };
            string state = item.State switch
            {
                BatchState.Queued => "等待", BatchState.Running => "执行中", BatchState.Failed => "失败",
                BatchState.TimedOut => "超时", BatchState.Cancelled => "已取消", _ => "已完成"
            };
            GUILayout.Label($"#{item.Id}  {item.Name} · {priority} · {state}    {item.Completed}/{item.Total}    " +
                $"执行 {item.Running}  排队 {item.Queued}  峰值 {item.Peak}/{item.Limit}    {item.Seconds:F2}s    迟到 {item.Late}", smallStyle);
        }

        private void CancelDemonstration() => demonstration?.Cancel();

        private async Task DemonstrateAsync(bool timeout)
        {
            using var source = new CancellationTokenSource();
            demonstration = source;
            holdDemoReads = true;
            releaseOne = 0;
            try
            {
                var first = new LimitedBatch("演练 · 图标", BatchPriority.Background, 6, 4, timeout ? 3000 : 60000);
                var icons = Run(first, "Shop/Shield");
                if (!timeout)
                {
                    while (first.Running < 4 && !icons.IsCompleted) await Awaitable.NextFrameAsync(source.Token);
                    if (!icons.IsCompleted)
                    {
                        await Task.WhenAll(icons,
                            Run(new LimitedBatch("演练 · 页面", BatchPriority.Normal, 2, 2), "Shop/Star"),
                            Run(new LimitedBatch("演练 · 切场", BatchPriority.Critical, 2, 2), "Shop/Crystal"));
                    }
                }
                await icons;
            }
            catch (OperationCanceledException) { }
            catch (Exception error) { if (!disposed) Log(error.Message); }
            finally
            {
                holdDemoReads = false;
                demonstration = null;
            }

            Task Run(LimitedBatch batch, string path) => batch.DispatchAsync(this, (_, done) =>
                StartCoroutine(Deliver(batch, batch.Track(Resources.LoadAsync<Texture2D>(ResourceFolder + "/" + path)), done)), source.Token);
        }

        private IEnumerator Deliver(LimitedBatch batch, ResourceRequest request, Action<Exception> done)
        {
            yield return request;
            while (batch.CanDeliver && holdDemoReads && releaseOne == 0) yield return null;
            if (batch.CanDeliver && releaseOne > 0) releaseOne--;
            done(request.asset ? null : new InvalidOperationException("演练资源缺失"));
        }
    }
}
