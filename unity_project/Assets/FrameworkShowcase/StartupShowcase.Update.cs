using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using GGFramework.GGClient.Startup;
using UnityEngine;

namespace GGFramework.Demo
{
    public sealed partial class StartupShowcase
    {
        private static string ResumeRoot => Path.Combine(Application.persistentDataPath, "GGDemoResume-v2");

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private void DrawUpdate()
        {
            if (current?.Update is StartupUpdate update)
            {
                GUILayout.Label(update.Summary);
                var bar = GUILayoutUtility.GetRect(1, 8, GUILayout.ExpandWidth(true));
                GUI.Box(bar, GUIContent.none);
                bar.width *= update.Fraction;
                GUI.DrawTexture(bar, Texture2D.whiteTexture);
            }
            if (settings.UpdateEndpoint != null) return;
            GUILayout.Label("Persistent update · interrupt once, then resume here or after restart.");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Interrupt v2 at 50%")) Present(Mode.Interrupt);
            if (GUILayout.Button("Resume v2")) Present(Mode.Resume);
            if (GUILayout.Button("Cancel update")) { CancelCurrent(); status = "Cancelled"; }
            GUILayout.EndHorizontal();
        }

#endif
        private static bool HasPrefix(string root) =>
            Array.Exists(Directory.GetFiles(Path.Combine(root, ".downloads"), "*.part"),
                file => new FileInfo(file).Length == StartupUpdate.Size / 2);

        private static bool Ready(Request request) =>
            request.Update?.Completed == 3 && !request.Update.RolledBack &&
            request.Published?.Version == "v2" && request.Published.Coins == 20 &&
            request.Published.Text == "GGFramework hot update payload v2" && request.Published.Reward == 14 &&
            request.Update.Shop.Matches(2) && ReferenceEquals(request.Update.Shop.Table, request.Batch.Products);

        private async Task VerifyUpdatesAsync(List<string> rows)
        {
            string root = Path.Combine(Application.temporaryCachePath, "update-" + Guid.NewGuid().ToString("N"));
            Request Probe(string folder, string mode) => new Request(Mode.Resume)
                { ProbeRoot = Path.Combine(root, folder), Probe = mode };
            void Check(bool ok, string name) => Require(ok, "Update " + name, rows);
            async Task Complete(Request request)
            {
                var result = await Begin(request);
                if (!Ready(request) || !flow.TryTakeHandoff(result, out var lease))
                    throw new InvalidOperationException("Expected a coherent v2: " + request.Update?.Summary, result.Error);
                lease.Dispose();
            }
            async Task<Request> Interrupt(string folder)
            {
                var request = Probe(folder, "interrupt");
                var result = await Begin(request);
                if (result.State != StartupState.Failed || request.Published != null ||
                    request.Update?.Version != "v1" || !HasPrefix(request.ProbeRoot))
                    throw new InvalidOperationException("Expected a partial download and retained v1", result.Error);
                return request;
            }

            try
            {
                var first = await Interrupt("resume");
                Check(first.Update.Completed == 1 && first.Update.Requests == 1,
                    "Interrupted transfer leaves a half file without publishing");
                var retry = Probe("resume", "fast");
                await Complete(retry);
                Check(retry.Update.Completed == 3, retry.Update.Backend + " runs restore upgrade and read in order");
                Check(retry.Update.Range == "bytes=262144-" && retry.Update.Received == StartupUpdate.Size / 2,
                    "Retry receives only the remaining bytes over HTTP Range");
                Check(retry.Update.PlanSummary != null && retry.Published.UpdateSummary.Contains(retry.Update.PlanSummary),
                    "Plan summary survives the startup handoff");
                Check(retry.Update.CacheHits == 1 && retry.Update.Requests == 1,
                    "Verified table is reused without another payload request");
                Check(!HasPrefix(retry.ProbeRoot) && retry.Published.IsDisposed,
                    "Committed release clears the partial and hands off one coherent runtime");
                var currentVersion = Probe("resume", "fast");
                await Complete(currentVersion);
                Check(currentVersion.Update.Requests == 0 && currentVersion.Update.Received == 0,
                    "Reopening a current release downloads no payload");

                await Interrupt("changed");
                var changed = Probe("changed", "changed");
                await Complete(changed);
                Check(changed.Update.Range == null && changed.Update.Received == StartupUpdate.Size,
                    "Changed digest starts a fresh file without an old prefix");

                await Interrupt("ignore");
                var ignored = Probe("ignore", "ignore");
                await Complete(ignored);
                Check(ignored.Update.Range != null && ignored.Update.Received == StartupUpdate.Size,
                    "Origin ignoring Range safely replaces the partial");
                var transient = Probe("503", "transient");
                await Complete(transient);
                Check(transient.Update.Requests == 2 && transient.Update.Retries == 1,
                    "One transient 503 uses one transport retry");

                var old = Probe("cancel", "paced");
                var pending = Begin(old);
                while (!pending.IsCompleted && !(old.Update?.Received >= 32768)) await Awaitable.NextFrameAsync();
                Check(!pending.IsCompleted && old.Update.Fraction > 0 && old.Update.Fraction < 1,
                    "Live byte progress is visible before activation");
                CancelCurrent();
                var replacement = Probe("cancel", "fast");
                await Complete(replacement);
                Check((await pending).State == StartupState.Cancelled && old.Published == null && !old.Update.RolledBack,
                    "Explicit cancellation never falls back or publishes");
                Check(current == replacement && replacement.Update.Range != null && old.Update.Completed == 1,
                    "Immediate retry drains the previous writer and ignores late callbacks");
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        private async Task<bool> RunRestartProbeAsync(string[] args)
        {
            int index = Array.IndexOf(args, "--showcase-resume");
            if (index < 0) return false;
            Application.runInBackground = true;
            try
            {
                int output = Array.IndexOf(args, "--showcase-output");
                if (output < 0 || output + 1 >= args.Length || index + 1 >= args.Length)
                    throw new ArgumentException("Missing resume phase or output directory");
                string phase = args[index + 1];
                if (phase.StartsWith("shop-", StringComparison.Ordinal))
                {
                    string folder = args[output + 1];
                    string store = Path.Combine(folder, "shop-recovery");
                    if (Directory.Exists(store) == (phase == "shop-space"))
                        throw new IOException("Invalid shop restart state");
                    using var server = phase == "shop-loss" || phase == "shop-recover" ? null : new ShowcaseServer(BundleDirectory);
                    int active = await ReleaseExercise.ShopRecoveryStep(server?.Address, store, phase.Substring(5),
                        destroyCancellationToken, () =>
                        {
                            string marker = Path.Combine(folder, "prepared.txt");
                            File.WriteAllText(marker + ".tmp", "READY v2");
                            File.Move(marker + ".tmp", marker);
                        });
                    File.WriteAllText(Path.Combine(folder, phase + ".txt"), $"PASS {phase} v{active} V{active}");
                    Application.Quit(0);
                    return true;
                }
                if (phase != "interrupt" && phase != "resume") throw new ArgumentException("Unknown resume phase");
                string root = Path.Combine(args[output + 1], "release");
                bool first = phase == "interrupt";
                if (first ? Directory.Exists(root) : !HasPrefix(root)) throw new IOException("Invalid restart state");
                var request = new Request(first ? Mode.Interrupt : Mode.Resume) { ProbeRoot = root,
                    Probe = first ? "interrupt" : "fast" };
                var result = await Begin(request);
                var run = request.Update;
                if (first)
                {
                    if (result.State != StartupState.Failed || request.Published != null ||
                        run.Version != "v1" || !HasPrefix(root) || run.Requests != 1)
                        throw new InvalidOperationException("Expected interrupted v2 and retained v1", result.Error);
                }
                else
                {
                    if (!Ready(request) || run.Range != "bytes=262144-" || run.Received != StartupUpdate.Size / 2 ||
                        run.Requests != 1 || run.CacheHits != 1 || HasPrefix(root))
                        throw new InvalidOperationException("Invalid resume: " + run?.Summary, result.Error);
                    var (_, lobby) = await LoadLobbyAsync(request, result);
                    if (lobby.StartupData != request.Published || lobby.StartupData.IsDisposed)
                        throw new InvalidOperationException("Resume handoff failed");
                }
                File.WriteAllText(Path.Combine(args[output + 1], phase + ".txt"),
                    $"PASS {phase} {run.Backend} {run.Version} {StartupUpdate.Size / 2} {run.Range}");
                Application.Quit(0);
            }
            catch (Exception error) { Debug.LogException(error); Application.Quit(1); }
            return true;
        }
#endif
    }
}
