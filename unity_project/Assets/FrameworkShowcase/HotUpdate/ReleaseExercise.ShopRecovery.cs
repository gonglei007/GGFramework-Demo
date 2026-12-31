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
        private static async Task ExerciseShopRecovery(string server, string root, List<string> passed, CancellationToken token)
        {
            foreach (var step in new[]
            {
                ("space", "Release shop blocks v2 before payload transfer on insufficient space"),
                ("digest", "Release shop reopens v1 offline and rejects a corrupt v2 catalog"),
                ("mismatch", "Release shop reopens after digest failure and refuses a verified wrong version"),
                ("broken", "Release shop rejects verified JSON with a dangling product reference"),
                ("prepare", "Release shop isolates a prepared v2 interrupted before selector commit"),
                ("commit", "Release shop restores v1 without pending candidates then activates v2"),
                ("loss", "Release shop reopens v2 with the matching Bundle Lua and product price"),
                ("recover", "Release shop recovers the entire v1 set offline when v2 JSON is missing"),
            })
            {
                int active = await ShopRecoveryStep(server, root, step.Item1, token);
                ShowcaseSmoke.Check(active == (step.Item1 == "commit" || step.Item1 == "loss" ? 2 : 1), step.Item2, passed);
            }
        }

        // Smoke runs reopen the store in one process. The Windows probe runs each step in a fresh Player.
        internal static async Task<int> ShopRecoveryStep(string server, string root, string phase,
            CancellationToken token, Action prepared = null)
        {
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
            bool interrupted = false;
            async Task<RewardContent> Prepare(ReleaseView files, CancellationToken ct)
            {
                ct.ThrowIfCancellationRequested();
                var candidate = RewardContent.Open(files, requireShop: true);
                if (phase != "prepare" || files.Version != "v2") return candidate;
                try
                {
                    if (!candidate.Matches(2) || !candidate.Shop.Matches(2))
                        throw new InvalidDataException("Unexpected v2 content at activation");
                    interrupted = true;
                    if (prepared != null)
                    {
                        prepared();
                        // The parent must terminate this Player before the selector can be committed.
                        await Task.Delay(TimeSpan.FromSeconds(90), ct);
                        throw new TimeoutException("No interruption from restart harness");
                    }
                    stop.Cancel();
                    return candidate;
                }
                catch { candidate.Dispose(); throw; }
            }

            using var manager = new HotUpdateManager<RewardContent>(root, "1.2.3",
                new[] { "table", "bundle", "asset" }, Prepare);
            var options = new UpdateOptions { Retries = 0, Concurrency = 1, AdaptiveConcurrency = false };
            void Verify(int version)
            {
                var active = manager.Active;
                if (active?.Files.Version != "v" + version || !active.Runtime.Matches(version) ||
                    !active.Runtime.Shop.Matches(version) || manager.IsMemoryOnly || manager.LastCleanupError != null ||
                    Directory.EnumerateDirectories(root).Any(dir => File.Exists(Path.Combine(dir, ".gg-pending"))))
                    throw new InvalidDataException("Inconsistent release at " + phase);
            }
            async Task Install(string version)
            {
                var url = new Uri(server + "hot-update/releases/release-sets/" + version + ".json");
                if (await manager.UpdateAsync(url, options, stop.Token) != UpdateStatus.Installed)
                    throw new InvalidDataException("Expected a new installation of " + version);
            }

            if (phase == "space") await Install("v1");
            else if (!await manager.RestoreAsync(token)) throw new InvalidDataException("Cannot restore at " + phase);
            Verify(phase == "loss" ? 2 : 1);
            var previous = manager.Active;
            switch (phase)
            {
                case "space":
                case "digest":
                case "mismatch":
                case "broken":
                    using (var origin = StartupUpdate.OpenOrigin(phase))
                    {
                        if (phase == "space") options.AvailableBytes = _ => 0;
                        try
                        {
                            await manager.UpdateAsync(origin.Endpoint, options, token);
                            throw new InvalidOperationException("Unexpected acceptance at " + phase);
                        }
                        catch (IOException e) when (phase == "space" && e.Message.Contains("Insufficient disk space") &&
                            origin.Bodies == 0 && origin.Count("/table/shop.json") == 0) { }
                        catch (IOException e) when (phase == "digest" && e.Message.EndsWith("shop.json") &&
                            origin.Count("/table/shop.json") == 1) { }
                        catch (InvalidDataException e) when (phase == "mismatch" && e.Message == "Shop and release versions differ" ||
                            phase == "broken" && e.Message.StartsWith("Invalid shop: ")) { }
                    }
                    break;
                case "prepare":
                    try { await Install("v2"); throw new InvalidOperationException("Interrupted candidate committed"); }
                    catch (OperationCanceledException) when (interrupted && stop.IsCancellationRequested) { }
                    token.ThrowIfCancellationRequested();
                    break;
                case "commit":
                    await Install("v2");
                    Verify(2);
                    return 2;
                case "loss":
                    string path = Path.Combine(previous.Files.DirectoryFor("table"), "shop.json");
                    File.Move(path, path + ".missing");
                    return 2;
                case "recover":
                    if (manager.RecoveryError == null || await manager.RollbackAsync(token))
                        throw new InvalidDataException("Expected recovery without a broken rollback");
                    break;
                default: throw new ArgumentException("Unknown recovery phase");
            }
            if (manager.Active != previous) throw new InvalidDataException("Replaced a live release at " + phase);
            Verify(1);
            return 1;
        }
    }
}
