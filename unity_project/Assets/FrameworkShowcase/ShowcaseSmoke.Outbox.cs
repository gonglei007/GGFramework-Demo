using System;
using System.Collections.Generic;
using System.IO;
using GGFramework.Core.Persistence;
using GGFramework.GGNetwork.Outbox;
using UnityEngine;

namespace GGFramework.Demo
{
    public static partial class ShowcaseSmoke
    {
        [Serializable]
        private sealed class ReportSnapshot
        {
            public List<string> ids;
        }

        // Demo reports have unique IDs and a shared creation time. The host owns
        // serialization, storage scope and the decision to acknowledge each report.
        private static DurableOutbox<string> OpenReports(string path)
        {
            var file = new CompareExchangeTextFile(path);
            var expected = file.Read();
            var ids = expected == null ? new List<string>() : JsonUtility.FromJson<ReportSnapshot>(expected)?.ids;
            if (ids == null) throw new InvalidDataException("Missing report IDs.");
            return new DurableOutbox<string>(ids, 2, 60, id => id, _ => 0L, rows =>
            {
                var text = JsonUtility.ToJson(new ReportSnapshot { ids = new List<string>(rows) });
                file.Write(expected, text);
                expected = text;
            });
        }

        private static void ExerciseOutbox(List<string> passed)
        {
            var path = Path.Combine(Application.temporaryCachePath, "GGOutbox-" + Guid.NewGuid().ToString("N"));
            try
            {
                var queue = OpenReports(path);
                queue.Enqueue("a");
                var stale = OpenReports(path);
                queue.Enqueue("b");
                var first = queue.Head;
                queue.Resolve(first, false, 42);
                Check(queue.TryEnqueue("c") == EnqueueResult.Full && queue.RetryAt == 42 &&
                    OpenReports(path).Head == "a", "Outbox rejects overflow and keeps the durable head", passed);

                bool conflict = false;
                try { stale.Resolve(stale.Head, true, 0); }
                catch (IOException) { conflict = true; }
                Check(conflict && stale.Head == "a" && OpenReports(path).Count == 2,
                    "Outbox preserves pending reports on GGData write conflict", passed);

                // Only this disposable telemetry stream permits dropping old reports.
                Check(queue.EnqueueDroppingOldest("c", out var dropped) && dropped == "a" &&
                    queue.Head == "b" && queue.RetryAt == 0 && !queue.Resolve(first, true, 0),
                    "Outbox resets retry after explicit eviction and rejects stale ack", passed);
                var restored = OpenReports(path);
                Check(restored.Head == "b" && restored.Resolve(restored.Head, true, 0) &&
                    restored.Head == "c" && restored.Resolve(restored.Head, true, 0) &&
                    OpenReports(path).Count == 0, "Outbox restores FIFO and persists acknowledgements", passed);
            }
            finally
            {
                foreach (var suffix in new[] { "", ".tmp", ".backup", ".writer" })
                    File.Delete(path + suffix);
            }
        }
    }
}
