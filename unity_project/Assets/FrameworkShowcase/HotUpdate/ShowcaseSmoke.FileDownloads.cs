using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using GGFramework.GGNetwork.Transport;
using UnityEngine;
using Path = System.IO.Path;

namespace GGFramework.Demo
{
    public static partial class ShowcaseSmoke
    {
        private static IEnumerator ExerciseFileDownloads(string bundleDirectory, List<string> passed)
        {
            string directory = Path.Combine(Application.temporaryCachePath, "GGFrameworkDownloads-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                using var server = new ShowcaseServer(bundleDirectory);
                using var owner = new FileDownloadClient(maxRetries: 1, retryDelaySeconds: .75);
                const int singleAttemptTimeout = 25;
                using var singleAttempt = new FileDownloadClient(timeoutSeconds: singleAttemptTimeout, maxRetries: 0);
                string url = server.Address + "download-check/";
                string path = Path.Combine(directory, "payload.bin");
                string completed = null;

                var large = owner.Download(url + "large", path, complete: value => completed = value);
                yield return Until(() => large.IsDone, "Large file download");
                Check(completed == url + "large" && MatchesLargeFixture(path) && !HasParts(directory),
                    "File download streams and commits the complete large payload", passed);

                File.WriteAllText(path, "last-good");
                int cancelledCompletions = 0;
                var held = owner.Download(url + "held", path, complete: _ => cancelledCompletions++);
                yield return Until(() => HasPartialBytes(directory), "Active download writing to disk");
                Check(held.Cancel(), "Active file download accepted cancellation", passed);
                yield return Until(() => held.IsDone, "Active download cleanup");
                server.ReleaseHeldDownload();
                Check(held.IsCancellationRequested && File.ReadAllText(path) == "last-good" &&
                    !HasParts(directory) && cancelledCompletions == 0,
                    "File download cancels an active transfer and removes its temporary file", passed);

                var retry = owner.Download(url + "retry", path, complete: _ => cancelledCompletions++);
                yield return Until(() => retry.IsWaitingToRetry, "File download retry wait");
                Check(retry.Cancel(), "Waiting file download accepted cancellation", passed);
                yield return Until(() => retry.IsDone, "Waiting download cleanup");
                yield return new WaitForSecondsRealtime(1f);
                Check(retry.IsCancellationRequested && server.DownloadRetryRequests == 1 && !HasParts(directory) &&
                    File.ReadAllText(path) == "last-good" && cancelledCompletions == 0,
                    "File download cancels during retry wait without another request", passed);

                completed = "pending";
                int failureCallbacks = 0, responseLength = -1;
                var failed = singleAttempt.Download(url + "failed", path, total: length => responseLength = length,
                    complete: value => { failureCallbacks++; completed = value; });
                // Allow the transport deadline plus driver cleanup. A timeout alone must not pass for the fixture's 404.
                yield return Until(() => failed.IsDone, "Failed file download cleanup", singleAttemptTimeout + 5);
                Check(server.DownloadFailureRequests == 1 && responseLength == 0 && failureCallbacks == 1 &&
                    completed == null && !HasParts(directory) && File.ReadAllText(path) == "last-good",
                    "File download failure preserves the original file and removes its temporary file", passed);

                var exiting = owner.Download(url + "exit", path, complete: _ => cancelledCompletions++);
                yield return Until(() => HasPartialBytes(directory), "Download active before closing its owner");
                string separatePath = Path.Combine(directory, "separate.bin");
                string independentResult = null;
                var independent = singleAttempt.Download(url + "small", separatePath, complete: value => independentResult = value);
                owner.Dispose();
                Check(exiting.IsDone && exiting.IsCancellationRequested && !HasParts(directory) &&
                    File.ReadAllText(path) == "last-good", "File download owner disposes its active transfer", passed);
                server.ReleaseExitingDownload();

                using var reopened = new FileDownloadClient(maxRetries: 0);
                completed = null;
                var resumed = reopened.Download(url + "small", path, complete: value => completed = value);
                yield return Until(() => resumed.IsDone && independent.IsDone, "New and independent download owners");
                Check(completed == url + "small" && independentResult == url + "small" &&
                    File.ReadAllText(path) == "downloaded" && File.ReadAllText(separatePath) == "downloaded" &&
                    !HasParts(directory) && cancelledCompletions == 0,
                    "File download owner closes independently and can reopen the same destination", passed);
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        private static bool HasParts(string directory) => Directory.GetFiles(directory, ".ggdownload-*.part").Length != 0;

        private static bool HasPartialBytes(string directory)
        {
            foreach (string file in Directory.GetFiles(directory, ".ggdownload-*.part"))
                if (new FileInfo(file).Length > 0) return true;
            return false;
        }

        private static bool MatchesLargeFixture(string path)
        {
            using var stream = File.OpenRead(path);
            if (stream.Length != ShowcaseServer.DownloadFixtureSize) return false;

            using var sha256 = SHA256.Create();
            string hash = BitConverter.ToString(sha256.ComputeHash(stream)).Replace("-", "");
            return hash == "F8A08091132A297AD7F53B3A7683B05FBF460789FA38DC82527810E5E805D872";
        }
    }
}
