using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using GGFramework.GGHotUpdate;
using Newtonsoft.Json.Linq;

namespace GGFramework.Demo
{
    internal static partial class ReleaseExercise
    {
        // Copy committed v2/v1 installations. Each fault owns its files and reopens a new manager.
        private static async Task ExerciseRecovery(string server, string seed, List<string> passed, CancellationToken token)
        {
            var groups = new[] { "table", "bundle", "asset" };
            var options = new UpdateOptions { Retries = 0 };
            Uri Url(string id) => new Uri(server + "hot-update/releases/release-sets/" + id + ".json");
            string Copy(string name)
            {
                string dir = seed + "-" + name;
                foreach (var path in Directory.GetFiles(seed, "*", SearchOption.AllDirectories))
                {
                    if (path.EndsWith(".writer", StringComparison.Ordinal)) continue;
                    string target = Path.Combine(dir, path.Substring(seed.Length + 1));
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    File.Copy(path, target);
                }
                return dir;
            }
            string Selector(string root) => Path.Combine(root, "release-selection.json");
            void Damage(string root, int version)
            {
                foreach (var file in Directory.GetFiles(root, "items.csv", SearchOption.AllDirectories))
                    if (File.ReadAllText(file).Contains("1," + version + "0"))
                    {
                        File.WriteAllText(file, "id,coins\n1,99\n");
                        return;
                    }
                throw new InvalidDataException("Missing damage fixture");
            }
            HotUpdateManager<RewardContent> Open(string dir, string client = "1.2.3",
                Func<ReleaseInfo, bool> authorize = null, Action<ReleaseView> before = null) =>
                new HotUpdateManager<RewardContent>(dir, client, groups, (files, ct) =>
                {
                    ct.ThrowIfCancellationRequested();
                    before?.Invoke(files);
                    return Task.FromResult(RewardContent.Open(files));
                }, authorize);

            string single = seed + "-single";
            using (var first = Open(single)) await first.UpdateAsync(Url("v1"), options, token);
            Damage(single, 1);
            using (var repaired = Open(single))
                ShowcaseSmoke.Check(await repaired.UpdateAsync(Url("v2"), options, token) == UpdateStatus.Installed &&
                    repaired.Active.Runtime.Matches(2) && repaired.RecoveryError != null && !await repaired.RollbackAsync(token),
                    "Release set repairs a damaged sole installation online", passed);

            string both = Copy("both");
            Damage(both, 1);
            Damage(both, 2);
            using (var repaired = Open(both))
                ShowcaseSmoke.Check(!await repaired.RestoreAsync(token) && repaired.Active == null &&
                    await repaired.UpdateAsync(Url("v2"), options, token) == UpdateStatus.Installed &&
                    repaired.Active.Runtime.Matches(2) && !await repaired.RollbackAsync(token),
                    "Release set repairs two damaged installations without retaining a broken rollback", passed);

            string upgrade = seed + "-upgrade";
            using (var old = Open(upgrade))
            {
                await old.UpdateAsync(Url("baseline"), options, token);
                await old.UpdateAsync(Url("v1"), options, token);
            }
            int prepared = 0;
            using (var newer = Open(upgrade, "1.3.0", before: _ => prepared++))
                ShowcaseSmoke.Check(await newer.UpdateAsync(Url("v2"), options, token) == UpdateStatus.Installed &&
                    newer.RecoveryError is AggregateException && prepared == 1 && newer.Active.Runtime.Matches(2) &&
                    !await newer.RollbackAsync(token), "Release set upgrades the client with two incompatible cached sets", passed);
            using (var reopened = Open(upgrade, "1.3.0"))
                ShowcaseSmoke.Check(await reopened.RestoreAsync(token) && reopened.Active.Runtime.Matches(2),
                    "Release set reopens the compatible replacement offline", passed);

            string backup = Copy("backup");
            string primary = Selector(backup);
            string committed = File.ReadAllText(primary);
            File.WriteAllText(primary, "{");
            using (var restored = Open(backup))
                ShowcaseSmoke.Check(await restored.RestoreAsync(token) && restored.Active.Runtime.Matches(2) &&
                    restored.RecoveryError != null && !restored.IsMemoryOnly && File.ReadAllText(primary) == committed &&
                    await restored.RollbackAsync(token) && restored.Active.Runtime.Matches(1),
                    "Release set restores both committed pointers from a backup after truncation", passed);
            File.WriteAllText(primary, "{}");
            File.WriteAllText(primary + ".bak", "{}");
            using (var clean = Open(backup))
                ShowcaseSmoke.Check(!await clean.RestoreAsync(token) && clean.Active == null &&
                    await clean.UpdateAsync(Url("v2"), options, token) == UpdateStatus.Installed &&
                    clean.Active.Runtime.Matches(2) && !await clean.RollbackAsync(token),
                    "Release set redownloads after both selectors break without guessing from directories", passed);

            string legacy = Copy("legacy");
            string oldPath = Selector(legacy);
            var oldSelection = JObject.Parse(File.ReadAllText(oldPath));
            oldSelection.Remove("checksum");
            File.WriteAllText(oldPath, oldSelection.ToString());
            File.Delete(oldPath + ".bak");
            using (var reader = Open(legacy))
                ShowcaseSmoke.Check(await reader.RestoreAsync(token) && reader.Active.Runtime.Matches(2) &&
                    File.Exists(oldPath + ".bak") && reader.PersistenceError == null,
                    "Release set bootstraps a backup for a preview 2 selector offline", passed);
            File.Delete(oldPath);
            using (var reader = Open(legacy))
                ShowcaseSmoke.Check(await reader.RestoreAsync(token) && reader.Active.Runtime.Matches(2) &&
                    File.Exists(oldPath) && !reader.IsMemoryOnly,
                    "Release set recreates a missing primary from its committed mirror", passed);

            string failed = Copy("write");
            string targetFile = Selector(failed);
            using (var writer = Open(failed))
            {
                if (!await writer.RestoreAsync(token)) throw new InvalidDataException("Missing write fixture");
                var active = writer.Active;
                File.Move(targetFile, targetFile + ".saved");
                Directory.CreateDirectory(targetFile);
                bool aborted = false;
                try { await writer.RollbackAsync(token); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { aborted = true; }
                Directory.Delete(targetFile);
                File.Move(targetFile + ".saved", targetFile);
                ShowcaseSmoke.Check(aborted && writer.Active == active && active.Runtime.Matches(2) &&
                    File.ReadAllText(targetFile + ".bak") == committed,
                    "Release set requires a durable commit for explicit rollback", passed);
            }

            string transient = Copy("transient");
            using (var reader = Open(transient, before: files =>
            {
                if (files.Version == "v2") throw new IOException("Temporary read failure");
            }))
                ShowcaseSmoke.Check(await reader.RestoreAsync(token) && reader.Active.Runtime.Matches(1) &&
                    reader.IsMemoryOnly && File.ReadAllText(Selector(transient)) == committed,
                    "Release set preserves the durable choice during a transient read failure", passed);
            using (var reader = Open(transient))
                ShowcaseSmoke.Check(await reader.RestoreAsync(token) && reader.Active.Runtime.Matches(2),
                    "Release set retries the original choice after IO resumes", passed);

            string blocked = Copy("blocked");
            Damage(blocked, 2);
            string path = Selector(blocked);
            // Block the rename deterministically even on platforms ignoring file sharing locks.
            using (var reader = Open(blocked, before: _ =>
            {
                File.Move(path, path + ".saved");
                Directory.CreateDirectory(path);
            }))
                ShowcaseSmoke.Check(await reader.RestoreAsync(token) && reader.IsMemoryOnly &&
                    reader.PersistenceError != null && reader.Active.Runtime.Matches(1),
                    "Release set serves a verified offline fallback when selector repair cannot be written", passed);
            Directory.Delete(path);
            File.Move(path + ".saved", path);
            using (var reader = Open(blocked))
                ShowcaseSmoke.Check(await reader.RestoreAsync(token) && reader.Active.Runtime.Matches(1) &&
                    !reader.IsMemoryOnly && !await reader.RollbackAsync(token),
                    "Release set persists the healthy fallback once storage is writable", passed);

            string withdrawn = Copy("withdrawn");
            using (var fallback = Open(withdrawn, authorize: info => info.version != "v2"))
            {
                if (!await fallback.RestoreAsync(token) || !fallback.IsMemoryOnly)
                    throw new InvalidDataException("Expected temporary v1");
                var live = fallback.Active;
                string record = Selector(withdrawn);
                File.Move(record, record + ".saved");
                Directory.CreateDirectory(record);
                bool commitFailed = false;
                try { await fallback.UpdateAsync(Url("v1"), options, token); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { commitFailed = true; }
                Directory.Delete(record);
                File.Move(record + ".saved", record);
                ShowcaseSmoke.Check(commitFailed && fallback.PersistenceError != null && fallback.IsMemoryOnly &&
                    fallback.Active == live && live.Runtime.Matches(1) && File.ReadAllText(record) == committed,
                    "Release set never acknowledges a server rollback when persistence is blocked", passed);
                ShowcaseSmoke.Check(await fallback.UpdateAsync(Url("v1"), options, token) == UpdateStatus.Current &&
                    fallback.Active == live && !fallback.IsMemoryOnly && fallback.PersistenceError == null &&
                    File.ReadAllText(record) != committed && File.ReadAllText(record) == File.ReadAllText(record + ".bak"),
                    "Release set commits an online match for a memory only fallback without replacing the VM", passed);
            }
            bool stable = true;
            for (int i = 0; i < 2; ++i)
            {
                using var reopened = Open(withdrawn);
                stable &= await reopened.RestoreAsync(token) && reopened.Active.Runtime.Matches(1);
            }
            ShowcaseSmoke.Check(stable, "Release set keeps the server rollback across two offline restarts", passed);

            // Model process termination before Save and on either side of the primary rename.
            string crash = Copy("pending");
            string Pending(string id, bool owned)
            {
                string dir = Path.Combine(crash, id);
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, ".gg-pending"), id);
                if (owned) File.WriteAllText(Path.Combine(dir, ".gg-owned"), id);
                return dir;
            }
            var pointers = JObject.Parse(File.ReadAllText(Selector(crash)));
            string orphan = Pending(Guid.NewGuid().ToString("N"), true);
            string foreign = Pending(Guid.NewGuid().ToString("N"), false);
            string saved = Pending((string)pointers["active"]["id"], true);
            string previous = Pending((string)pointers["previous"]["id"], true);
            using (var reopened = Open(crash))
                ShowcaseSmoke.Check(await reopened.RestoreAsync(token) && !Directory.Exists(orphan) &&
                    Directory.Exists(foreign) && Directory.Exists(saved) && Directory.Exists(previous) &&
                    reopened.Active.Runtime.Matches(2) && await reopened.RollbackAsync(token) && reopened.Active.Runtime.Matches(1),
                    "Release set cleans interrupted candidates before download and protects both pointers", passed);

            string repairedMirror = Copy("cleanup");
            string retired = Guid.NewGuid().ToString("N");
            string retiredDir = Path.Combine(repairedMirror, retired);
            Directory.CreateDirectory(retiredDir);
            File.WriteAllText(Path.Combine(retiredDir, ".gg-owned"), retired);
            File.WriteAllText(Selector(repairedMirror) + ".bak", "truncated");
            using (var cleaner = Open(repairedMirror))
                ShowcaseSmoke.Check(await cleaner.RestoreAsync(token) && cleaner.PersistenceError == null &&
                    !Directory.Exists(retiredDir) && cleaner.Active.Runtime.Matches(2) && await cleaner.RollbackAsync(token) &&
                    cleaner.Active.Runtime.Matches(1),
                    "Release set prunes retired installations after healing a stale mirror", passed);

            string policy = Copy("policy");
            prepared = 0;
            bool Allow(ReleaseInfo info) => info.group != "asset" || info.version != "v2";
            using (var guarded = Open(policy, authorize: Allow, before: _ => prepared++))
            {
                bool refused = false;
                if (!await guarded.RestoreAsync(token)) throw new InvalidDataException("Missing authorized fallback");
                try { await guarded.RollbackAsync(token); }
                catch (UnauthorizedAccessException) { refused = true; }
                ShowcaseSmoke.Check(refused && prepared == 1 && guarded.Active.Runtime.Matches(1) &&
                    File.ReadAllText(Selector(policy)) == committed,
                    "Release set checks authorization before restoring or rolling back Lua", passed);
            }
            prepared = 0;
            using (var denied = Open(policy, before: _ => prepared++))
            {
                bool refused = false;
                try { await denied.UpdateAsync(Url("v2"), new UpdateOptions { Authorize = _ => false }, token); }
                catch (InvalidDataException) { refused = true; }
                bool rollbackDenied = false;
                try { await denied.RollbackAsync(token); }
                catch (UnauthorizedAccessException) { rollbackDenied = true; }
                ShowcaseSmoke.Check(refused && rollbackDenied && prepared == 0 && denied.Active == null,
                    "Release set applies update authorization before any cached or remote factory", passed);
            }
        }
    }
}
