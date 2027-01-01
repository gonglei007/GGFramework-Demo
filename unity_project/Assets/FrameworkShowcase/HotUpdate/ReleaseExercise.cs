using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using GGFramework.GGHotUpdate;
using GGFramework.GGLua;
using System.Runtime.InteropServices;

namespace GGFramework.Demo
{
    internal static partial class ReleaseExercise
    {
        internal static IEnumerator Run(string server, string root, List<string> passed, CancellationToken token, Action<long> transferred, Action protectionStep)
        {
            var task = RunAsync(server, root, passed, token, transferred, protectionStep);
            while (!task.IsCompleted) yield return null;
            task.GetAwaiter().GetResult();
        }

        private static async Task RunAsync(string server, string root, List<string> passed, CancellationToken token, Action<long> transferred, Action protectionStep)
        {
            var tables = new UpdateClient(root, "table");
            var assets = new UpdateClient(root, "asset");
            var options = new UpdateOptions { Retries = 0, CacheBytes = 0, PreferFullArchive = true };
            Uri Endpoint(string name) => new Uri(server + "hot-update/releases/" + name + ".json");
            Task<UpdateResult> Install(UpdateClient client, string name, string version = "1.2.3") =>
                client.UpdateAsync(Endpoint(name), version, options, token);
            var denied = await Install(tables, "table/v1", "1.3.0");
            ShowcaseSmoke.Check(denied.Status == UpdateStatus.Incompatible && tables.ReadActive() == null,
                "Release rejects incompatible client before install", passed);

            var first = await tables.UpdateAsync(Endpoint("table/v1"), "1.2.3", options, token,
                new HotfixQuery { group = "table", version = "1.2.3", channel = "demo", platform = "standalone",
                    clientLang = "zh-CN", branch = "demo", deviceId = "fixture" });
            ShowcaseSmoke.Check(first.UsedArchive && first.Downloaded == 0 &&
                File.ReadAllText(Path.Combine(first.Directory, "items.csv")).Contains("1,10"),
                "Release POST installs verified table ZIP", passed);
            var second = await Install(tables, "table/v2");
            ShowcaseSmoke.Check(second.ArchiveFailed && second.Reused == 1 && second.Downloaded == 2 &&
                File.ReadAllText(Path.Combine(second.Directory, "items.csv")).Contains("1,20"),
                "Release falls back from corrupt ZIP to changed reward and shop tables", passed);

            options.PreferFullArchive = false;
            using var lua = new LuaPatchSession<RewardVm>();
            void Activate(string directory) => lua.Activate(() => new RewardVm(directory), p =>
            {
                p.AddHotfixLuaFile("Reward", "Hotfix/Reward_HF.lua");
                if (!p.HasPatch("Reward", "Grant")) throw new InvalidDataException("Missing Lua patch");
            });
            int Grant(int value) => lua.Active.HasPatch("Reward", "Grant")
                ? Convert.ToInt32(lua.Active.CallPatch("Reward", "Grant", value)) : value;

            var v1 = await Install(assets, "asset/v1");
            Activate(v1.Directory);
            ShowcaseSmoke.Check(Grant(7) == 7 && !lua.Active.HasPatch("Reward", "Missing"),
                "Release executes the first Lua patch in ToLua", passed);
            var v2 = await Install(assets, "asset/v2");
            Activate(v2.Directory);
            ShowcaseSmoke.Check(Grant(7) == 14 && v2.Reused == 1 && v2.Downloaded == 1 &&
                !File.Exists(Path.Combine(v2.Directory, "obsolete.txt")) && File.Exists(Path.Combine(v1.Directory, "obsolete.txt")),
                "Release updates Lua from 7 to 14 and removes obsolete content", passed);
            var same = await Install(assets, "asset/v2");
            ShowcaseSmoke.Check(same.Status == UpdateStatus.Current && same.Directory == v2.Directory,
                "Release skips unchanged version", passed);
            File.WriteAllText(Path.Combine(v2.Directory, "shared.txt"), "corrupted");
            options.Confirm = (count, bytes, _) => Task.FromResult(count != 1 || bytes != 9);
            var declined = await Install(assets, "asset/v2");
            options.Confirm = null;
            var repaired = await Install(assets, "asset/v2");
            ShowcaseSmoke.Check(declined.Status == UpdateStatus.Declined && declined.Directory == v2.Directory &&
                repaired.Downloaded == 1 && File.ReadAllText(Path.Combine(repaired.Directory, "shared.txt")) == "unchanged",
                "Release can decline then repair same-size corruption at the same version", passed);
            bool rejected = false;
            try { await Install(assets, "asset/v3"); }
            catch (IOException) { rejected = true; }
            ShowcaseSmoke.Check(rejected && assets.ReadActive()?.Version == "v2" && Grant(7) == 14,
                "Release rejects bad Lua digest and keeps active VM", passed);
            // A digest failure never reaches the interpreter. Exercise the VM failure path separately.
            var live = lua.Active;
            string candidate = Path.Combine(root, "broken-candidate");
            Directory.CreateDirectory(Path.Combine(candidate, "Hotfix"));
            File.WriteAllText(Path.Combine(candidate, "Hotfix", "Reward_HF.lua"), "Reward_HF = { Grant = function(");
            bool invalid = false;
            try { Activate(candidate); }
            catch (InvalidDataException) { invalid = true; }
            ShowcaseSmoke.Check(invalid && ReferenceEquals(lua.Active, live) && Grant(7) == 14,
                "Release rejects Lua syntax errors without replacing the live VM", passed);
            var reopened = await Install(new UpdateClient(root, "asset"), "asset/v2");
            Activate(reopened.Directory);
            ShowcaseSmoke.Check(reopened.Status == UpdateStatus.Current && reopened.Directory == repaired.Directory &&
                !ReferenceEquals(lua.Active, live) && Grant(7) == 14,
                "Release reloads installed Lua v2 in a fresh VM", passed);
            options.ValidateContent = (_, __) => throw new InvalidDataException("Unsupported schema");
            bool vetoed = false;
            try { await Install(tables, "table/v3"); }
            catch (InvalidDataException error) when (error.Message == "Unsupported schema") { vetoed = true; }
            options.ValidateContent = null;
            ShowcaseSmoke.Check(vetoed && tables.ReadActive()?.Version == "v2",
                "Release rejects incompatible table schema before activation", passed);
            using var cancel = CancellationTokenSource.CreateLinkedTokenSource(token);
            options.Progress = (stage, _, __) => { if (stage == "activate") cancel.Cancel(); };
            bool cancelled = false;
            try { await tables.UpdateAsync(Endpoint("table/v3"), "1.2.3", options, cancel.Token); }
            catch (OperationCanceledException) { cancelled = true; }
            token.ThrowIfCancellationRequested();
            ShowcaseSmoke.Check(cancelled && tables.ReadActive()?.Version == "v2",
                "Release cancellation before activation preserves tables", passed);
            var activeTable = tables.ReadActive();
            var activeAssets = assets.ReadActive();
            ShowcaseSmoke.Check(activeTable?.DirectoryPath == second.Selected.DirectoryPath &&
                activeAssets?.DirectoryPath == repaired.Selected.DirectoryPath &&
                File.ReadAllText(Path.Combine(activeTable.DirectoryPath, "content", "items.csv")).Contains("1,20") &&
                Grant(7) == 14, "Release failed candidates preserve the readable table and live Lua reward", passed);
            var legacy = new UpdateClient(Path.Combine(root, "migration"), "asset");
            var migrated = await legacy.UpdateAsync(Endpoint("legacy"), "1.2.3",
                new UpdateOptions { AllowLegacyMd5 = true, Retries = 0 }, token);
            ShowcaseSmoke.Check(migrated.Downloaded == 1 && migrated.Selected.Manifest.files[0].hash.Length == 64 &&
                File.ReadAllText(Path.Combine(migrated.Directory, "items.csv")).Contains("1,5"),
                "Release migrates legacy MD5 list to SHA-256 installation", passed);
            await ExerciseSets(server, Path.Combine(root, "sets"), passed, token);
            await ExerciseShopRecovery(server, Path.Combine(root, "shop-recovery"), passed, token);
            await ExerciseDownloads(Path.Combine(root, "downloads"), passed, token, transferred);
            await ExerciseProtection(server, Path.Combine(root, "protected"), passed, token, protectionStep);
        }

        // Minimal numeric sample. No standard libraries or Unity bindings are opened in this isolated VM.
        private sealed class RewardVm : ILuaRuntime, IDisposable
        {
            private readonly string root;
            private IntPtr state;
            private const int Instructions = 1000000, Milliseconds = 250, Bytes = 4 * 1024 * 1024;
            private enum Result { Ok, Invalid, InstructionLimit, TimeLimit, MemoryLimit, Missing, BadResult }

            [DllImport("ggreward", CallingConvention = CallingConvention.Cdecl)]
            private static extern IntPtr gg_reward_open();
            [DllImport("ggreward", CallingConvention = CallingConvention.Cdecl)]
            private static extern void gg_reward_close(IntPtr vm);
            [DllImport("ggreward", CallingConvention = CallingConvention.Cdecl)]
            private static extern Result gg_reward_run(IntPtr vm, [In] byte[] source, int size,
                string module, string method, double argument, [Out] double[] result,
                int instructions, int milliseconds, int bytes);

            internal RewardVm(string root)
            {
                this.root = root;
                state = gg_reward_open();
                if (state == IntPtr.Zero) throw new InvalidOperationException("Cannot create bounded Lua VM");
            }

            private static void Check(Result status)
            {
                if (status != Result.Ok) throw new InvalidDataException("Reward VM: " + status);
            }

            public void Load(string relativePath)
            {
                string file = Path.Combine(root, relativePath);
                if (new FileInfo(file).Length > 256 * 1024) throw new InvalidDataException("Reward source too large");
                var data = File.ReadAllBytes(file);
                var status = gg_reward_run(state, data, data.Length, null, null, 0, null, Instructions, Milliseconds, Bytes);
                if (status != Result.Ok)
                    throw new InvalidDataException("Reward VM: " + status + " in " + Path.GetFileName(relativePath));
            }

            private Result Invoke(string name, double argument, double[] output)
            {
                var names = name.Split('.');
                if (names.Length != 2) return Result.Missing;
                return gg_reward_run(state, null, 0, names[0], names[1], argument, output,
                    Instructions, Milliseconds, Bytes);
            }

            public bool HasFunction(string name)
            {
                var status = Invoke(name, 0, null);
                if (status == Result.Missing) return false;
                Check(status);
                return true;
            }

            public object[] Call(string name, object[] args)
            {
                if (args.Length != 1) throw new InvalidDataException("Expected a single reward argument");
                var value = new double[1];
                Check(Invoke(name, Convert.ToDouble(args[0]), value));
                if (!(value[0] >= 0 && value[0] <= int.MaxValue && value[0] == Math.Truncate(value[0])))
                    throw new InvalidDataException("Expected an unsigned reward within Int32");
                return new object[] { (int)value[0] };
            }

            public void Dispose()
            {
                if (state != IntPtr.Zero) gg_reward_close(state);
                state = IntPtr.Zero;
            }
        }
    }
}
