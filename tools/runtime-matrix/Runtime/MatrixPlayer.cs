using System;
using System.IO;
using System.Threading.Tasks;
using GGFramework.GGHotUpdate;
using UnityEngine;

public static class MatrixPlayer
{
    private sealed class Content : IDisposable
    {
        internal int Coins, Grant;
        internal string Payload;
        internal IDisposable Code;
        public void Dispose() => Code?.Dispose();
    }

    private static void Require(bool success, string message)
    {
        if (!success) throw new Exception(message);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static async void Start()
    {
        try
        {
            var args = Environment.GetCommandLineArgs();
            var arg = Array.IndexOf(args, "--matrix");
            if (arg < 0) return;
            var root = args[arg + 1];
            var endpoint = args[arg + 2];
            var phase = args[arg + 3];
            var policy = JsonUtility.FromJson<ReleaseProtection>(File.ReadAllText(root + "/keys.json"));
            string host = "matrix-StandaloneWindows64";
#if UNITY_ANDROID
            host = "matrix-Android";
#endif
#if GG_HYBRID
            host = Resources.Load<TextAsset>("MatrixHost").text;
            var binding = new HybridCode(host, new[] { "MatrixMath", "MatrixRules" }, "MatrixEntry",
                () => new[] { Resources.Load<TextAsset>("MatrixMetadata").bytes });
            var groups = new[] { "table", "bundle", "code" };
#else
            var binding = new ResourcesOnly(host);
            var groups = new[] { "table", "bundle" };
#endif
            bool loadFault = phase == "load-first" || phase == "load-second";
            Content Prepare(ReleaseView view)
            {
                var content = new Content();
                try
                {
                    content.Coins = int.Parse(File.ReadAllLines(view.DirectoryFor("table") + "/items.csv")[1].Split(',')[1]);
                    var bundle = AssetBundle.LoadFromFile(view.DirectoryFor("bundle") + "/payload" + view.Version);
                    Require(bundle, "Cannot load bundle");
                    try { content.Payload = bundle.LoadAllAssets<TextAsset>()[0].text; }
                    finally { bundle.Unload(true); }
#if GG_HYBRID
                    var code = binding.Open(view);
                    content.Code = code;
                    // Real metadata and DLLs are resident. Model a load error without reflection wrapping.
                    if (loadFault && view.Version == "v2")
                        throw new FileLoadException("Injected binding failure");
                    content.Grant = (int)code.Entry.GetMethod("Grant").Invoke(null, new object[] { phase == "fault" ? -1 : 7 });
#else
                    content.Grant = 7;
#endif
                    return content;
                }
                catch { content.Dispose(); throw; }
            }

            using var interruption = new System.Threading.CancellationTokenSource();
            bool held = false;
            using var manager = new HotUpdateManager<Content>(root, "1.2.3", groups,
                (view, _) => Task.FromResult(Prepare(view)), null, policy, e =>
                {
                    if (phase == "pause-interrupt" && e.Stage == "renewed" && e.Version == "v1")
                        interruption.Cancel();
                    if (e.Stage == "promotion-held" && e.Version == "v2" && e.Sequence == 3) held = true;
                }, binding);
            void Verify(int n)
            {
                var active = manager.Active;
                var value = active.Runtime;
                Require(active.Files.Version == "v" + n && value.Coins == n * 10 &&
                    value.Payload == "Bundle v" + n && value.Grant == (binding.Runtime == "None" ? 7 : 7*n),
                    "Mixed content or wrong rule at " + active.Files.Version + ": " + value.Grant);
            }
            if (phase == "pause-interrupt")
            {
                try
                {
                    await manager.UpdateAsync(new Uri(endpoint + "pause.grant"), null, interruption.Token);
                    throw new Exception("Expected cancellation before queue replacement");
                }
                catch (OperationCanceledException) when (interruption.IsCancellationRequested) { }
                Require(manager.Active == null && manager.HasQueuedRelease, "Lost interruption window");
            }
            else if (phase == "fault" || loadFault)
            {
                bool rejected = false;
                try { await manager.RestoreAsync(); }
                catch (InvalidOperationException error) when (error.InnerException is InvalidDataException &&
                    error.ToString().Contains(loadFault ? "Injected binding failure" : "Injected entry failure")) { rejected = true; }
                Require(rejected && binding.RequiresRestart && manager.Active == null &&
                    !manager.HasQueuedRelease, "Failed DLL must require restart and leave no queued candidate");
            }
            else if (phase == "install" || phase == "arm" || phase == "load-arm" || phase == "pause-arm" || phase == "business-arm")
            {
                Require(await manager.UpdateAsync(new Uri(endpoint + "v1.grant")) == UpdateStatus.Installed, "Install");
                Verify(1);
                manager.ConfirmHealthy();
                var result = await manager.UpdateAsync(new Uri(endpoint + "v2.grant"));
#if GG_HYBRID
                Require(result == UpdateStatus.NextLaunch && manager.HasQueuedRelease, "Queue");
                Verify(1);
#else
                Require(result == UpdateStatus.Installed, "Upgrade");
                Verify(2);
                manager.ConfirmHealthy();
#endif
            }
            else if (phase == "business-fail")
            {
                Require(await manager.RestoreAsync(), "Expected v2 startup");
                Verify(2);
                var attempt = manager.Active.StartupAttemptId;
                for (int report = 0; report < 2; ++report)
                    Require(await manager.ReportUnhealthyAndRollbackAsync(attempt, "first-screen") ==
                        UpdateStatus.RestartRequired && manager.Active == null, "Reject unconfirmed DLL");
            }
            else
            {
                Require(await manager.RestoreAsync(), "Recovery: " + manager.RecoveryError);
                Verify(phase == "rollback" ? 2 : 1);
                manager.ConfirmHealthy();
                if (phase == "pause-offline")
                    Require(held && manager.HasQueuedRelease, "Old DLL must wait for online reconciliation");
                if (phase == "load-retry")
                {
                    Require(await manager.UpdateAsync(new Uri(endpoint + "v2.grant")) == UpdateStatus.NextLaunch,
                        "First failure must allow a controlled retry");
                    Verify(1);
                }
                if (phase == "rollback")
                {
#if GG_HYBRID
                    Require(await manager.QueueRollbackAsync() == UpdateStatus.NextLaunch, "Rollback queue");
                    Verify(2);
#else
                    Require(await manager.RollbackToAsync("v2", "v1", "resource-17") == UpdateStatus.Installed,
                        "Targeted rollback");
                    Verify(1);
                    manager.ConfirmHealthy();
                    Require(await manager.RollbackToAsync("v2", "v1", "resource-17") == UpdateStatus.Current,
                        "Repeated rollback");
                    Verify(1);
#endif
                }
            }
            Debug.Log("MATRIX PASS " + binding.Runtime + " " + phase);
            Application.Quit(0);
        }
        catch (Exception e) { Debug.LogException(e); Application.Quit(1); }
    }
}
