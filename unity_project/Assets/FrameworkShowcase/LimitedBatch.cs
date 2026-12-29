using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using GGFramework.Demo.Orchestration;
using UnityEngine;

namespace GGFramework.Demo
{
    // One run per instance. Both backends submit and deliver on the Unity thread.
    // The owner still decides what to retain, transfer or roll back.
    internal class LimitedBatch
    {
        private readonly IAsyncDemo scheduler = AsyncDemo.Provider;
        private readonly BatchBudget budget = BatchBudget.Shared;
        private readonly int timeoutMs;
        private CancellationTokenSource stop;
        private Exception failure;
        internal readonly BatchReport Report;
        internal readonly List<AsyncOperation> Requests = new();

        internal ResourceRequest Track(ResourceRequest request)
        {
            Requests.Add(request);
            return request;
        }
        public string Backend => Report.Backend;
        public int Total => Report.Total;
        public int Limit => Report.Limit;
        public int Started => Report.Started;
        public int Completed => Report.Completed;
        public int Peak => Report.Peak;
        public int Running => Report.Running;
        public int Queued => Total - Started; // Includes unstarted items after rollback.
        public float Progress => (float)Completed / Total;
        internal bool CanDeliver => Report.Active && stop != null && !stop.IsCancellationRequested;

        internal LimitedBatch(string name, BatchPriority priority, int count, int limit, int timeoutMs = 60000)
        {
            if (count < 1) throw new ArgumentOutOfRangeException(nameof(count));
            if (limit != 1 && limit != 2 && limit != 4) throw new ArgumentOutOfRangeException(nameof(limit));
            if (timeoutMs < 1) throw new ArgumentOutOfRangeException(nameof(timeoutMs));
            this.timeoutMs = timeoutMs;
            Report = new BatchReport { Name = name, Priority = priority, Total = count, Limit = limit,
                Backend = scheduler == null ? "Coroutine" : "CsAsync" };
        }

        internal void Cancel() => Abort(new OperationCanceledException());

        private void Abort(Exception error)
        {
            if (stop == null || !Report.Active) return;
            failure = error;
            budget.Close(this, error is TimeoutException ? BatchState.TimedOut :
                error is OperationCanceledException ? BatchState.Cancelled : BatchState.Failed);
            stop.Cancel();
        }

        internal Task DispatchAsync(MonoBehaviour owner, Action<int, Action<Exception>> read,
            CancellationToken token)
        {
            void Submit(int index, Action<Exception> done) =>
                Enqueue(finish => read(index, finish), done);

            return RunAsync(owner, ct => scheduler != null
                ? scheduler.RunLimitedAsync(owner, Total, Limit, Submit, ct)
                : RunCoroutines(owner, Submit, ct), token);
        }

        internal async Task RunAsync(MonoBehaviour owner, Func<CancellationToken, Task> schedule,
            CancellationToken token)
        {
            if (Report.Id != 0) throw new InvalidOperationException("A batch can only be dispatched once.");
            using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token, owner.destroyCancellationToken);
            stop = lifetime;
            budget.Register(this);
            try
            {
                lifetime.Token.ThrowIfCancellationRequested();
                var deadline = Task.Delay(timeoutMs, lifetime.Token);
                var work = schedule(lifetime.Token);
                if (await Task.WhenAny(work, deadline) == deadline && !work.IsCompleted && CanDeliver)
                    Abort(new TimeoutException(Report.Name + " 超时"));
                await work;
                lifetime.Token.ThrowIfCancellationRequested();
                if (Completed != Total) throw new InvalidOperationException("Batch returned before delivery.");
                budget.Close(this, BatchState.Succeeded);
            }
            catch (Exception error)
            {
                Abort(error);
                if (failure != null && failure != error) throw failure;
                throw;
            }
            finally
            {
                stop = null;
                lifetime.Cancel(); // Disarm the deadline even on synchronous success.
            }
        }

        // The optional page demo keeps CollectAsync's ordered results, with the same
        // admission policy as RunLimitedAsync. Queued reads never start after cancellation.
        internal async Task<string> SchedulePageReadAsync(Func<Task<string>> read)
        {
            if (!CanDeliver) throw new OperationCanceledException();
            var result = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var registration = stop.Token.Register(() => result.TrySetCanceled());
            Enqueue(finish => _ = Read(finish), _ => { });
            return await result.Task;

            async Task Read(Action<Exception> finish)
            {
                try
                {
                    string value = await read();
                    finish(null);
                    result.TrySetResult(value);
                }
                catch (Exception error) { finish(error); }
            }
        }

        internal void Enqueue(Action<Action<Exception>> read, Action<Exception> done)
        {
            budget.Submit(this, () =>
            {
                Report.State = BatchState.Running;
                Report.Started++;
                Report.Peak = Math.Max(Peak, Running);
                bool delivered = false;
                void Finish(Exception error)
                {
                    if (delivered) { Report.Duplicates++; return; }
                    delivered = true;
                    if (!CanDeliver) { Report.Late++; return; }
                    if (error != null) { Abort(error); return; }
                    Report.Completed++;
                    budget.Release();
                    done(null);
                }
                try { read(Finish); }
                catch (Exception error) { Finish(error); }
            });
        }

        private async Task RunCoroutines(MonoBehaviour owner, Action<int, Action<Exception>> submit,
            CancellationToken token)
        {
            var finished = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var registration = token.Register(() => finished.TrySetCanceled(token));
            owner.StartCoroutine(Schedule());
            await finished.Task;

            IEnumerator Schedule()
            {
                int submitted = 0;
                while (!finished.Task.IsCompleted && submitted < Total)
                {
                    // Waiting for global admission also occupies a local worker.
                    if (submitted - Completed >= Limit) { yield return null; continue; }
                    submit(submitted++, error =>
                    {
                        if (error != null) finished.TrySetException(error);
                        else if (Completed == Total) finished.TrySetResult(true);
                    });
                }
            }
        }
    }
}
