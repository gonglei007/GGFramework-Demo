using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GGFramework.GGHotUpdate;
using UnityEngine;

namespace GGFramework.Demo
{
    internal static partial class ReleaseExercise
    {
        // The flow owns this lease. Only explicit cancellation and the authentication
        // stage may discard an attempt. Content faults must survive disposal.
        private sealed class StartupLease : IDisposable
        {
            private HotUpdateManager<RewardContent> owner;
            private readonly Func<bool> externalExit;
            private bool confirmed;

            internal StartupLease(HotUpdateManager<RewardContent> owner, Func<bool> externalExit)
            {
                this.owner = owner;
                this.externalExit = externalExit;
            }

            internal void Confirm()
            {
                owner.ConfirmHealthy();
                confirmed = true;
            }

            public void Dispose()
            {
                var manager = owner;
                if (manager == null) return;
                owner = null;
                try
                {
                    if (!confirmed && externalExit()) manager.AbandonStartup();
                }
                finally { manager.Dispose(); }
            }
        }

        private static ReleaseFailureKind ClassifyContent(Exception error) =>
            error is FormatException || error is InvalidOperationException || error is Newtonsoft.Json.JsonException
                ? ReleaseFailureKind.InvalidContent : ReleaseFailureKind.Unknown;

        internal static string ProtectedRoot(string root) => Path.Combine(root, RewardContent.Adapter.Runtime,
            RewardContent.Adapter.Host, RewardContent.Adapter.Mode.ToString());

        // The production-shaped path takes only pinned public keys. It never signs a response.
        internal static async Task<(string Version, string Text, int Coins, int Reward)> LoadProtectedAsync(
            Uri endpoint, string root, ReleaseProtection policy, bool allowFallback, int retries,
            CancellationToken token, Action<Action, IDisposable> handoff,
            Func<bool> authenticationFailed = null, int timeoutSeconds = 45, Func<string> packagedGrant = null)
        {
            var manager = new HotUpdateManager<RewardContent>(root, "1.2.3", new[] { "table", "bundle", "asset" },
                (files, _) => Task.FromResult(RewardContent.Open(files)), null, policy,
                e => Debug.Log($"GGHotUpdate {e.Stage} {e.Version} {e.Reason} bytes={e.PayloadBytes} retries={e.Retries} ms={e.TransferMilliseconds} switches={e.MirrorSwitches} op={e.OperationId} sequence={e.Sequence} role={e.Role} verifyMs={e.VerificationMilliseconds} hashed={e.HashedFiles} reused={e.ReusedFiles}"), RewardContent.Adapter);
            manager.ClassifyFactoryError = ClassifyContent;
            try
            {
                // Bound transport independently. A timed-out request must not cancel local
                // recovery, and explicit caller cancellation must never trigger a fallback.
                var options = new UpdateOptions { Retries = retries, SessionTimeoutSeconds = timeoutSeconds,
                    RestoreOnStaleGrant = allowFallback };
                try
                {
                    if (await manager.UpdateAsync(endpoint, options, token) == UpdateStatus.Incompatible)
                        throw new InvalidOperationException("Incompatible protected release");
                }
                catch (IOException) when (allowFallback && manager.Active != null) { }
                catch (IOException) when (allowFallback && manager.PersistenceError == null && !policy.requireOnline)
                {
                    if (!await TryPackaged()) throw;
                }
                catch (InvalidDataException) when (allowFallback && manager.Active != null) { }
                catch
                {
                    // A failed online check is not a fault of the restored runtime.
                    if (manager.Active != null) manager.AbandonStartup();
                    throw;
                }
                async Task<bool> TryPackaged()
                {
                    // Optional TextAsset packaged by the host alongside the extracted release tree.
                    token.ThrowIfCancellationRequested();
                    string grant = packagedGrant != null ? packagedGrant() :
                        Resources.Load<TextAsset>("FrameworkShowcase/BootstrapGrant")?.text;
                    if (string.IsNullOrEmpty(grant)) return false;
                    string packageRoot = Path.Combine(ShowcaseFiles.Root, "ShowcaseBundles", "Releases");
                    if (manager.CanRepairSelection)
                        await manager.RepairFromBootstrapAsync(packageRoot, grant, token, options);
                    else
                        await manager.InstallBootstrapAsync(packageRoot, grant, token, options);
                    return manager.Active != null;
                }
                if (allowFallback && manager.Active == null) await TryPackaged();
                var active = manager.Active ?? throw new InvalidDataException("No eligible release for this client");
                var lease = new StartupLease(manager, () => token.IsCancellationRequested || authenticationFailed?.Invoke() == true);
                if (token.IsCancellationRequested)
                {
                    lease.Dispose();
                    token.ThrowIfCancellationRequested();
                }
                var result = (active.Files.Version, active.Runtime.Payload, active.Runtime.Coins, active.Runtime.StartupReward);
                handoff(lease.Confirm, lease);
                return result;
            }
            catch { manager.Dispose(); throw; }
        }

        private static async Task ExerciseProtection(string server, string root, List<string> passed, CancellationToken token, Action protectionStep)
        {
            // Ephemeral test origin only. Neither key nor grant is shipped with the player.
            // Mono's default RSA provider can ignore KeySize assignment after construction.
            // Mono can defer expensive key creation until the first export. Keep both
            // calls off the Unity thread, then use the provider serially on this context.
            int caller = Thread.CurrentThread.ManagedThreadId;
            var timer = System.Diagnostics.Stopwatch.StartNew();
            var fixture = await Task.Run(() =>
            {
                var provider = new RSACryptoServiceProvider(2048) { PersistKeyInCsp = false };
                try
                {
                    return (provider, pub: provider.ExportParameters(false),
                        thread: Thread.CurrentThread.ManagedThreadId, ms: timer.ElapsedMilliseconds);
                }
                catch
                {
                    provider.Dispose();
                    throw;
                }
            }, token);
            using var rsa = fixture.provider;
            token.ThrowIfCancellationRequested();
            var pub = fixture.pub;
            Debug.Log($"[FixtureTiming] keyReadyMs={fixture.ms} resumedMs={timer.ElapsedMilliseconds} " +
                $"offThread={caller != fixture.thread} onCaller={Thread.CurrentThread.ManagedThreadId == caller}");
            var key = new ReleaseKey { id = "demo", modulus = Convert.ToBase64String(pub.Modulus),
                exponent = Convert.ToBase64String(pub.Exponent) };
            var policy = new ReleaseProtection { channel = "qa", platform = "demo", keys = new[] { key },
                bucket = 40, failureLimit = 2 };
            using var origin = new TransferOrigin();
            var events = new List<string>();
            long transferred = 0;
            string Dir(string scenario) => Path.Combine(root, scenario);
            HotUpdateManager<RewardContent> Open(string scenario) => new HotUpdateManager<RewardContent>(
                Dir(scenario), "1.2.3", new[] { "table", "bundle", "asset" },
                (view, _) => Task.FromResult(RewardContent.Open(view)), null, policy, e => { events.Add(e.Stage); transferred += e.PayloadBytes; }, RewardContent.Adapter);
            async Task<string> GrantAsync(string id, int sequence, string[] withdrawn = null, int rollout = 100,
                string channel = "qa", int validity = 3600, string platform = "demo", bool stable = false, ReleaseInfo lua = null)
            {
                var file = Path.Combine(ShowcaseFiles.Root, "ShowcaseBundles", "Releases", "release-sets", (id == "v3" ? "v1" : id) + ".json");
                var set = JsonUtility.FromJson<ReleaseSet>(File.ReadAllText(file));
                set.version = id;
                void Bind(ReleaseSet target)
                {
                    target.runtime = RewardContent.Adapter.Runtime;
                    target.host = RewardContent.Adapter.Host;
                    target.activation = RewardContent.Adapter.Mode.ToString();
                }
                Bind(set);
                var baseUrl = new Uri(server + "hot-update/releases/release-sets/");
                foreach (var group in set.groups)
                    group.dataUrlList = group.dataUrlList.Select(x => new Uri(baseUrl, x).AbsoluteUri).ToArray();
                var baseline = stable ? JsonUtility.FromJson<ReleaseSet>(File.ReadAllText(
                    Path.Combine(Path.GetDirectoryName(file), "v1.json"))) : null;
                if (baseline != null) Bind(baseline);
                if (baseline != null)
                    foreach (var group in baseline.groups)
                        group.dataUrlList = group.dataUrlList.Select(x => new Uri(baseUrl, x).AbsoluteUri).ToArray();
                if (lua != null) set.groups[Array.FindIndex(set.groups, group => group.group == "asset")] = lua;
                var raw = Encoding.UTF8.GetBytes(JsonUtility.ToJson(new ReleaseGrant
                {
                    keyId = key.id, release = set, stable = baseline, channel = channel, platform = platform, sequence = sequence,
                    revoked = withdrawn ?? Array.Empty<string>(), rollout = rollout,
                    expiresUtc = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + validity
                }));
                // Only the CPU-bound operation runs in the pool. Each call is awaited
                // before the next descriptor or before disposing the ephemeral provider.
                var signing = System.Diagnostics.Stopwatch.StartNew();
                byte[] signature = await Task.Run(() =>
                    rsa.SignData(raw, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1), token);
                token.ThrowIfCancellationRequested();
                if (signing.ElapsedMilliseconds >= 500)
                    Debug.Log($"[FixtureTiming] signAndResumeMs={signing.ElapsedMilliseconds}");
                var descriptor = JsonUtility.ToJson(new SignedRelease { keyId = key.id, payload = Convert.ToBase64String(raw),
                    signature = Convert.ToBase64String(signature) });
                protectionStep();
                return descriptor;
            }
            async Task<UpdateStatus> Install(HotUpdateManager<RewardContent> m, string descriptor)
            {
                origin.PublishDescriptor(descriptor);
                var result = await m.UpdateAsync(origin.Endpoint, null, token);
                if (result == UpdateStatus.Installed || result == UpdateStatus.Current)
                    protectionStep();
                return result;
            }
            async Task<bool> Refused(HotUpdateManager<RewardContent> m, string descriptor)
            {
                try { await Install(m, descriptor); return false; }
                catch (InvalidDataException) { return true; }
            }

            var attempts = new List<ReleaseEvent>();
            using (var mounted = new HotUpdateManager<RewardContent>(Dir("mounted"), "1.2.3",
                new[] { "table", "bundle", "asset" }, (view, _) => Task.FromResult(RewardContent.Open(view)),
                null, policy, attempts.Add, RewardContent.Adapter))
            {
                foreach (int n in new[] { 1, 2 })
                {
                    if (await Install(mounted, await GrantAsync("v" + n, n)) != UpdateStatus.Installed ||
                        !mounted.Active.Runtime.Matches(n)) throw new InvalidDataException("Bound Lua activation");
                    mounted.ConfirmHealthy();
                }
                var latest = mounted.Active.StartupAttemptId;
                ShowcaseSmoke.Check(!string.IsNullOrEmpty(latest) &&
                    attempts.Exists(e => e.Stage == "activated" && e.StartupAttemptId == latest) &&
                    attempts.Exists(e => e.Stage == "healthy" && e.StartupAttemptId == latest && e.Sequence == 2),
                    "Release correlates Lua startup with health across operations", passed);
                string retired = Guid.NewGuid().ToString("N");
                string retiredPath = Path.Combine(Dir("mounted"), retired);
                Directory.CreateDirectory(retiredPath);
                File.WriteAllText(Path.Combine(retiredPath, ".gg-owned"), retired);
                if (await mounted.RollbackToAsync("v2", "v1", "qa-17", token) != UpdateStatus.Installed ||
                    !mounted.Active.Runtime.Matches(1)) throw new InvalidDataException("Bound Lua rollback");
                mounted.ConfirmHealthy();
                var rollbackTarget = mounted.Active;
                ShowcaseSmoke.Check(await mounted.RollbackToAsync("v2", "v1", "qa-17", token) == UpdateStatus.Current &&
                    ReferenceEquals(rollbackTarget, mounted.Active) && rollbackTarget.Runtime.Matches(1),
                    "Release retries targeted Lua rollback without swapping back", passed);
                if (!Directory.Exists(retiredPath)) throw new InvalidDataException("Early startup cleanup");
                await mounted.CleanRetiredAsync(token);
                ShowcaseSmoke.Check(!Directory.Exists(retiredPath) && rollbackTarget.Runtime.Matches(1),
                    "Release defers retired directory cleanup until Lua health confirmation", passed);
            }

            string a = await GrantAsync("v1", 1), b = await GrantAsync("v2", 2);
            using (var guarded = Open("busy-baseline"))
            {
                await Install(guarded, a);
                guarded.ConfirmHealthy();
                string dir = Path.GetDirectoryName(guarded.Active.Files.DirectoryFor("table"));
                string signedPair = await GrantAsync("v2", 2, stable: true);
                File.WriteAllText(Path.Combine(dir, ".grant"), await GrantAsync("v1", 1, validity: -60));
                bool deferred = false;
                int first = events.Count;
                using (var busy = new FileStream(Path.Combine(dir, ".catalog"), FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    try { await Install(guarded, signedPair); }
                    catch (IOException) { deferred = guarded.Active?.Files.Version == "v1"; }
                }
                // Hold the old catalog only after the initial readiness check. The factory
                // may finish but the new runtime must never become observable.
                FileStream late = null;
                var original = guarded.Active;
                bool refused = false;
                origin.PublishDescriptor(signedPair);
                try
                {
                    await guarded.UpdateAsync(origin.Endpoint, new UpdateOptions
                    {
                        Progress = (step, _, _) =>
                        {
                            if (step == "activate")
                                late = new FileStream(Path.Combine(dir, ".catalog"), FileMode.Open, FileAccess.Read, FileShare.None);
                        }
                    }, token);
                }
                catch (IOException) { refused = late != null; }
                finally { late?.Dispose(); }
                ShowcaseSmoke.Check(refused && ReferenceEquals(original, guarded.Active) && guarded.Active.Runtime.Matches(1),
                    "Release rechecks the rollback baseline after preparing the candidate", passed);
                ShowcaseSmoke.Check(deferred && events.IndexOf("rollback-unavailable", first) >= first &&
                    await Install(guarded, signedPair) == UpdateStatus.Installed && guarded.Active.Runtime.Matches(2) &&
                    File.ReadAllText(Path.Combine(dir, ".grant")) == signedPair,
                    "Release blocks a busy baseline until the stable proof is durable", passed);
                guarded.ConfirmHealthy();
                original = guarded.Active;
                first = events.Count;
                using (var busy = new FileStream(Path.Combine(dir, ".catalog"), FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    var status = await Install(guarded, signedPair);
                    ShowcaseSmoke.Check(status.ToString() == "RollbackUnavailable" && ReferenceEquals(original, guarded.Active) &&
                        guarded.Active.Runtime.Matches(2) && events.IndexOf("transfer", first) < 0,
                        "Release defers promotion while the previous catalog is busy", passed);
                }
                ShowcaseSmoke.Check(await Install(guarded, signedPair) == UpdateStatus.Current &&
                    ReferenceEquals(original, guarded.Active), "Release resumes verification after previous catalog unlock", passed);
                if (!await guarded.RollbackAsync(token) || !guarded.Active.Runtime.Matches(1))
                    throw new InvalidDataException("Renewed rollback unavailable after unlock");
                guarded.ConfirmHealthy();
            }
            string previousSidecar, activeSidecar;
            using (var installed = Open("independent-renewal"))
            {
                await Install(installed, a);
                installed.ConfirmHealthy();
                previousSidecar = Path.Combine(Path.GetDirectoryName(installed.Active.Files.DirectoryFor("table")), ".grant");
                await Install(installed, b);
                installed.ConfirmHealthy();
                activeSidecar = Path.Combine(Path.GetDirectoryName(installed.Active.Files.DirectoryFor("table")), ".grant");
            }
            File.WriteAllText(previousSidecar, a);
            File.WriteAllText(activeSidecar, await GrantAsync("v2", 2, validity: -60));
            using (var cold = Open("independent-renewal"))
            using (var locked = new FileStream(previousSidecar, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                string fresh = await GrantAsync("v2", 3, stable: true);
                ShowcaseSmoke.Check(await Install(cold, fresh) == UpdateStatus.RollbackUnavailable &&
                    cold.Active.Runtime.Matches(2) && File.ReadAllText(activeSidecar) == fresh,
                    "Release renews active Lua independently of a busy previous proof", passed);
                cold.ConfirmHealthy();
            }
            using (var changing = Open("final-policy"))
            {
                await Install(changing, a);
                changing.ConfirmHealthy();
                var before = changing.Active;
                int start = events.Count;
                bool changed = false, refused = false;
                origin.PublishDescriptor(await GrantAsync("v2", 2, stable: true));
                try
                {
                    await changing.UpdateAsync(origin.Endpoint, new UpdateOptions
                    {
                        Authorize = group =>
                        {
                            if (group.version == "v1" && events.IndexOf("commit-verifying", start) >= 0) changed = true;
                            return !changed || group.version == "v1";
                        }
                    }, token);
                }
                catch (UnauthorizedAccessException) { refused = true; }
                ShowcaseSmoke.Check(changed && refused && ReferenceEquals(before, changing.Active) &&
                    before.Runtime.Matches(1), "Release rechecks Lua policy after final rollback validation", passed);
                ShowcaseSmoke.Check(events.IndexOf("commit-verifying", start) >= 0 &&
                    events.IndexOf("activation-check", start) < 0 && events.Contains("activation-check"),
                    "Release records verification before awaiting gameplay health", passed);
            }
            using (var rotating = Open("previous-renewal"))
            {
                await Install(rotating, a);
                rotating.ConfirmHealthy();
                string sidecar = Path.Combine(rotating.Active.Files.DirectoryFor("table"), "..", ".grant");
                await Install(rotating, b);
                rotating.ConfirmHealthy();
                File.WriteAllText(sidecar, await GrantAsync("v1", 1, validity: -60));
                string renewed = await GrantAsync("v2", 3, stable: true);
                ShowcaseSmoke.Check(await Install(rotating, renewed) == UpdateStatus.Current &&
                    File.ReadAllText(sidecar) == renewed && await rotating.RollbackAsync(token) &&
                    rotating.Active.Runtime.Matches(1), "Release renews expired previous proof before full Lua rollback", passed);
                rotating.ConfirmHealthy();
            }
            foreach (int rate in new[] { 0, 10 })
            {
                using (var fresh = Open("stable-" + rate))
                {
                    if (await Install(fresh, await GrantAsync("v2", 3, rollout: rate, stable: true)) != UpdateStatus.Installed ||
                        !fresh.Active.Runtime.Matches(1)) throw new InvalidDataException("Stable lane missing");
                    fresh.ConfirmHealthy();
                }
                using var reopened = Open("stable-" + rate);
                if (!await reopened.RestoreAsync(token) || !reopened.Active.Runtime.Matches(1))
                    throw new InvalidDataException("Stable proof lost");
                reopened.ConfirmHealthy();
            }
            ShowcaseSmoke.Check(events.Contains("stable"), "Release cold rollout miss and pause install the signed stable baseline", passed);
            using (var fresh = Open("canary"))
            {
                ShowcaseSmoke.Check(await Install(fresh, await GrantAsync("v2", 3, rollout: 41, stable: true)) == UpdateStatus.Installed &&
                    fresh.Active.Runtime.StartupReward == 14, "Release eligible cold startup installs the canary and verifies its business result", passed);
                fresh.ConfirmHealthy();
            }
            string packaged = Path.Combine(ShowcaseFiles.Root, "ShowcaseBundles", "Releases");
            // Use the production startup adapter, with only the bundled proof supplied by the fixture.
            async Task<bool> RecoverPackaged(string scenario, string online)
            {
                origin.PublishDescriptor(online);
                IDisposable lease = null;
                Action confirm = null;
                try
                {
                    var loaded = await LoadProtectedAsync(origin.Endpoint, Dir(scenario), policy, true, 0, token,
                        (ready, owner) => { confirm = ready; lease = owner; }, packagedGrant: () => a);
                    confirm();
                    return loaded.Version == "v1" && loaded.Coins == 10 && loaded.Reward == 7;
                }
                finally { lease?.Dispose(); }
            }

            using (var cold = Open("isolated-full")) await Install(cold, b);
            using (var retry = Open("isolated-full"))
                if (!await retry.RestoreAsync(token) || retry.Active.Files.Version != "v2")
                    throw new InvalidDataException("Expected second unconfirmed v2 startup");
            ShowcaseSmoke.Check(await RecoverPackaged("isolated-full", b),
                "Release quarantined full rollout recovers the packaged baseline on the third startup", passed);

            using (var held = Open("held-renewal"))
            {
                await Install(held, a);
                held.ConfirmHealthy();
                var vm = held.Active.Runtime;
                string renewal = await GrantAsync("v2", 2, rollout: 0, stable: true);
                string file = Path.Combine(held.Active.Files.DirectoryFor("table"), "..", ".grant");
                ShowcaseSmoke.Check(await Install(held, renewal) == UpdateStatus.Declined &&
                    ReferenceEquals(vm, held.Active.Runtime) && File.ReadAllText(file) == renewal,
                    "Release held stable runtime renews its signed proof without VM replacement", passed);
            }

            using (var original = Open("repair-selectors"))
            {
                await Install(original, a);
                original.ConfirmHealthy();
            }
            string corrupt = Path.Combine(Dir("repair-selectors"), "release-selection.json");
            File.WriteAllText(corrupt, "{}");
            File.WriteAllText(corrupt + ".bak", "{}");
            if (!await RecoverPackaged("repair-selectors", b)) throw new InvalidDataException("Repair was not used");
            using (var fixedSet = Open("repair-selectors"))
            {
                ShowcaseSmoke.Check(await fixedSet.RestoreAsync(token) && fixedSet.Active.Runtime.Matches(1) &&
                    File.ReadAllText(corrupt + ".damaged") == "{}" && File.ReadAllText(corrupt + ".bak.damaged") == "{}" &&
                    await Refused(fixedSet, a), "Release repairs corrupt selectors with a verified package and preserves the sequence floor", passed);
                fixedSet.ConfirmHealthy();
            }

            using (var initial = Open("mixed-failure"))
            {
                await Install(initial, a);
                initial.ConfirmHealthy();
                await Install(initial, b);
                initial.ConfirmHealthy();
                File.WriteAllText(Path.Combine(initial.Active.Files.DirectoryFor("table"), "items.csv"), "broken");
            }
            using (var next = new HotUpdateManager<RewardContent>(Dir("mixed-failure"), "1.2.3",
                new[] { "table", "bundle", "asset" }, (view, _) => view.Version == "v1"
                    ? throw new IOException("Temporary v1 IO") : Task.FromResult(RewardContent.Open(view)), null, policy, null, RewardContent.Adapter))
            {
                if (await Install(next, await GrantAsync("v3", 3)) != UpdateStatus.Installed ||
                    !(next.RecoveryError is AggregateException)) throw new InvalidDataException("Expected two failed restores");
            }
            using (var retry = Open("mixed-failure"))
                if (!await retry.RestoreAsync(token) || retry.Active.Files.Version != "v3")
                    throw new InvalidDataException("Expected v3 retry");
            using (var mixedRecovery = Open("mixed-failure"))
            {
                ShowcaseSmoke.Check(await mixedRecovery.RestoreAsync(token) && mixedRecovery.Active.Files.Version == "v1" &&
                    mixedRecovery.Active.Runtime.Matches(1), "Release skips damaged v2 and retains temporarily unavailable v1 across two v3 failures", passed);
                mixedRecovery.ConfirmHealthy();
            }

            async Task<bool> CheckRule(string scenario, string rule, string reason)
            {
                using var manager = Open(scenario);
                await Install(manager, a);
                manager.ConfirmHealthy();
                string selector = Path.Combine(Dir(scenario), "release-selection.json");
                var before = File.ReadAllText(selector);
                var live = manager.Active.Runtime;
                var patch = origin.Group("asset", "v2", new Dictionary<string, byte[]>
                {
                    ["Hotfix/Reward_HF.lua"] = Encoding.UTF8.GetBytes("Reward_HF={Grant=function(n) " + rule + " end}")
                });
                try { await Install(manager, await GrantAsync("v2", 2, lua: patch)); }
                catch (InvalidDataException error) when (error.Message.Contains(reason))
                {
                    return ReferenceEquals(live, manager.Active.Runtime) && live.Grant(7) == 7 &&
                        File.ReadAllText(selector) == before;
                }
                return false;
            }
            ShowcaseSmoke.Check(await CheckRule("bounded-loop", "while true do end", "InstructionLimit"),
                "Release Lua instruction limit stops a looping candidate and retains the live VM", passed);
            ShowcaseSmoke.Check(await CheckRule("bounded-memory", "local t={} for i=1,600000 do t[i]=i end", "MemoryLimit"),
                "Release Lua heap limit rejects a growing table without committing it", passed);
            ShowcaseSmoke.Check(await CheckRule("bounded-result", "return 0.5", "Int32"),
                "Release Lua result validation rejects fractional rewards before committing", passed);

            using (var fresh = Open("packaged"))
            {
                if (!await fresh.InstallBootstrapAsync(packaged, a, token) || !fresh.Active.Runtime.Matches(1))
                    throw new InvalidDataException("Missing packaged content");
                fresh.ConfirmHealthy();
                await Install(fresh, await GrantAsync("v2", 3, new[] { "v1" }, rollout: 0));
                bool blocked = false;
                try { await fresh.InstallBootstrapAsync(packaged, a, token); }
                catch (InvalidDataException) { blocked = true; }
                ShowcaseSmoke.Check(blocked && fresh.Active == null && events.Contains("bootstrap"), "Release signed packaged bootstrap works offline and cannot override a withdrawal", passed);
            }
            using (var first = Open("temporary-io"))
            {
                await Install(first, a);
                first.ConfirmHealthy();
            }
            using (var interrupted = new HotUpdateManager<RewardContent>(Dir("temporary-io"), "1.2.3",
                new[] { "table", "bundle", "asset" }, (view, _) => view.Version == "v1"
                    ? throw new IOException("Temporary factory error") : Task.FromResult(RewardContent.Open(view)), null, policy, null, RewardContent.Adapter))
            {
                if (await Install(interrupted, b) != UpdateStatus.Installed || !(interrupted.RecoveryError is IOException))
                    throw new InvalidDataException("Missing transient recovery failure");
            }
            using (var second = Open("temporary-io"))
                if (!await second.RestoreAsync(token) || second.Active.Files.Version != "v2")
                    throw new InvalidDataException("Missing second attempt");
            using (var rescue = Open("temporary-io"))
            {
                ShowcaseSmoke.Check(await rescue.RestoreAsync(token) && rescue.Active.Runtime.Matches(1), "Release transient factory IO preserves the last healthy set after two failed starts", passed);
                rescue.ConfirmHealthy();
            }
            using (var challenge = Open("business-probe"))
            {
                await Install(challenge, a);
                challenge.ConfirmHealthy();
                string selector = Path.Combine(Dir("business-probe"), "release-selection.json");
                string before = File.ReadAllText(selector);
                var bad = origin.Group("asset", "v2", new Dictionary<string, byte[]>
                {
                    ["Hotfix/Reward_HF.lua"] = Encoding.UTF8.GetBytes("Reward_HF = { Grant = function(n) return nil end }")
                });
                ShowcaseSmoke.Check(await Refused(challenge, await GrantAsync("v2", 2, lua: bad)) &&
                    challenge.Active.Runtime.Matches(1) && File.ReadAllText(selector) == before &&
                    events.Contains("factory-failed"), "Release runtime Lua call failure rejects the candidate before selector commit", passed);
            }
            using (var m = Open("trust"))
            {
                var modified = JsonUtility.FromJson<SignedRelease>(a);
                modified.payload = JsonUtility.FromJson<SignedRelease>(b).payload;
                ShowcaseSmoke.Check(await Refused(m, JsonUtility.ToJson(modified)) &&
                    await Refused(m, "{}") && await Refused(m, await GrantAsync("v1", 1, validity: -1)) &&
                    await Refused(m, await GrantAsync("v1", 1, channel: "other")) &&
                    await Refused(m, await GrantAsync("v1", 1, platform: "other")) && m.Active == null,
                    "Release protection rejects invalid signature expiry channel and platform before activation", passed);
                ShowcaseSmoke.Check(await Install(m, a) == UpdateStatus.Installed && m.Active.Runtime.Matches(1),
                    "Release protection installs an authenticated table Bundle and Lua set", passed);
                m.ConfirmHealthy();
                ShowcaseSmoke.Check(await Install(m, await GrantAsync("v2", 2, rollout: 10)) == UpdateStatus.Declined &&
                    await Refused(m, b) && await Refused(m, a) && m.Active.Runtime.Matches(1),
                    "Release protection holds out of cohort and rejects conflicting or replayed grants", passed);
            }
            using (var reopened = Open("trust"))
            {
                ShowcaseSmoke.Check(await reopened.RestoreAsync(token) && reopened.Active.Runtime.Matches(1) &&
                    await Refused(reopened, a), "Release protection keeps the sequence floor across offline restarts", passed);
                reopened.AbandonStartup();
            }

            using (var m = Open("withdraw"))
            {
                await Install(m, a);
                m.ConfirmHealthy();
                await Install(m, b);
                m.ConfirmHealthy();
                var bad = m.Active.Runtime;
                await Install(m, await GrantAsync("v1", 3, new[] { "v2" }));
                ShowcaseSmoke.Check(bad.Closed && m.Active.Runtime.Matches(1) && !await m.RollbackAsync(token),
                    "Release protection withdraws the bad runtime and blocks manual rollback", passed);
                m.ConfirmHealthy();
                File.WriteAllText(Path.Combine(m.Active.Files.DirectoryFor("table"), "items.csv"), "damaged");
            }
            using (var reopened = Open("withdraw"))
                ShowcaseSmoke.Check(!await reopened.RestoreAsync(token) && reopened.Active == null &&
                    await Install(reopened, await GrantAsync("v2", 4)) == UpdateStatus.NoUsableRelease && reopened.Active == null,
                    "Release protection never restores a withdrawn set when the safe copy is corrupt", passed);

            using (var m = Open("health"))
            {
                await Install(m, a);
                m.ConfirmHealthy();
                await Install(m, b);
            }
            using (var trial = Open("health"))
                ShowcaseSmoke.Check(await trial.RestoreAsync(token) && trial.Active.Runtime.Matches(2),
                    "Release protection permits one unconfirmed startup retry", passed);
            using (var healed = Open("health"))
            {
                ShowcaseSmoke.Check(await healed.RestoreAsync(token) && healed.Active.Runtime.Matches(1) &&
                    await Refused(healed, b) && !await healed.RollbackAsync(token),
                    "Release protection quarantines repeated startup failures and recovers the healthy runtime", passed);
                healed.ConfirmHealthy();
                ShowcaseSmoke.Check(new[] { "installed", "withdrawn", "quarantined", "healthy", "failed", "held", "transfer" }
                    .All(events.Contains) && transferred > 0, "Release protection reports health rollout and recovery events", passed);
            }

            // Switch three set IDs while using the two real content fixtures.
            using (var m = Open("chain"))
            {
                await Install(m, a);
                m.ConfirmHealthy();
                await Install(m, b);
                m.ConfirmHealthy();
                await Install(m, await GrantAsync("v3", 3, new[] { "v2" }));
                if (m.Active.Files.Version != "v3") throw new InvalidDataException("Missing third candidate");
            }
            using (var trial = Open("chain"))
                if (!await trial.RestoreAsync(token) || trial.Active.Files.Version != "v3")
                    throw new InvalidDataException("Expected a v3 retry");
            using (var rescue = Open("chain"))
            {
                ShowcaseSmoke.Check(await rescue.RestoreAsync(token) && rescue.Active.Files.Version == "v1" &&
                    rescue.Active.Runtime.Matches(1) && !await rescue.RollbackAsync(token),
                    "Release preserves healthy v1 after withdrawing v2 and quarantining v3", passed);
                rescue.ConfirmHealthy();
            }

            foreach (string scenario in new[] { "same-owner", "restart" })
            {
                using (var m = Open(scenario))
                {
                    await Install(m, a);
                    m.ConfirmHealthy();
                    await Install(m, b);
                    m.ConfirmHealthy();
                    // A directory at the replace target fails consistently across Windows and Android.
                    string journal = Path.Combine(Dir(scenario), "release-safety.json");
                    File.Move(journal, journal + ".held");
                    Directory.CreateDirectory(journal);
                    try
                    {
                        await Install(m, await GrantAsync("v1", 3, new[] { "v2" }));
                        throw new InvalidOperationException("Expected a blocked journal write");
                    }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                    {
                        if (m.Active != null || !File.Exists(journal + ".withdrawal")) throw;
                    }
                    finally
                    {
                        Directory.Delete(journal);
                        File.Move(journal + ".held", journal);
                    }
                    if (scenario == "same-owner")
                    {
                        ShowcaseSmoke.Check(await m.RestoreAsync(token) && m.Active.Runtime.Matches(1) &&
                            !await m.RollbackAsync(token), "Release fences withdrawn content across failed journal writes", passed);
                        m.ConfirmHealthy();
                    }
                }
                if (scenario == "restart")
                {
                    using var reopened = Open(scenario);
                    ShowcaseSmoke.Check(await reopened.RestoreAsync(token) && reopened.Active.Runtime.Matches(1) &&
                        !await reopened.RollbackAsync(token), "Release replays withdrawal intent before offline restart", passed);
                    reopened.ConfirmHealthy();
                }
            }

            foreach (bool both in new[] { false, true })
            {
                string scenario = both ? "both-blocked" : "intent-blocked";
                string journal = Path.Combine(Dir(scenario), "release-safety.json");
                using (var m = Open(scenario))
                {
                    await Install(m, a);
                    m.ConfirmHealthy();
                    await Install(m, b);
                    m.ConfirmHealthy();
                    Directory.CreateDirectory(journal + ".withdrawal");
                    if (both)
                    {
                        File.Move(journal, journal + ".held");
                        Directory.CreateDirectory(journal);
                    }
                    try
                    {
                        await Install(m, await GrantAsync("v1", 3, new[] { "v2" }));
                        if (both || !m.Active.Runtime.Matches(1)) throw new InvalidOperationException("Withdrawal lost");
                        m.ConfirmHealthy();
                    }
                    catch (IOException) when (both && m.Active == null)
                    {
                        try { await m.RestoreAsync(token); throw new InvalidOperationException("Fence lost"); }
                        catch (IOException) when (m.Active == null) { }
                    }
                    finally
                    {
                        Directory.Delete(journal + ".withdrawal");
                        if (both)
                        {
                            Directory.Delete(journal);
                            File.Move(journal + ".held", journal);
                        }
                    }
                    if (both)
                    {
                        ShowcaseSmoke.Check(await m.RestoreAsync(token) && m.Active.Runtime.Matches(1) &&
                            events.Contains("withdrawal-storage-failed"),
                            "Release fences both failed withdrawal writes until storage recovers", passed);
                        m.ConfirmHealthy();
                    }
                }
                using var cold = Open(scenario);
                if (!await cold.RestoreAsync(token) || !cold.Active.Runtime.Matches(1)) throw new InvalidDataException();
                cold.ConfirmHealthy();
            }
            ShowcaseSmoke.Check(events.Contains("withdrawal-persisted"),
                "Release primary journal survives an unwritable withdrawal intent across restart", passed);

            policy.requireOnline = true;
            using (var online = Open("intent-blocked"))
            {
                ShowcaseSmoke.Check(!await online.RestoreAsync(token) && !await online.RollbackAsync(token) &&
                    await Install(online, await GrantAsync("v1", 4, new[] { "v2" })) == UpdateStatus.Current,
                    "Release online policy requires verified authorization before offline recovery", passed);
                online.ConfirmHealthy();
            }
            policy.requireOnline = false;

            for (int attempt = 0; attempt < 3; ++attempt)
            {
                using var m = new HotUpdateManager<RewardContent>(Dir("classified"), "1.2.3", new[] { "table", "bundle", "asset" },
                    (view, _) => view.Version == "v2" ? throw new FormatException("Invalid business data")
                        : Task.FromResult(RewardContent.Open(view)), null, policy, e => events.Add(e.Stage), RewardContent.Adapter)
                    { ClassifyFactoryError = ClassifyContent };
                if (attempt == 0)
                {
                    await Install(m, a);
                    m.ConfirmHealthy();
                }
                try { await Install(m, b); throw new Exception("Bad content accepted"); }
                catch (InvalidDataException error)
                {
                    if ((error.InnerException is FormatException) != (attempt < 2) || !m.Active.Runtime.Matches(1)) throw;
                }
                if (attempt > 0) m.ConfirmHealthy();
            }
            ShowcaseSmoke.Check(events.Contains("factory-failed") && events.Contains("standby"),
                "Release classifies invalid business data and keeps healthy fallback across launches", passed);

            using (var m = Open("renew"))
            {
                await Install(m, a);
                m.ConfirmHealthy();
                var active = m.Active;
                origin.PublishDescriptor(await GrantAsync("v1", 2));
                ShowcaseSmoke.Check(await m.UpdateAsync(origin.Endpoint, new UpdateOptions { AvailableBytes = _ => 0 }, token)
                    == UpdateStatus.Current && active == m.Active && events.Contains("renewed"),
                    "Release renews identical signed content without staging or replacing the runtime", passed);
            }
            using (var cold = Open("renew"))
            {
                origin.PublishDescriptor(a);
                try { await cold.UpdateAsync(origin.Endpoint, new UpdateOptions { RestoreOnStaleGrant = true }, token); }
                catch (InvalidDataException) when (cold.Active != null) { }
                ShowcaseSmoke.Check(cold.Active?.Runtime.Matches(1) == true && events.Contains("stale") &&
                    await Refused(cold, a), "Release rejects stale edges while restoring authenticated local content", passed);
                cold.ConfirmHealthy();
            }
            using (var offline = Open("renew"))
            {
                origin.Mode = "slow-descriptor";
                try
                {
                    await offline.UpdateAsync(origin.Endpoint, new UpdateOptions { SessionTimeoutSeconds = 1 }, token);
                    throw new InvalidOperationException("Expected descriptor timeout");
                }
                catch (IOException)
                {
                    ShowcaseSmoke.Check(offline.Active?.Runtime.Matches(1) == true,
                        "Release transport deadline leaves local recovery usable", passed);
                    offline.ConfirmHealthy();
                }
                finally { origin.Mode = null; }
            }

            origin.PublishDescriptor(a);
            await StartupShowcase.VerifyProtectedLoginAsync(origin.Endpoint, Dir("login"), policy, token, passed);
            ShowcaseSmoke.Check(true, "Release protected login survives repeated authentication rejection and cancellation", passed);
            Action confirm = null;
            IDisposable owner = null;
            var data = await LoadProtectedAsync(origin.Endpoint, Dir("entry"), policy, false, 0, token,
                (ready, lifetime) => { confirm = ready; owner = lifetime; });
            using (owner) confirm();
            using var restored = Open("entry");
            ShowcaseSmoke.Check(data.Coins == 10 && data.Reward == 7 && await restored.RestoreAsync(token) &&
                restored.Active.Runtime.Matches(1), "Release protected startup retains real content under a persistent root", passed);
            restored.ConfirmHealthy();
        }
    }
}
