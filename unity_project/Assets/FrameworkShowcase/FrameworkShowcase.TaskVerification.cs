using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        // Runs unchanged in Editor and Player with both schedulers. Gate delivery explicitly;
        // neither a cache hit nor Task.Run dispatch timing determines the admission order.
        private async Task VerifyTaskBudgetAsync(Action<string> passed)
        {
            var budget = BatchBudget.Shared;
            bool Idle() => budget.Active.Count == 0 && budget.Occupied == 0 && budget.Pending == 0;
            void Check(bool condition, string message)
            {
                if (!condition) throw new InvalidOperationException(message);
                passed(message);
            }
            async Task Until(Func<bool> predicate)
            {
                double end = Time.realtimeSinceStartupAsDouble + 10;
                while (!predicate())
                {
                    if (Time.realtimeSinceStartupAsDouble > end) throw new TimeoutException("Task admission stalled");
                    await Awaitable.NextFrameAsync();
                }
            }
            async Task Expect<T>(Task job) where T : Exception
            {
                try { await job; }
                catch (T) { return; }
                throw new InvalidOperationException("Missing " + typeof(T).Name);
            }

            await Until(Idle);
            SelectShowcaseTab(TasksTab);
            var race = DemonstrateAsync(false);
            await Until(() => budget.Active.Count == 3 && budget.Pending == 4);
            var first = budget.Active[0];
            var normal = budget.Active[1];
            var critical = budget.Active[2];
            Check(first.Running == 4 && first.Queued == 2 && normal.Started == 0 && critical.Started == 0 &&
                budget.Occupied == 4, "Tasks Three live resource batches share four global slots");
            releaseOne++;
            await Until(() => critical.Started == 1);
            Check(normal.Started == 0 && first.Completed == 1 && budget.Occupied == 4,
                "Tasks Critical work gets the next free slot without preemption");
            normal.Cancel();
            holdDemoReads = false;
            await race;
            Check(normal.Started == 0 && normal.Report.State == BatchState.Cancelled &&
                first.Completed == 6 && critical.Completed == 2 && Idle(),
                "Tasks Cancelling queued work leaves other batches intact");

            var exit = DemonstrateAsync(false);
            await Until(() => budget.Pending == 4);
            SelectShowcaseTab(0);
            await exit;
            await Until(Idle);
            Check(Idle() && demonstration == null, "Tasks Leaving the monitor cancels the entire demonstration");

            var instant = new LimitedBatch("立即回调", BatchPriority.Normal, 8, 2);
            await instant.DispatchAsync(this, (_, done) => { done(null); done(new Exception()); }, default);
            Check(instant.Completed == 8 && instant.Report.Duplicates == 8 && instant.Peak <= 2 && Idle(),
                "Tasks Synchronous duplicate completions settle each item once");

            var failed = new LimitedBatch("读取异常", BatchPriority.Normal, 5, 1);
            var error = new InvalidOperationException("Injected read error");
            try { await failed.DispatchAsync(this, (_, _) => throw error, default); }
            catch (InvalidOperationException caught) when (caught == error) { }
            Check(failed.Report.State == BatchState.Failed && failed.Started == 1 && Idle(),
                "Tasks A throwing reader stops the queue and preserves its error");

            using var cancel = new CancellationTokenSource();
            cancel.Cancel();
            var early = new LimitedBatch("提前取消", BatchPriority.Normal, 4, 2);
            await Expect<OperationCanceledException>(early.DispatchAsync(this, (_, done) => done(null), cancel.Token));
            Check(early.Started == 0 && early.Report.State == BatchState.Cancelled && Idle(),
                "Tasks Precancelled tokens issue no reads");

            var blocked = new LimitedBatch("占用预算", BatchPriority.Normal, 4, 4);
            var callbacks = new Queue<Action<Exception>>();
            var blocker = blocked.DispatchAsync(this, (_, done) => callbacks.Enqueue(done), default);
            await Until(() => callbacks.Count == 4);
            var waiting = new LimitedBatch("排队超时", BatchPriority.Normal, 2, 1, 150);
            await Expect<TimeoutException>(waiting.DispatchAsync(this, (_, done) => done(null), default));
            Check(waiting.Started == 0 && waiting.Report.State == BatchState.TimedOut &&
                budget.Occupied == 4 && budget.Pending == 0, "Tasks Timeout includes time waiting for admission");

            var order = new List<int>();
            Task Submit(int index) => new LimitedBatch("同级", BatchPriority.Normal, 1, 1)
                .DispatchAsync(this, (_, done) => { order.Add(index); done(null); }, default);
            var a = Submit(1);
            await Until(() => budget.Pending == 1);
            var b = Submit(2);
            await Until(() => budget.Pending == 2);
            callbacks.Dequeue()(null);
            await Task.WhenAll(a, b);
            Check(order.Count == 2 && order[0] == 1 && order[1] == 2 && budget.Occupied == 3,
                "Tasks Equal priorities preserve admission order");
            blocked.Cancel();
            await Expect<OperationCanceledException>(blocker);
            foreach (var late in callbacks) late(null);
            Check(blocked.Report.Late == 3 && blocked.Completed == 1 && Idle(),
                "Tasks Active cancellation ignores late completions without returning slots twice");

            var timeout = new LimitedBatch("执行超时", BatchPriority.Normal, 2, 1, 1000);
            Action<Exception> stale = null;
            await Expect<TimeoutException>(timeout.DispatchAsync(this, (_, done) => stale = done, default));
            var retry = new LimitedBatch("超时重试", BatchPriority.Normal, 1, 1);
            await retry.DispatchAsync(this, (_, done) => { stale(null); done(null); }, default);
            Check(timeout.Report.State == BatchState.TimedOut && timeout.Report.Late == 1 &&
                timeout.Completed == 0 && retry.Completed == 1 && retry.Report.Id != timeout.Report.Id && Idle(),
                "Tasks Timeout invalidates the old callback before retry");

            SelectShowcaseTab(ShopTab);
            BindShop(pauseAfter: 1, timeoutMs: 2500);
            var shop = ShopBatch;
            await Until(() => shop.Completed == 1 && shop.Leases.Count > 0);
            string icon = Catalog.Items[0].Id;
            await Until(() => ShopBatch == null && Idle());
            Check(shop.Report.State == BatchState.TimedOut && shop.Leases.Count == 0 &&
                shop.Icons.Count == 0 && IconHolds(icon) == 0,
                "Tasks Shop timeout returns partial group holds and pending leases");
            SelectShowcaseTab(0);

            var temp = new GameObject("Batch owner");
            var owner = temp.AddComponent<RoomPanel>();
            var lifetime = new LimitedBatch("销毁宿主", BatchPriority.Normal, 3, 1);
            var active = lifetime.DispatchAsync(owner, (_, _) => { }, default);
            await Until(() => lifetime.Running == 1);
            Destroy(temp);
            await Expect<OperationCanceledException>(active);
            Check(lifetime.Started == 1 && Idle(), "Tasks Destroying a host releases its active and queued work");

            int reads = 0;
            for (int round = 0; round < 32; round++)
            {
                var jobs = new Task[3];
                var slots = new Queue<Action<Exception>>();
                for (int j = 0; j < jobs.Length; j++)
                {
                    int limit = 1 << j;
                    var batch = new LimitedBatch("压力", (BatchPriority)j, 5, limit);
                    jobs[j] = batch.DispatchAsync(this, (_, done) =>
                    {
                        if (budget.Occupied > 4 || batch.Running > limit) throw new Exception("Budget exceeded");
                        slots.Enqueue(done);
                        reads++;
                    }, default);
                }
                var all = Task.WhenAll(jobs);
                while (!all.IsCompleted)
                {
                    await Until(() => slots.Count > 0 || all.IsCompleted);
                    while (slots.Count != 0) slots.Dequeue()(null);
                }
                await all;
                if (!Idle()) throw new Exception("Leaked batch at round " + round);
            }
            Check(reads == 480 && budget.Peak == 4 && Idle(),
                "Tasks 32 rounds of mixed limits complete 480 reads within budget");
            Check(budget.History.Count == BatchBudget.HistoryLimit &&
                budget.History[0].Id > first.Report.Id && !budget.History[0].Active,
                "Tasks Bounded history evicts old batches and retains no live owners");
        }
    }
}
