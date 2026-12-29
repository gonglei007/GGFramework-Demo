using System;
using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using GGFramework.Demo.Orchestration;
using UnityEngine;

namespace GGFramework.Demo
{
    // Both adapters dispatch on the Unity thread. A slot belongs to the read until delivery,
    // including any diagnostic pause. Only the caller decides what to retain or roll back.
    internal abstract class LimitedBatch
    {
        private readonly IAsyncDemo scheduler = AsyncDemo.Provider;
        public string Backend => scheduler == null ? "Coroutine" : "CsAsync";
        public int Total { get; }
        public int Limit { get; }
        public int Started { get; private set; }
        public int Completed { get; private set; }
        public int Peak { get; private set; }
        public int Running => Started - Completed;
        public int Queued => Total - Started;
        public float Progress => (float)Completed / Total;

        protected LimitedBatch(int count, int limit)
        {
            if (count < 1) throw new ArgumentOutOfRangeException(nameof(count));
            if (limit != 1 && limit != 2 && limit != 4) throw new ArgumentOutOfRangeException(nameof(limit));
            Total = count;
            Limit = limit;
        }

        internal async Task DispatchAsync(MonoBehaviour owner, Action<int, Action<Exception>> read,
            CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            bool stopped = false;
            void Start(int index, Action<Exception> done)
            {
                if (stopped || token.IsCancellationRequested) { done(new OperationCanceledException(token)); return; }
                Started++;
                Peak = Math.Max(Peak, Running);
                bool delivered = false;
                void Finish(Exception error)
                {
                    if (delivered) return;
                    delivered = true;
                    Completed++;
                    if (error != null) stopped = true;
                    done(error);
                }
                try { read(index, Finish); }
                catch (Exception error) { Finish(error); }
            }

            if (scheduler != null)
            {
                await scheduler.RunLimitedAsync(owner, Total, Limit, Start, token);
                return;
            }

            var finished = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var registration = token.Register(() => finished.TrySetCanceled(token));
            owner.StartCoroutine(Schedule());
            await finished.Task;

            IEnumerator Schedule()
            {
                while (!finished.Task.IsCompleted && Started < Total)
                {
                    if (Running >= Limit) { yield return null; continue; }
                    Start(Started, error =>
                    {
                        if (error != null) finished.TrySetException(error);
                        else if (Completed == Total) finished.TrySetResult(true);
                    });
                }
            }
        }
    }
}
