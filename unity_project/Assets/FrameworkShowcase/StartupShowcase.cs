using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using GGFramework.GGClient.Startup;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GGFramework.Demo
{
    public sealed class StartupShowcase : MonoBehaviour
    {
        public const string ScenePath = "Assets/FrameworkShowcase/Scenes/ClientStartup.unity";
        public const string LobbyPath = "Assets/FrameworkShowcase/Scenes/FrameworkShowcase.unity";

        private enum Mode { Normal, Fallback, Held }

        private sealed class Request
        {
            public Request(Mode mode)
            {
                Mode = mode;
                if (mode == Mode.Held) Gate = new TaskCompletionSource<bool>();
            }

            public Mode Mode { get; }
            public TaskCompletionSource<bool> Gate { get; }
            public bool Discarded { get; set; }
            public string Version { get; set; }
        }

        private StartupFlow flow;
        private StartupShowcaseSettings settings;
        private Request current;
        private Request stale;
        private string status = "Choose a startup scenario.";
        private bool entering;

        private void Awake()
        {
            try
            {
                settings = StartupShowcaseSettings.Load();
                if (!Application.CanStreamedLevelBeLoaded(settings.LobbyScene))
                    throw new InvalidDataException("Include the configured lobby scene in the build: " + settings.LobbyScene);
            }
            catch (Exception error)
            {
                status = "Startup configuration: " + error.Message;
                return;
            }
            flow = new StartupFlow(new[]
            {
                new StartupStage("Check local fixtures", CheckFixtures),
                new StartupStage("Check update and load data", context => PrepareAsync(current, context)),
                new StartupStage("Initialize lobby data", InitializeLobby)
            });
        }

        private static string BundleDirectory => Path.Combine(Application.streamingAssetsPath, "ShowcaseBundles");

        private Task CheckFixtures(StartupContext _)
        {
            string fixtures = Path.Combine(BundleDirectory, "HotUpdate/v1/checksums.json");
            if (settings.UpdateEndpoint == null && !File.Exists(fixtures))
                throw new FileNotFoundException("Build Sample Bundles before starting.");
            return Task.CompletedTask;
        }

        private Task InitializeLobby(StartupContext _)
        {
            if (string.IsNullOrEmpty(current.Version))
                throw new InvalidOperationException("Startup has no verified data version.");
            return Task.CompletedTask;
        }

        private async Task PrepareAsync(Request request, StartupContext context)
        {
            if (request.Gate != null)
            {
                // Simulate a provider that completes even after its caller cancelled.
                await request.Gate.Task;
                if (!context.IsCurrent)
                {
                    request.Discarded = true;
                    return;
                }
            }

            using var server = settings.UpdateEndpoint == null ? new ShowcaseServer(BundleDirectory) : null;
            using var update = new ShowcaseHotUpdate(settings.UpdateEndpoint?.AbsoluteUri ?? server.Address,
                settings.MaxDownloadRetries);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(settings.UpdateTimeoutSeconds));
            var token = deadline.Token;
            try
            {
                await DriveAsync(update.InstallStartupVersion("v1", token), token);
                string version = request.Mode == Mode.Fallback ? "v3" : "v2";
                try
                {
                    await DriveAsync(update.InstallStartupVersion(version, token), token);
                    if (request.Mode == Mode.Fallback)
                        throw new InvalidOperationException("The corrupt fixture unexpectedly passed verification.");
                }
                catch (Exception error) when (settings.AllowFallback &&
                    (error is IOException || error is InvalidDataException))
                {
                    version = "v1";
                }
                await DriveAsync(update.ReadStartupVersion(version), token);
                token.ThrowIfCancellationRequested();
                if (context.IsCurrent) request.Version = version;
            }
            catch (OperationCanceledException) when (!context.CancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException($"Startup update exceeded {settings.UpdateTimeoutSeconds} seconds.");
            }
        }

        private static async Task DriveAsync(IEnumerator routine, CancellationToken cancellation)
        {
            try
            {
                while (true)
                {
                    cancellation.ThrowIfCancellationRequested();
                    if (!routine.MoveNext()) break;
                    switch (routine.Current)
                    {
                        case IEnumerator nested:
                            await DriveAsync(nested, cancellation);
                            break;
                        case AsyncOperation operation:
                            while (!operation.isDone) await Awaitable.NextFrameAsync();
                            break;
                        case null:
                            await Awaitable.NextFrameAsync();
                            break;
                        default:
                            throw new InvalidOperationException("Unsupported yield in startup adapter.");
                    }
                }
            }
            finally
            {
                (routine as IDisposable)?.Dispose();
            }
        }

        private Task<StartupStatus> Begin(Request request)
        {
            CancelCurrent();
            current = request;
            return flow.RunAsync();
        }

        private void CancelCurrent()
        {
            if (flow.Current.State != StartupState.Running) return;
            flow.Cancel();
            if (current?.Gate != null && !current.Gate.Task.IsCompleted)
            {
                stale?.Gate?.TrySetResult(true);
                stale = current;
            }
        }

        private async void Present(Mode mode)
        {
            var request = new Request(mode);
            try
            {
                status = "Starting " + mode;
                var result = await Begin(request);
                if (!this || current != request || result.State == StartupState.Cancelled) return;
                if (result.State != StartupState.Succeeded)
                {
                    status = result.Stage + ": " + result.Error.Message;
                    return;
                }

                status = "Entering lobby with " + request.Version;
                entering = true;
                SceneManager.LoadSceneAsync(settings.LobbyScene);
            }
            catch (Exception error)
            {
                if (this && current == request) status = error.Message;
            }
        }

        private void OnGUI()
        {
            float width = Mathf.Min(510, Screen.width - 32);
            GUILayout.BeginArea(new Rect((Screen.width - width) / 2, 45, width, Screen.height - 60), GUI.skin.box);
            GUILayout.Label("<size=24>Client startup</size>", new GUIStyle(GUI.skin.label) { richText = true });
            GUILayout.Label(status);
            if (flow == null)
            {
                GUILayout.EndArea();
                return;
            }
            GUILayout.Label("Environment: " + settings.Environment);
            var step = flow.Current;
            GUILayout.Label($"{step.State}  ·  {step.CompletedStages}/{step.TotalStages}  {step.Stage}");
            if (stale?.Discarded == true) GUILayout.Label("Late result discarded.");
            GUI.enabled = !entering;
            if (GUILayout.Button("Start normally · activate v2")) Present(Mode.Normal);
            string fallbackLabel = settings.AllowFallback ? "Reject corrupt update · use v1" : "Reject corrupt update · stop";
            if (GUILayout.Button(fallbackLabel)) Present(Mode.Fallback);
            if (GUILayout.Button("Hold a callback")) Present(Mode.Held);
            if (GUILayout.Button("Cancel")) { CancelCurrent(); status = "Cancelled"; }
            if (GUILayout.Button("Retry from start")) Present(current?.Mode ?? Mode.Normal);
            if (GUILayout.Button("Deliver the old callback")) stale?.Gate?.TrySetResult(true);
            if (GUILayout.Button("Continue the current attempt")) current?.Gate?.TrySetResult(true);
            GUI.enabled = true;
            GUILayout.EndArea();
        }

        private void OnDestroy()
        {
            flow?.Dispose();
            current?.Gate?.TrySetResult(true);
            stale?.Gate?.TrySetResult(true);
        }

        public async Task<string> VerifyAsync()
        {
            if (flow == null) throw new InvalidOperationException(status);
            var rows = new List<string>();
            var normal = new Request(Mode.Normal);
            Require((await Begin(normal)).State == StartupState.Succeeded && normal.Version == "v2",
                "Startup activates and reads v2", rows);
            await VerifyLobbyAsync();
            Require(true, "Normal startup enters the lobby", rows);

            var fallback = new Request(Mode.Fallback);
            Require((await Begin(fallback)).State == StartupState.Succeeded && fallback.Version == "v1",
                "Startup rejects corrupt v3 and reads retained v1", rows);
            await VerifyLobbyAsync();
            Require(true, "Fallback startup enters the lobby", rows);

            var old = new Request(Mode.Held);
            var pending = Begin(old);
            CancelCurrent();
            Require(flow.Current.State == StartupState.Cancelled, "Cancel immediately invalidates startup", rows);
            var replacement = new Request(Mode.Held);
            var retry = Begin(replacement);
            old.Gate.SetResult(true);
            Require((await pending).State == StartupState.Cancelled && old.Discarded &&
                old.Version == null && replacement.Version == null && flow.Current.State == StartupState.Running,
                "Late result cannot publish or advance the retry", rows);
            replacement.Gate.SetResult(true);
            Require((await retry).State == StartupState.Succeeded && replacement.Version == "v2",
                "Retry completes with its own data", rows);
            return "SUCCESS\n" + string.Join("\n", rows) + "\n";
        }

        private async Task VerifyLobbyAsync()
        {
            await SceneManager.LoadSceneAsync(settings.LobbyScene, LoadSceneMode.Additive);
            var lobby = SceneManager.GetSceneByPath(settings.LobbyScene);
            try
            {
                if (!lobby.isLoaded || !Array.Exists(lobby.GetRootGameObjects(), root => root.GetComponent<FrameworkShowcase>()))
                    throw new InvalidOperationException("Cannot find the real showcase lobby.");
            }
            finally
            {
                if (lobby.isLoaded) await SceneManager.UnloadSceneAsync(lobby);
            }
        }

        private static void Require(bool condition, string message, List<string> rows)
        {
            if (!condition) throw new InvalidOperationException(message);
            rows.Add("PASS: " + message);
        }

#if !UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void OpenFromCommandLine()
        {
            var args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, "--startup") >= 0 || Array.IndexOf(args, "--showcase-startup") >= 0)
                SceneManager.LoadSceneAsync(ScenePath);
        }

        private async void Start()
        {
            var args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, "--showcase-startup") < 0) return;
            Application.runInBackground = true;
            int index = Array.IndexOf(args, "--showcase-output");
            string output = index >= 0 && index + 1 < args.Length ? args[index + 1] : Application.temporaryCachePath;
            Directory.CreateDirectory(output);
            string report = Path.Combine(output, "startup-results.txt");
            try
            {
                File.WriteAllText(report, await VerifyAsync());
                Application.Quit(0);
            }
            catch (Exception error)
            {
                File.WriteAllText(report, "FAILURE\n" + error + "\n");
                Debug.LogException(error);
                Application.Quit(1);
            }
        }
#endif
    }
}
