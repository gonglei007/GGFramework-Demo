using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GGFramework.GGHotUpdate;

namespace GGFramework.Demo
{
    internal static partial class ReleaseExercise
    {
        private sealed class DownloadRuntime : IDisposable { public void Dispose() { } }

        private static async Task ExerciseDownloads(string root, List<string> passed, CancellationToken token, Action<long> transferred)
        {
            // Per operation high-water mark. Repeated notifications and mirror switches
            // alone cannot keep the watchdog alive. Both batches disable payload retries.
            Action<DownloadProgress> TrackBatch()
            {
                long high = 0;
                return progress =>
                {
                    if (progress.ReceivedBytes <= high) return;
                    transferred(progress.ReceivedBytes - high);
                    high = progress.ReceivedBytes;
                };
            }

            var random = new Random(400);
            byte[] Bytes(int size)
            {
                var bytes = new byte[size];
                random.NextBytes(bytes);
                return bytes;
            }
            byte[] big = Bytes(256 * 1024);
            string Dir(string name) => Path.Combine(root, name);
            HotUpdateManager<DownloadRuntime> Open(string name, params string[] groups) =>
                new HotUpdateManager<DownloadRuntime>(Dir(name), "1.2.3", groups,
                    (_, __) => Task.FromResult(new DownloadRuntime()));
            var noRetry = new UpdateOptions { Retries = 0 };
            async Task<bool> Fails(Task<UpdateStatus> update)
            {
                try { await update; return false; } catch (IOException) { return true; }
            }
            foreach (string mode in new[] { "drop", "ignore", "invalid-range" })
            {
                using var server = new TransferOrigin { Mode = "drop" };
                server.Publish("v1", server.Group("bundle", "v1", new Dictionary<string, byte[]> { ["main"] = big }));
                using (var interrupted = Open(mode, "bundle"))
                    if (!await Fails(interrupted.UpdateAsync(server.Endpoint, noRetry, token)) || interrupted.Active != null)
                        throw new InvalidDataException("Truncated body installed");
                server.Mode = mode;
                using var resume = Open(mode, "bundle");
                long confirmed = 0;
                DownloadProgress progress = null;
                var options = new UpdateOptions
                {
                    Retries = mode == "invalid-range" ? 1 : 0,
                    ReserveBytes = 0, AvailableBytes = _ => big.Length + big.Length / 2,
                    Confirm = (n, bytes, _) => { confirmed = bytes; return Task.FromResult(true); },
                    TransferProgress = value => progress = value
                };
                var status = await resume.UpdateAsync(server.Endpoint, options, token);
                bool verified = status == UpdateStatus.Installed && confirmed == big.Length / 2 &&
                    File.ReadAllBytes(Path.Combine(resume.Active.Files.DirectoryFor("bundle"), "main")).SequenceEqual(big);
                if (mode == "drop")
                    ShowcaseSmoke.Check(verified && server.LastRange == "bytes=131072-" &&
                        progress.ReceivedBytes == big.Length / 2 && progress.RemainingBytes == 0 &&
                        progress.SecondsRemaining == 0 && progress.BytesPerSecond > 0,
                        "Release download resumes a partial file across owners with exact byte progress", passed);
                if (mode == "drop")
                    ShowcaseSmoke.Check(verified && confirmed == big.Length / 2,
                        "Release download reserves only the remaining prefix growth and installation copy", passed);
                if (mode == "ignore")
                    ShowcaseSmoke.Check(verified && progress.ReceivedBytes == big.Length && server.Count("/bundle/main") == 2,
                        "Release download restarts safely when the origin ignores Range", passed);
                if (mode == "invalid-range")
                    ShowcaseSmoke.Check(verified && server.Count("/bundle/main") == 3 && server.LastRange == null,
                        "Release download discards a mismatched Content-Range before a fresh request", passed);
            }
            using (var server = new TransferOrigin { Mode = "unavailable" })
            {
                server.Publish("v1", server.Group("bundle", "v1", new Dictionary<string, byte[]> { ["main"] = big }),
                    server.Group("asset", "v1", new Dictionary<string, byte[]> { ["code"] = Bytes(1024) }));
                int confirmations = 0;
                long bytes = 0;
                var options = new UpdateOptions { Retries = 0, Confirm = (n, b, _) =>
                {
                    confirmations++; bytes = b; return Task.FromResult(true);
                }};
                using (var m = Open("reuse", "bundle", "asset"))
                    ShowcaseSmoke.Check(await Fails(m.UpdateAsync(server.Endpoint, options, token)) &&
                        confirmations == 1 && bytes == big.Length + 1024 && m.Active == null,
                        "Release download asks once for the full set and never activates a failed group", passed);
                server.Mode = "";
                using var next = Open("reuse", "bundle", "asset");
                options.CacheBytes = big.Length + 1024;
                await next.UpdateAsync(server.Endpoint, options, token);
                ShowcaseSmoke.Check(next.Active != null && confirmations == 2 && bytes == 1024 &&
                    server.Count("/bundle/main") == 1 && server.Count("/asset/code") == 2,
                    "Release download reuses verified objects after another group fails", passed);
            }

            using (var server = new TransferOrigin { Mode = "missing-first" })
            using (var manager = Open("missing-first", "asset"))
            {
                server.Publish("v1", server.Group("asset", "v1",
                    Enumerable.Range(0, 15).ToDictionary(i => "piece" + i, _ => Bytes(128))));
                ShowcaseSmoke.Check(await Fails(manager.UpdateAsync(server.Endpoint, new UpdateOptions { Concurrency = 1 }, token))
                    && server.Bodies == 1 && manager.Active == null,
                    "Release download stops dispatch when all sources of a required file fail", passed);
            }

            using (var server = new TransferOrigin { Mode = "deny-batch" })
            using (var manager = Open("deny-batch", "asset"))
            {
                var files = Enumerable.Range(0, 18).ToDictionary(i => "part" + i, _ => Bytes(512));
                server.Publish("v1", server.Group("asset", "v1", files));
                bool refused = false;
                try { await manager.UpdateAsync(server.Endpoint, new UpdateOptions { Concurrency = 2 }, token); }
                catch (UnauthorizedAccessException) { refused = true; }
                ShowcaseSmoke.Check(refused && manager.Active == null && server.Bodies <= 2,
                    "Release download cancels concurrent payloads and stops dispatch on 403", passed);
            }

            using (var server = new TransferOrigin { Mode = "alias" })
            using (var manager = Open("alias", "bundle", "asset"))
            {
                server.Publish("v1",
                    server.Group("bundle", "v1", new Dictionary<string, byte[]> { ["primary"] = big }),
                    server.Group("asset", "v1", new Dictionary<string, byte[]> { ["copy"] = big }));
                int planned = 0;
                var options = new UpdateOptions { Confirm = (n, b, _) => { planned = n; return Task.FromResult(true); } };
                ShowcaseSmoke.Check(await manager.UpdateAsync(server.Endpoint, options, token) == UpdateStatus.Installed &&
                    planned == 1 && server.Count("/bundle/primary") == 1 && server.Count("/asset/copy") == 1,
                    "Release download falls back to another group for the same digest", passed);
            }

            using (var server = new TransferOrigin { Mode = "slow" })
            using (var manager = Open("slow", "bundle"))
            {
                server.Publish("v1", server.Group("bundle", "v1", new Dictionary<string, byte[]> { ["main"] = big }));
                var options = new UpdateOptions { TimeoutSeconds = 1, Retries = 0, SessionTimeoutSeconds = 12 };
                ShowcaseSmoke.Check(await manager.UpdateAsync(server.Endpoint, options, token) == UpdateStatus.Installed &&
                    server.Bodies == 1, "Release download keeps a slow stream alive while it makes progress", passed);
            }

            foreach (var mode in new[] { "idle", "deadline" })
            {
                using var server = new TransferOrigin { Mode = mode };
                using var manager = Open(mode, "asset");
                server.Publish("v1", server.Group("asset", "v1", new Dictionary<string, byte[]> { ["code"] = big }));
                var options = new UpdateOptions { Retries = 0, TimeoutSeconds = mode == "idle" ? 1 : 10,
                    SessionTimeoutSeconds = mode == "idle" ? 12 : 1 };
                bool timedOut = false;
                try { await manager.UpdateAsync(server.Endpoint, options, token); }
                catch (IOException error)
                {
                    timedOut = mode == "deadline" ? error.InnerException is TimeoutException :
                        error.Message.Contains("Payload idle timeout");
                }
                ShowcaseSmoke.Check(timedOut && manager.Active == null,
                    mode == "deadline" ? "Release download enforces a shared session deadline" :
                    "Release download aborts a stalled response on inactivity", passed);
            }

            using (var server = new TransferOrigin { Mode = "drop" })
            {
                server.Publish("v1", server.Group("bundle", "v1", new Dictionary<string, byte[]> { ["main"] = big }));
                var options = new UpdateOptions { CacheBytes = 1024, PartialCacheBytes = big.Length, Retries = 0 };
                using (var first = Open("partial", "bundle"))
                    if (!await Fails(first.UpdateAsync(server.Endpoint, options, token))) throw new InvalidDataException();
                using var resumed = Open("partial", "bundle");
                ShowcaseSmoke.Check(await resumed.UpdateAsync(server.Endpoint, options, token) == UpdateStatus.Installed &&
                    server.LastRange == "bytes=131072-" && server.Bodies == 2,
                    "Release download keeps a resumable prefix larger than the blob budget", passed);
            }

            using (var server = new TransferOrigin { Mode = "parallel" })
            using (var manager = Open("parallel", "bundle"))
            {
                var files = Enumerable.Range(0, 8).ToDictionary(i => "item" + i, _ => Bytes(4096));
                files["alias"] = files["item0"];
                server.Publish("v1", server.Group("bundle", "v1", files));
                var low = new UpdateOptions { AvailableBytes = _ => 0 };
                ShowcaseSmoke.Check(await Fails(manager.UpdateAsync(server.Endpoint, low, token)) && server.Peak == 0,
                    "Release download checks disk space before requesting payloads", passed);
                var options = new UpdateOptions { Concurrency = 2, CacheBytes = 8192 };
                await manager.UpdateAsync(server.Endpoint, options, token);
                ShowcaseSmoke.Check(server.Peak == 2 && server.Count("/bundle/alias") + server.Count("/bundle/item0") == 1,
                    "Release download bounds concurrent transfers and deduplicates identical digests", passed);
                ShowcaseSmoke.Check(Directory.GetFiles(Path.Combine(Dir("parallel"), ".downloads"))
                    .Sum(f => new FileInfo(f).Length) <= 8192 && manager.Active != null,
                    "Release download trims its cache without removing live content", passed);
            }

            using (var server = new TransferOrigin { Mode = "budget" })
            using (var manager = Open("budget", "asset"))
            {
                server.Publish("v1", server.Group("asset", "v1", new Dictionary<string, byte[]> { ["code"] = big }));
                var options = new UpdateOptions { Retries = 5, RetryBudget = 1 };
                ShowcaseSmoke.Check(await Fails(manager.UpdateAsync(server.Endpoint, options, token)) &&
                    server.Count("/asset/code") == 2 && manager.Active == null,
                    "Release download shares the retry budget between status and digest errors", passed);
            }
            using (var server = new TransferOrigin { Mode = "outage" })
            using (var m = Open("outage", "asset"))
            {
                var files = Enumerable.Range(0, 50).ToDictionary(i => "sub/x" + i, i => Bytes(i + 8));
                server.Publish("v1", server.Group("asset", "v1", files, true));
                var options = new UpdateOptions { RetryBudget = 0, MirrorSwitchBudget = 1, TransferProgress = TrackBatch() };
                ShowcaseSmoke.Check(await m.UpdateAsync(server.Endpoint, options, token) == UpdateStatus.Installed &&
                    server.Count("/first/asset/files.txt") == 1 && files.Keys.All(k =>
                    server.Count("/first/asset/" + k) == 0 && server.Count("/asset/" + k) == 1),
                    "Release avoids a failed primary across fifty nested payloads with one mirror switch", passed);
            }

            using (var replica = new TransferOrigin { Mode = "missing" })
            using (var m = Open("lagging", "asset"))
            {
                var files = Enumerable.Range(0, 50).ToDictionary(i => "sub/x" + i, i => Bytes(i + 8));
                replica.Publish("v1", replica.Group("asset", "v1", files, true));
                var options = new UpdateOptions { Concurrency = 1, RetryBudget = 0, MirrorSwitchBudget = 2, TransferProgress = TrackBatch() };
                ShowcaseSmoke.Check(await m.UpdateAsync(replica.Endpoint, options, token) == UpdateStatus.Installed &&
                    files.Keys.Sum(k => replica.Count("/first/asset/" + k)) == 2 &&
                    files.Keys.All(k => replica.Count("/asset/" + k) == 1),
                    "Release repeated 404 responses cool a lagging replica across fifty payloads", passed);
            }

            foreach (string mode in new[] { "missing", "huge", "auth" })
            {
                using var server = new TransferOrigin { Mode = mode };
                using var manager = Open(mode, "asset");
                server.Publish("v1", server.Group("asset", "v1", new Dictionary<string, byte[]> { ["code"] = Bytes(1024) }, true));
                var options = new UpdateOptions { MaxBytes = 2048 };
                bool denied = false;
                try { await manager.UpdateAsync(server.Endpoint, options, token); }
                catch (UnauthorizedAccessException) { denied = true; }
                bool switched = server.Count("/first/asset/code") == 1 && server.Count("/asset/code") == 1 &&
                    manager.Active != null;
                if (mode == "auth")
                    ShowcaseSmoke.Check(denied && manager.Active == null && server.Count("/asset/code") == 0,
                        "Release download stops on authorization failure without trying another mirror", passed);
                if (mode == "huge")
                    ShowcaseSmoke.Check(switched, "Release download rejects an oversized response and uses a healthy mirror", passed);
                if (mode == "missing")
                    ShowcaseSmoke.Check(switched, "Release download changes mirrors immediately on 404", passed);
            }

            using (var server = new TransferOrigin())
            using (var manager = Open("archives", "table"))
            {
                var files = new Dictionary<string, byte[]> { ["base"] = big, ["small"] = new byte[16384] };
                server.Publish("v1", server.Group("table", "v1", files));
                await manager.UpdateAsync(server.Endpoint, noRetry, token);
                files["small"][0] = 1;
                var group = server.Group("table", "v2", files);
                server.Archive(group, null, "base", "small");
                server.Archive(group, "v1", "small");
                server.Publish("v2", group);
                UpdateResult result = null;
                await manager.UpdateAsync(server.Endpoint, noRetry, token, (_, r) => result = r);
                ShowcaseSmoke.Check(result.UsedDelta && server.Count("/table/delta.zip") == 1 &&
                    server.Count("/table/achieve.zip") == 0,
                    "Release download selects a smaller delta only for the matching base", passed);
                files["small"] = Bytes(1024);
                group = server.Group("table", "v3", files);
                server.Archive(group, null, "base", "small");
                server.Publish("v3", group);
                await manager.UpdateAsync(server.Endpoint, noRetry, token, (_, r) => result = r);
                ShowcaseSmoke.Check(!result.UsedArchive && result.Downloaded == 1 && server.Count("/table/achieve.zip") == 0,
                    "Release download fetches a small changed file instead of the full archive", passed);
                ShowcaseSmoke.Check(Directory.GetDirectories(Dir("archives")).Count(x =>
                    Guid.TryParseExact(Path.GetFileName(x), "N", out _)) == 2 &&
                    await manager.RollbackAsync(token) && manager.Active.Files.Version == "v2",
                    "Release download prunes old installations and retains a working rollback", passed);
            }
        }
    }
}
