using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Threading;
using UnityEngine;
using Path = System.IO.Path;

namespace GGFramework.Demo
{
    public static partial class ShowcaseSmoke
    {
        // Four loopback requests include three retry delays. Never extend on a frame tick alone.
        private static IEnumerator WaitForExhaustion(Func<int> requests, Func<bool> failed, Func<double> clock, bool package)
        {
            string trace = package ? "PackageRetryTiming" : "DownloadTiming";
            double window = package ? 25 : 22;
            double start = clock(), last = start, maxGap = 0, deadline = window;
            int observed = 0;
            while (true)
            {
                var now = clock();
                var elapsed = now - start;
                maxGap = Math.Max(maxGap, now - last);
                last = now;
                int count = requests();
                if (elapsed >= deadline || count > 4)
                    throw new TimeoutException($"[{trace}] exhausted retries: requests={count} " +
                        $"elapsed={elapsed:F3}s gap={maxGap:F3}s deadline={deadline:F3}s");
                if (count > observed)
                {
                    observed = count;
                    deadline = Math.Min(40, elapsed + window);
                    Debug.Log($"[{trace}] attempts={count} elapsed={elapsed:F3}s gap={maxGap:F3}s");
                }
                if (failed()) yield break;
                yield return null;
            }
        }

        private static IEnumerator ExerciseLegacyDownloadSystem(string bundleDirectory, List<string> passed)
        {
            string directory = Path.Combine(Application.temporaryCachePath, "GGFrameworkLegacyDownloads-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            var host = new GameObject("Legacy DownloadSystem probe");
            bool wasQuitting = SingletonLifetime.IsQuitting;
            var validator = ServicePointManager.ServerCertificateValidationCallback;
            try
            {
                using var server = new ShowcaseServer(bundleDirectory);
                var legacy = host.AddComponent<DownloadSystem>();
                Check(ReferenceEquals(ServicePointManager.ServerCertificateValidationCallback, validator),
                    "Legacy DownloadSystem leaves .NET certificate validation untouched", passed);

                string url = server.Address + "download-check/";
                string path = Path.Combine(directory, "payload.bin");
                File.WriteAllText(path, "previous");
                int mainThread = Thread.CurrentThread.ManagedThreadId;
                var progress = new List<float>();
                var totals = new List<int>();
                var handles = new List<DemoHttpRequestState>();
                string result = null;
                int completeCount = 0;
                bool onMainThread = true;
                var download = legacy.RequestDownload(url + "held", path,
                    value => { onMainThread &= Thread.CurrentThread.ManagedThreadId == mainThread; progress.Add(value); },
                    value => { onMainThread &= Thread.CurrentThread.ManagedThreadId == mainThread; totals.Add(value); },
                    value =>
                    {
                        onMainThread &= Thread.CurrentThread.ManagedThreadId == mainThread;
                        result = value;
                        completeCount++;
                    });
                download.Callback += (request, _) => handles.Add(request.State);
                try
                {
                    yield return Until(() => progress.Exists(value => value > 0 && value < 1) && HasPartialBytes(directory),
                        "Legacy DownloadSystem streaming progress");
                    Check(File.ReadAllText(path) == "previous" && download.State == DemoHttpRequestState.Processing,
                        "Legacy DownloadSystem reports progress while preserving the installed file", passed);
                }
                finally
                {
                    server.ReleaseHeldDownload();
                }

                yield return Until(() => download.State == DemoHttpRequestState.Finished, "Legacy DownloadSystem file commit");
                Check(result == url + "held" && completeCount == 1 && totals.Count == 1 &&
                    totals[0] == ShowcaseServer.DownloadFixtureSize && progress[progress.Count - 1] == 1 &&
                    handles.Count == 1 && handles[0] == DemoHttpRequestState.Finished && onMainThread &&
                    MatchesLargeFixture(path) && !HasParts(directory),
                    "Legacy DownloadSystem reports total bytes and completes once after committing the file", passed);

                File.WriteAllText(path, "previous");
                string secondPath = Path.Combine(directory, "second.bin");
                File.WriteAllText(secondPath, "other");
                int retryTotals = 0;
                int unexpectedSuccesses = 0;
                int abortEvents = 0;
                var abort = legacy.RequestDownload(url + "retry", path, null, _ => retryTotals++, _ => unexpectedSuccesses++);
                var clear = legacy.RequestDownload(url + "retry", secondPath, null, _ => retryTotals++, _ => unexpectedSuccesses++);
                abort.Callback += (request, _) => { if (request.State == DemoHttpRequestState.Aborted) abortEvents++; };
                clear.Callback += (request, _) => { if (request.State == DemoHttpRequestState.Aborted) abortEvents++; };
                // The failed responses have reached the client and it has already
                // removed the temporary files before entering the retry delay.
                yield return Until(() => retryTotals == 2 && !HasParts(directory), "Legacy DownloadSystem retry delay");
                abort.Abort();
                yield return Until(() => abort.State == DemoHttpRequestState.Aborted, "Legacy DownloadSystem handle cancellation");
                legacy.ClearDownLoad();
                Check(clear.State == DemoHttpRequestState.Aborted && abortEvents == 2 && unexpectedSuccesses == 0 &&
                    File.ReadAllText(path) == "previous" && File.ReadAllText(secondPath) == "other" && !HasParts(directory),
                    "Legacy DownloadSystem Abort and ClearDownLoad each notify cancellation once after cleanup", passed);

                int failureEvents = 0;
                var failed = legacy.RequestDownload(url + "failed", path, null, null, _ => unexpectedSuccesses++);
                failed.Callback += (request, _) => { if (request.State == DemoHttpRequestState.Error) failureEvents++; };
                yield return WaitForExhaustion(() => server.DownloadFailureRequests,
                    () => failed.State == DemoHttpRequestState.Error, () => Time.realtimeSinceStartupAsDouble, package: false);
                Check(failureEvents == 1 && failed.Exception != null && unexpectedSuccesses == 0 && completeCount == 1 &&
                    server.DownloadFailureRequests == 4 && server.DownloadRetryRequests == 2 && abortEvents == 2 &&
                    File.ReadAllText(path) == "previous" && !HasParts(directory),
                    "Legacy DownloadSystem failure preserves the original and cancelled retries never resend", passed);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
                SingletonLifetime.IsQuitting = wasQuitting;
                Directory.Delete(directory, true);
            }
        }
    }
}
