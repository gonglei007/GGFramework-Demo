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
        // The production-shaped path takes only pinned public keys. It never signs a response.
        internal static async Task<(string Version, string Text, int Coins, int Reward)> LoadProtectedAsync(
            Uri endpoint, string root, ReleaseProtection policy, bool allowFallback, int retries,
            CancellationToken token, Action<Action, IDisposable> handoff)
        {
            var manager = new HotUpdateManager<RewardContent>(root, "1.2.3", new[] { "table", "bundle", "asset" },
                (files, _) => Task.FromResult(RewardContent.Open(files)), null, policy,
                e => Debug.Log($"GGHotUpdate {e.Stage} {e.Version} {e.Reason} bytes={e.PayloadBytes} retries={e.Retries} ms={e.TransferMilliseconds}"));
            try
            {
                try { await manager.UpdateAsync(endpoint, new UpdateOptions { Retries = retries }, token); }
                catch (IOException) when (allowFallback && manager.Active != null) { }
                catch (InvalidDataException) when (allowFallback && manager.Active != null) { }
                token.ThrowIfCancellationRequested();
                var active = manager.Active ?? throw new InvalidDataException("No eligible release for this client");
                var result = (active.Files.Version, active.Runtime.Payload, active.Runtime.Coins, active.Runtime.Grant(7));
                handoff(manager.ConfirmHealthy, manager);
                return result;
            }
            catch { manager.Dispose(); throw; }
        }

        private static async Task ExerciseProtection(string server, string root, List<string> passed, CancellationToken token)
        {
            // Ephemeral test origin only. Neither key nor grant is shipped with the player.
            // Mono's default RSA provider can ignore KeySize assignment after construction.
            using var rsa = new RSACryptoServiceProvider(2048) { PersistKeyInCsp = false };
            var pub = rsa.ExportParameters(false);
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
                (view, _) => Task.FromResult(RewardContent.Open(view)), null, policy, e => { events.Add(e.Stage); transferred += e.PayloadBytes; });
            string Grant(string id, int sequence, string[] withdrawn = null, int rollout = 100,
                string channel = "qa", int validity = 3600, string platform = "demo")
            {
                var file = Path.Combine(ShowcaseFiles.Root, "ShowcaseBundles", "Releases", "release-sets", id + ".json");
                var set = JsonUtility.FromJson<ReleaseSet>(File.ReadAllText(file));
                var baseUrl = new Uri(server + "hot-update/releases/release-sets/");
                foreach (var group in set.groups)
                    group.dataUrlList = group.dataUrlList.Select(x => new Uri(baseUrl, x).AbsoluteUri).ToArray();
                var raw = Encoding.UTF8.GetBytes(JsonUtility.ToJson(new ReleaseGrant
                {
                    keyId = key.id, release = set, channel = channel, platform = platform, sequence = sequence,
                    revoked = withdrawn ?? Array.Empty<string>(), rollout = rollout,
                    expiresUtc = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + validity
                }));
                return JsonUtility.ToJson(new SignedRelease { keyId = key.id, payload = Convert.ToBase64String(raw),
                    signature = Convert.ToBase64String(rsa.SignData(raw, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)) });
            }
            Task<UpdateStatus> Install(HotUpdateManager<RewardContent> m, string descriptor)
            {
                origin.PublishDescriptor(descriptor);
                return m.UpdateAsync(origin.Endpoint, null, token);
            }
            async Task<bool> Refused(HotUpdateManager<RewardContent> m, string descriptor)
            {
                try { await Install(m, descriptor); return false; }
                catch (InvalidDataException) { return true; }
            }

            string a = Grant("v1", 1), b = Grant("v2", 2);
            using (var m = Open("trust"))
            {
                var modified = JsonUtility.FromJson<SignedRelease>(a);
                modified.payload = JsonUtility.FromJson<SignedRelease>(b).payload;
                ShowcaseSmoke.Check(await Refused(m, JsonUtility.ToJson(modified)) &&
                    await Refused(m, "{}") && await Refused(m, Grant("v1", 1, validity: -1)) &&
                    await Refused(m, Grant("v1", 1, channel: "other")) &&
                    await Refused(m, Grant("v1", 1, platform: "other")) && m.Active == null,
                    "Release protection rejects invalid signature expiry channel and platform before activation", passed);
                ShowcaseSmoke.Check(await Install(m, a) == UpdateStatus.Installed && m.Active.Runtime.Matches(1),
                    "Release protection installs an authenticated table Bundle and Lua set", passed);
                m.ConfirmHealthy();
                ShowcaseSmoke.Check(await Install(m, Grant("v2", 2, rollout: 10)) == UpdateStatus.Declined &&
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
                await Install(m, Grant("v1", 3, new[] { "v2" }));
                ShowcaseSmoke.Check(bad.Closed && m.Active.Runtime.Matches(1) && !await m.RollbackAsync(token),
                    "Release protection withdraws the bad runtime and blocks manual rollback", passed);
                m.ConfirmHealthy();
                File.WriteAllText(Path.Combine(m.Active.Files.DirectoryFor("table"), "items.csv"), "damaged");
            }
            using (var reopened = Open("withdraw"))
                ShowcaseSmoke.Check(!await reopened.RestoreAsync(token) && reopened.Active == null &&
                    await Refused(reopened, Grant("v2", 4)) && reopened.Active == null,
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

            origin.PublishDescriptor(a);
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
