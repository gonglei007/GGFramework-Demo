using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GGFramework.GGHotUpdate;
using GGFramework.GGLua;
using Loxodon.Framework.Bundles;
using UnityEngine;
using Path = System.IO.Path;

namespace GGFramework.Demo
{
    internal static partial class ReleaseExercise
    {
        // Read the three values from one owned runtime. No live table, Bundle or VM is modified during preparation.
        private sealed class RewardContent : IDisposable
        {
            internal static readonly ToLuaCode<RewardVm> Adapter = new ToLuaCode<RewardVm>("showcase-1", path => new RewardVm(path), patch =>
            {
                patch.AddHotfixLuaFile("Reward", "Hotfix/Reward_HF.lua");
                if (!patch.HasPatch("Reward", "Grant")) throw new InvalidDataException("Missing Lua patch");
            });
            private LuaPatchSession<RewardVm> lua;
            private int coins;
            private string payload;
            internal bool Closed { get; private set; }
            internal int StartupReward { get; private set; }
            internal int Coins => coins;
            internal ReleaseShop Shop { get; private set; }
            internal string Payload => payload;
            internal int Grant(int amount) => Convert.ToInt32(lua.Active.CallPatch("Reward", "Grant", amount));

            internal static RewardContent Open(ReleaseView files, bool requireShop = false)
            {
                var runtime = new RewardContent();
                try
                {
                    var rows = File.ReadAllLines(Path.Combine(files.DirectoryFor("table"), "items.csv"));
                    if (rows.Length != 2 || rows[0] != "id,coins" || !rows[1].StartsWith("1,", StringComparison.Ordinal) ||
                        !int.TryParse(rows[1].Substring(2), out runtime.coins))
                        throw new InvalidDataException("Unsupported reward table");

                    string version = files.GroupVersion("bundle");
                    string directory = files.DirectoryFor("bundle");
                    string name = ShowcaseHotUpdateFixture.BundleName(version);
                    var manifest = BundleManifest.Parse(File.ReadAllText(Path.Combine(directory, BundleSetting.ManifestFilename)));
                    var entry = manifest?.GetAll()?.SingleOrDefault();
                    if (manifest?.Version != version || entry == null || entry.Name != name || entry.Filename != name ||
                        entry.Dependencies?.Length > 0 || new FileInfo(Path.Combine(directory, name)).Length != entry.FileSize)
                        throw new InvalidDataException("Unexpected reward Bundle manifest");
                    var bundle = AssetBundle.LoadFromFile(Path.Combine(directory, name));
                    if (!bundle) throw new InvalidDataException("Cannot open reward Bundle");
                    try
                    {
                        var asset = bundle.LoadAsset<TextAsset>(ShowcaseHotUpdateFixture.AssetPath(version));
                        if (!asset) throw new InvalidDataException("Missing reward payload");
                        runtime.payload = asset.text.Trim();
                    }
                    finally { bundle.Unload(true); }

                    runtime.lua = Adapter.Open(files);
                    // The Demo's Grant is a pure rule. Execute it in the isolated VM before commit.
                    try { runtime.StartupReward = runtime.Grant(7); }
                    catch (OverflowException error) { throw new InvalidDataException("Invalid reward result", error); }
                    if (runtime.StartupReward < 0) throw new InvalidDataException("Negative reward");
                    if (requireShop)
                        runtime.Shop = ReleaseShop.Read(files);
                    return runtime;
                }
                catch { runtime.Dispose(); throw; }
            }

            internal bool Matches(int number) => !Closed && coins == number * 10 &&
                payload == "GGFramework hot update payload v" + number &&
                Grant(7) == 7 * number;

            public void Dispose() { Closed = true; lua?.Dispose(); }
        }

        internal static async Task<(string Version, string Text, int Coins, int Reward)> LoadStartupSetAsync(
            string address, string root, bool broken, bool allowFallback, int retries, CancellationToken token,
            MonoBehaviour host, StartupUpdate run, string probe = null)
        {
            using var manager = new HotUpdateManager<RewardContent>(root, "1.2.3", new[] { "table", "bundle", "asset" },
                (files, _) => Task.FromResult(RewardContent.Open(files, requireShop: true)));
            // Serialize the fixture listener. GGHotUpdate owns transport retries and the atomic commit.
            var options = new UpdateOptions { Retries = retries, Concurrency = 1, AdaptiveConcurrency = false };
            run.Observe(options, token);
            Uri Url(string name) => new Uri(address + "hot-update/releases/release-sets/" + name + ".json");
            async Task Install(Uri url)
            {
                var status = await manager.UpdateAsync(url, options, token);
                if (status != UpdateStatus.Installed && status != UpdateStatus.Current)
                    throw new InvalidDataException("Startup release not installed: " + status);
            }

            async Task Restore()
            {
                if (!await manager.RestoreAsync(token)) await Install(Url("v1"));
                run.Baseline(manager.Active.Files.Version);
            }

            async Task Upgrade()
            {
                using var origin = probe == null ? null : StartupUpdate.OpenOrigin(probe);
                if (probe == "interrupt") options.Retries = 0;
                try
                {
                    await Install(origin?.Endpoint ?? Url(broken ? "bad-digest" : "v2"));
                    if (broken) throw new InvalidOperationException("Corrupt startup release accepted");
                    run.Candidate(false);
                }
                catch (Exception e) when (allowFallback && probe != "interrupt" &&
                    (e is IOException || e is InvalidDataException))
                {
                    token.ThrowIfCancellationRequested();
                    if (manager.Active?.Files.Version != run.Version) throw;
                    run.Candidate(true);
                }
                finally { if (origin != null) run.Record(origin); }
            }

            (string, string, int, int) result = default;
            Task Read()
            {
                token.ThrowIfCancellationRequested();
                var active = manager.Active;
                result = (active.Files.Version, active.Runtime.Payload, active.Runtime.Coins, active.Runtime.StartupReward);
                run.Finish(active.Files.Version, active.Runtime.Shop);
                return Task.CompletedTask;
            }
            await run.RunAsync(host, token, Restore, Upgrade, Read);
            return result;
        }

        private static async Task ExerciseSets(string server, string root, List<string> passed, CancellationToken token)
        {
            var groups = new[] { "table", "bundle", "asset" };
            var options = new UpdateOptions { Retries = 0 };
            Uri Url(string id) => new Uri(server + "hot-update/releases/release-sets/" + id + ".json");
            CancellationTokenSource cancelPrepared = null;
            RewardContent candidate = null;
            HotUpdateManager<RewardContent> Open() => new HotUpdateManager<RewardContent>(root, "1.2.3", groups,
                (files, ct) =>
                {
                    ct.ThrowIfCancellationRequested();
                    candidate = RewardContent.Open(files, requireShop: true);
                    cancelPrepared?.Cancel();
                    return Task.FromResult(candidate);
                });
            bool Matches(ActiveRelease<RewardContent> active, int number) =>
                active.Files.Version == "v" + number && groups.All(g => active.Files.GroupVersion(g) == "v" + number) &&
                active.Runtime.Matches(number) && active.Runtime.Shop.Matches(number);

            using (var manager = Open())
            {
                var first = await manager.UpdateAsync(Url("v1"), options, token);
                var initial = manager.Active;
                ShowcaseSmoke.Check(first == UpdateStatus.Installed && Matches(initial, 1), "Release set activates table Bundle and Lua together at v1", passed);
                var ready = new Dictionary<string, UpdateResult>();
                var second = await manager.UpdateAsync(Url("v2"), options, token, (group, result) =>
                {
                    if (manager.Active != initial || !Matches(initial, 1)) throw new InvalidDataException("Mixed release");
                    ready.Add(group, result);
                });
                var live = manager.Active;
                ShowcaseSmoke.Check(second == UpdateStatus.Installed && initial.Runtime.Closed && Matches(live, 2) &&
                    !ready["table"].UsedArchive && !ready["table"].ArchiveFailed && ready["table"].Reused == 1 && (ready["bundle"].UsedDelta || ready["bundle"].Downloaded == 2) &&
                    ready["asset"].Reused == 1 && ready["asset"].Downloaded == 1, "Release set switches all groups to v2 after incremental transfer", passed);
                ShowcaseSmoke.Check(await manager.UpdateAsync(Url("v2"), options, token) == UpdateStatus.Current &&
                    manager.Active == live && Matches(live, 2), "Release set skips an unchanged verified runtime", passed);

                async Task Reject(string id, int prepared, string witness)
                {
                    int count = 0;
                    bool rejected = false;
                    try { await manager.UpdateAsync(Url(id), options, token, (_, __) => count++); }
                    catch (InvalidDataException e) when (id == "bad-table" && e.Message == "Unsupported reward table" ||
                        id == "bad-lua" && e.Message.Contains("Reward_HF.lua")) { rejected = true; }
                    catch (IOException e) when (id == "bad-bundle" && e.Message.EndsWith(BundleSetting.ManifestFilename) ||
                        id == "bad-digest" && e.Message.EndsWith("Reward_HF.lua")) { rejected = true; }
                    ShowcaseSmoke.Check(rejected && count == prepared && manager.Active == live && Matches(live, 2), witness, passed);
                }
                await Reject("bad-table", 3, "Release set rejects a bad table before changing live content");
                await Reject("bad-bundle", 1, "Release set rejects a corrupt Bundle after preparing tables");
                await Reject("bad-digest", 2, "Release set rejects a corrupt script after preparing both other groups");
                await Reject("bad-lua", 3, "Release set rejects a verified but invalid Lua candidate");
                using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
                cancelPrepared = stop;
                bool cancelled = false;
                try { await manager.UpdateAsync(Url("v1"), options, stop.Token); }
                catch (OperationCanceledException) { cancelled = true; }
                cancelPrepared = null;
                token.ThrowIfCancellationRequested();
                ShowcaseSmoke.Check(cancelled && candidate.Closed && manager.Active == live && Matches(live, 2) &&
                    manager.LastCleanupError == null && Directory.GetDirectories(root).Count(path => Guid.TryParseExact(Path.GetFileName(path), "N", out _)) == 2, "Release set cancellation disposes the candidate and preserves v2", passed);
            }

            string damage;
            using (var reopened = Open())
            {
                ShowcaseSmoke.Check(await reopened.RestoreAsync(token) && Matches(reopened.Active, 2), "Release set reopens all v2 groups offline after rejected updates", passed);
                var previous = reopened.Active;
                ShowcaseSmoke.Check(await reopened.RollbackAsync(token) && Matches(reopened.Active, 1) &&
                    previous.Runtime.Closed, "Release set rolls back table Bundle and Lua together offline", passed);
                if (!await reopened.RollbackAsync(token) || !Matches(reopened.Active, 2)) throw new InvalidDataException();
                damage = Path.Combine(reopened.Active.Files.DirectoryFor("table"), "items.csv");
            }
            await ExerciseRecovery(server, root, passed, token);
            File.WriteAllText(damage, "id,coins\n1,99\n");
            using var recovered = Open();
            ShowcaseSmoke.Check(await recovered.RestoreAsync(token) && recovered.RecoveryError is InvalidDataException &&
                Matches(recovered.Active, 1) && !await recovered.RollbackAsync(token), "Release set recovers all v1 groups after same-size v2 corruption", passed);
        }
    }
}
