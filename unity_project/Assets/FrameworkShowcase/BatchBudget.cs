using System;
using System.Collections.Generic;
using UnityEngine;

namespace GGFramework.Demo
{
    internal enum BatchPriority { Background, Normal, Critical }
    internal enum BatchState { Queued, Running, Succeeded, Failed, Cancelled, TimedOut }

    // Only scalar diagnostics survive a batch. Never retain an owner, asset, callback or token in history.
    internal sealed class BatchReport
    {
        internal int Id, Total, Limit, Started, Completed, Peak, Late, Duplicates;
        internal string Name, Backend;
        internal BatchPriority Priority;
        internal BatchState State;
        internal double Start, End;
        internal bool Active => State is BatchState.Queued or BatchState.Running;
        internal int Running => Active ? Started - Completed : 0;
        internal int Queued => Active ? Total - Started : 0;
        internal double Seconds => (Active ? Time.realtimeSinceStartupAsDouble : End) - Start;
    }

    // Unity thread only. Per-batch workers request admission here *before* issuing a read.
    // Never interrupt running work for priority. Within a priority, admit in submission order.
    internal sealed class BatchBudget
    {
        internal const int Capacity = 4, HistoryLimit = 24;
        internal static BatchBudget Shared { get; private set; } = new();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => Shared = new();

        private readonly List<LimitedBatch> active = new();
        private readonly List<BatchReport> history = new();
        private readonly List<(LimitedBatch batch, Action start)> waiting = new();
        private bool pumping;
        private int nextId;
        internal IReadOnlyList<LimitedBatch> Active => active;
        internal IReadOnlyList<BatchReport> History => history;
        internal int Occupied { get; private set; }
        internal int Peak { get; private set; }
        internal int Draining { get; private set; }
        internal int Pending => waiting.Count;

        internal void Register(LimitedBatch batch)
        {
            batch.Report.Id = ++nextId;
            batch.Report.Start = Time.realtimeSinceStartupAsDouble;
            active.Add(batch);
        }

        internal void Submit(LimitedBatch batch, Action start)
        {
            if (!batch.CanDeliver) return;
            waiting.Add((batch, start));
            Pump();
        }

        private void Pump()
        {
            if (pumping) return; // Immediate completions and cancellation can re-enter.
            pumping = true;
            try
            {
                while (Occupied < Capacity && waiting.Count != 0)
                {
                    int best = 0;
                    for (int i = 1; i < waiting.Count; i++)
                        if (waiting[i].batch.Report.Priority > waiting[best].batch.Report.Priority) best = i;
                    var item = waiting[best];
                    waiting.RemoveAt(best);
                    if (!item.batch.CanDeliver) continue;
                    Occupied++;
                    Peak = Math.Max(Peak, Occupied);
                    item.start();
                }
            }
            finally { pumping = false; }
        }

        internal void Release()
        {
            Occupied--;
            Pump();
        }

        private void Drained(AsyncOperation _)
        {
            Draining--;
            Release();
        }

        internal void Close(LimitedBatch batch, BatchState state)
        {
            var report = batch.Report;
            // Unity cannot cancel Resources.LoadAsync. Retain its admission until the
            // operation actually finishes, without retaining the batch or its owner.
            foreach (var read in batch.Requests)
            {
                if (read.isDone) continue;
                Draining++;
                read.completed += Drained;
                Occupied++;
            }
            batch.Requests.Clear();
            Occupied -= report.Running;
            report.State = state;
            report.End = Time.realtimeSinceStartupAsDouble;
            active.Remove(batch);
            waiting.RemoveAll(item => item.batch == batch);
            if (history.Count == HistoryLimit) history.RemoveAt(0);
            history.Add(report);
            Pump();
        }
    }
}
