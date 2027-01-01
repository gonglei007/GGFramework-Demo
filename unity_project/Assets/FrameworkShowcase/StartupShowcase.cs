using System;
using GGFramework.Demo.Orchestration;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using GGFramework.GGClient.Startup;
using GGFramework.GGUser.Auth;
using GGFramework.GGUser.Startup;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GGFramework.Demo
{
    public sealed partial class StartupShowcase : MonoBehaviour
    {
        public const string ScenePath = "Assets/FrameworkShowcase/Scenes/ClientStartup.unity";
        public const string LobbyPath = "Assets/FrameworkShowcase/Scenes/FrameworkShowcase.unity";

        private enum Mode { Resume, Interrupt, Normal, Orchestrated, Fallback, FailInitialization, Held, Online, RejectAuthentication, OnlineFailInitialization, OnlineHeld }

        internal sealed class LobbyData : IDisposable
        {
            private TextAsset payload;

            public LobbyData(string version, string text, int coins = 0, int reward = 0)
            {
                Version = version;
                Coins = coins;
                Reward = reward;
                payload = new TextAsset(text);
            }

            public string Version { get; }
            public string UpdateSummary { get; set; }
            public int UpdateRetries { get; set; } = -1;
            public string AsyncSummary { get; set; }
            public LobbyPreload Preload { get; set; }
            public int Coins { get; }
            public int Reward { get; }
            public string Text => payload.text;
            public bool IsDisposed => payload == null;

            public void Dispose()
            {
                if (payload == null) return;
                Destroy(payload);
                payload = null;
            }
        }

        private sealed class Request
        {
            public Request(Mode mode)
            {
                Mode = mode;
                if (mode == Mode.Held || mode == Mode.OnlineHeld) Gate = new TaskCompletionSource<bool>();
                if (mode == Mode.OnlineHeld)
                {
                    LoginStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    ReplyHeld = new TaskCompletionSource<bool>();
                }
            }

            public Mode Mode { get; }
            public StartupUpdate Update;
            public string ProbeRoot;
            public string Probe;
            public int Limit = 2;
            public string Missing;
            public int PauseAfter = -1;
            public LobbyPreload Batch;
            public bool Authenticating { get; set; }
            public bool ExternalExit { get; set; }
            public Action ConfirmHealthy { get; set; }
            public IDisposable ExtraResource { get; set; }
            public bool IsOnline => Mode == Mode.Online || Mode == Mode.RejectAuthentication ||
                Mode == Mode.OnlineFailInitialization || Mode == Mode.OnlineHeld;
            public TaskCompletionSource<bool> Gate { get; }
            public TaskCompletionSource<bool> LoginStarted { get; }
            public TaskCompletionSource<bool> ReplyHeld { get; }
            public bool Discarded { get; set; }
            public LobbyData Prepared { get; set; }
            public LobbyData Published { get; set; }
            public ShowcaseServer AuthServer { get; set; }
            public int ProtectedRound;
            public bool TraceStartup;
            public long LoginStatus;
            public GameServerSession CreatedSession { get; set; }
            public GameServerSession AuthenticatedSession { get; set; }
        }

        // Cancel() invalidates callbacks synchronously, but transport teardown is asynchronous.
        private readonly SemaphoreSlim updateGate = new SemaphoreSlim(1, 1);
        private StartupFlow flow;
        private StartupFlow offlineFlow;
        private StartupFlow onlineFlow;
        private StartupShowcaseSettings settings;
        private Request current;
        private Request stale;
        private string status = "Choose a startup scenario.";
        private bool entering;
        private Vector2 scroll;

        private SkyportUI.Backdrops backdrops;

        private void Awake()
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR && DEVELOPMENT_BUILD
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--boot-regression") >= 0)
            {
                enabled = false;
                gameObject.AddComponent<ClientBootRecoveryPlayer>();
                return;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--scopes-regression") >= 0)
            {
                enabled = false;
                gameObject.AddComponent<ScopesPlayer>();
                return;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--middleware-regression") >= 0)
            {
                enabled = false;
                gameObject.AddComponent<MiddlewarePlayer>();
                return;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--leases-regression") >= 0)
            {
                enabled = false;
                gameObject.AddComponent<LeasePlayer>();
                return;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--lifecycle-regression") >= 0)
            {
                enabled = false;
                gameObject.AddComponent<LifecyclePlayer>();
                return;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--audio-regression") >= 0)
            {
                enabled = false;
                gameObject.AddComponent<AudioProbePlayer>();
                return;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--pursuit-regression") >= 0)
            {
                enabled = false;
                gameObject.AddComponent<PursuitPlayer>();
                return;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--motion-regression") >= 0)
            {
                enabled = false;
                gameObject.AddComponent<MotionPlayer>();
                return;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--settlement-regression") >= 0)
            {
                enabled = false;
                gameObject.AddComponent<SettlementPlayer>();
                return;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--performance-output") >= 0)
            {
                enabled = false;
                gameObject.AddComponent<PlayerPerformance>();
                return;
            }
#endif
            backdrops = new SkyportUI.Backdrops();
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
            flow = offlineFlow = CreateFlow(online: false);
        }

        private StartupFlow CreateFlow(bool online)
        {
            var stages = new List<StartupStage>
            {
                new StartupStage("Check local fixtures", CheckFixtures),
                new StartupStage("Check update and load data", context => PrepareAsync(current, context))
            };
            if (online) stages.Add(LoginStage(() => current));
            stages.Add(new StartupStage("Preload lobby resources", context => PreloadAsync(current, context)));
            stages.Add(new StartupStage("Initialize lobby data", InitializeLobby));
            return new StartupFlow(stages);
        }

        private static StartupStage LoginStage(Func<Request> request) =>
            GameServerStartup.CreateStage(_ =>
            {
                request().Authenticating = true;
                var ticket = FrameworkShowcase.ShowcaseGameServerTicket();
                if (request().Mode == Mode.RejectAuthentication) ticket.channelToken = "rejected-fixture-ticket";
                return Task.FromResult(ticket);
            }, context => CreateStartupSession(request(), context), session => request().AuthenticatedSession = session);

        internal static async Task VerifyProtectedLoginAsync(Uri endpoint, string root,
            GGFramework.GGHotUpdate.ReleaseProtection policy, CancellationToken token, List<string> passed)
        {
            int round = 0;
            foreach (var mode in new[] { Mode.Online, Mode.RejectAuthentication, Mode.RejectAuthentication,
                Mode.OnlineHeld, Mode.OnlineHeld, Mode.Online })
            {
                token.ThrowIfCancellationRequested();
                var attempt = new Request(mode) { ProtectedRound = ++round };
                using var check = new StartupFlow(new[]
                {
                    new StartupStage("Protected content", async context =>
                    {
                        await ReleaseExercise.LoadProtectedAsync(endpoint, root, policy, false, 0,
                            context.CancellationToken, (confirm, owner) =>
                            {
                                if (!context.TryOwn(owner, transferOnSuccess: true)) throw new OperationCanceledException();
                                attempt.ConfirmHealthy = confirm;
                            }, () => attempt.Authenticating && attempt.AuthenticatedSession == null);
                    }),
                    LoginStage(() => attempt)
                });
                var task = check.RunAsync();
                if (mode == Mode.OnlineHeld)
                {
                    try { await WaitForLoginReplyAsync(attempt, task, token); }
                    finally
                    {
                        try { check.Cancel(); }
                        finally { attempt.Gate.TrySetResult(true); }
                    }
                }
                var result = await task;
                if (result.State == StartupState.Succeeded)
                {
                    if (!check.TryTakeHandoff(result, out var lease)) throw new InvalidOperationException("Missing protected handoff");
                    using (lease) attempt.ConfirmHealthy();
                }
                var expected = mode == Mode.OnlineHeld ? StartupState.Cancelled :
                    mode == Mode.RejectAuthentication ? StartupState.Failed : StartupState.Succeeded;
                if (result.State != expected || !attempt.Authenticating ||
                    mode == Mode.RejectAuthentication && (result.Stage != "Authenticate game server" ||
                        attempt.LoginStatus != 401))
                    throw new InvalidOperationException("Unexpected protected login result: " + mode, result.Error);
                // Each attempt completes a distinct health check. Do not let six
                // successful content loads look like one stalled download.
                ShowcaseSmoke.Check(attempt.AuthServer?.Auth.LoginRequests == 1 &&
                    (mode != Mode.OnlineHeld || attempt.AuthenticatedSession == null &&
                     attempt.CreatedSession.State == GameServerSessionState.SignedOut),
                    $"Release protected login {round} {mode} reached the server exactly once", passed);
            }
        }

        private static GameServerSession CreateStartupSession(Request request, StartupContext context)
        {
            var server = new ShowcaseServer(BundleDirectory);
            context.TryOwn(server, transferOnSuccess: true);
            var transport = new GGNetworkGameServerTransport();
            context.TryOwn(transport, transferOnSuccess: true);
            request.AuthServer = server;
            server.TraceRecovery = request.TraceStartup;
            IGameServerTransport requests = request.Mode == Mode.OnlineHeld || request.ProtectedRound != 0 || request.TraceStartup
                ? new ObservedLoginTransport(transport, request, context) : transport;
            return request.CreatedSession = new GameServerSession(new Uri(server.Address), requests);
        }

        private sealed class ObservedLoginTransport : IGameServerTransport
        {
            private readonly IGameServerTransport inner;
            private readonly Request request;
            private readonly StartupContext context;

            public ObservedLoginTransport(IGameServerTransport inner, Request request, StartupContext context)
            {
                this.inner = inner;
                this.request = request;
                this.context = context;
            }

            public async Task<GameServerHttpResponse> PostAsync(Uri uri, string json, string bearerToken, CancellationToken token)
            {
                bool login = uri.AbsolutePath == ShowcaseAuthFixture.Login;
                bool profile = uri.AbsolutePath == ShowcaseAuthFixture.Profile;
                bool refresh = uri.AbsolutePath == ShowcaseAuthFixture.Refresh;
                if (!login && (!request.TraceStartup || !(profile || refresh)))
                    return await inner.PostAsync(uri, json, bearerToken, token);
                var server = request.AuthServer;
                long start = server.HttpTime;
                request.LoginStarted?.TrySetResult(true);
                // Never replay a POST. Correlate transport dispatch, loopback reads and the
                // Unity continuation by port and the fixture's monotonic clock.
                long dispatched = -1;
                string label = request.TraceStartup
                    ? (login ? "startup-login" : profile ? "startup-profile" : "startup-refresh")
                    : request.ProtectedRound == 0 ? "held-login" : $"protected-login round={request.ProtectedRound}";
                GameServerHttpResponse response;
                try
                {
                    var pending = inner.PostAsync(uri, json, bearerToken, token);
                    dispatched = server.HttpTime;
                    response = await pending;
                    if (login) request.LoginStatus = response.StatusCode;
                }
                catch (Exception error)
                {
                    server.TraceHttp($"{label} start={start} dispatch={dispatched} end={server.HttpTime} error={error.GetType().Name}");
                    throw;
                }
                server.TraceHttp($"{label} start={start} dispatch={dispatched} end={server.HttpTime} status={response.StatusCode}");
                if (request.Mode != Mode.OnlineHeld) return response;
                if (!request.ReplyHeld.Task.IsCompleted)
                {
                    request.ReplyHeld.SetResult(response.IsSuccess);
                    await request.Gate.Task;
                    request.Discarded = !context.IsCurrent;
                }
                return response;
            }
        }

        private static string BundleDirectory => Path.Combine(ShowcaseFiles.Root, "ShowcaseBundles");

        private Task CheckFixtures(StartupContext _)
        {
            string fixtures = Path.Combine(BundleDirectory, "Releases/release-sets/v1.json");
            if (settings.UpdateEndpoint == null && !File.Exists(fixtures))
                throw new FileNotFoundException("Build Sample Bundles before starting.");
            return Task.CompletedTask;
        }

        private async Task InitializeLobby(StartupContext context)
        {
            if (current.Published == null || current.Published.IsDisposed)
                throw new InvalidOperationException("Startup has no verified data version.");
            if (current.Mode == Mode.FailInitialization || current.Mode == Mode.OnlineFailInitialization)
                throw new InvalidOperationException("Simulated lobby initialization failure.");

            var request = current;
            if (request.Mode != Mode.Orchestrated) return;
            string summary = await AsyncDemo.Provider.PrepareAsync(this, request.Batch.Borrow(LobbyPreload.Config), context.CancellationToken);
            if (!context.IsCurrent || current != request) throw new OperationCanceledException();
            request.Published.AsyncSummary = summary;
        }

        private async Task PrepareAsync(Request request, StartupContext context)
        {
            var (version, text, coins, reward) = await LoadDataAsync(request, context);
            context.CancellationToken.ThrowIfCancellationRequested();
            var data = new LobbyData(version, text, coins, reward) { UpdateSummary = request.Update?.Summary, UpdateRetries = request.Update?.Retries ?? -1 };
            if (!context.TryOwn(data, transferOnSuccess: true)) return;
            request.Prepared = data;
            if (request.ExtraResource != null && !context.TryOwn(request.ExtraResource, transferOnSuccess: true)) return;
            if (request.Mode == Mode.Held)
            {
                // Simulate a provider that completes even after its caller cancelled.
                await request.Gate.Task;
                if (!context.IsCurrent)
                {
                    request.Discarded = !context.TryOwn(new LobbyData(version, text), transferOnSuccess: true);
                    return;
                }
            }
            request.Published = data;
        }

        private async Task<(string Version, string Text, int Coins, int Reward)> LoadDataAsync(Request request, StartupContext context)
        {
            Mode mode = request.Mode;
            using var server = settings.UpdateEndpoint == null ? new ShowcaseServer(BundleDirectory) : null;
            using var update = new ShowcaseHotUpdate(settings.UpdateEndpoint?.AbsoluteUri ?? server.Address,
                settings.MaxDownloadRetries);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(settings.UpdateTimeoutSeconds));
            var token = deadline.Token;
            try
            {
                if (settings.Environment == "protected")
                {
                    var policy = settings.Protection;
                    var root = ReleaseExercise.ProtectedRoot(Path.Combine(Application.persistentDataPath, "GGFrameworkProtected", policy.channel, policy.platform));
                    await updateGate.WaitAsync(context.CancellationToken);
                    try
                    {
                        return await ReleaseExercise.LoadProtectedAsync(settings.UpdateEndpoint, root, policy,
                            settings.AllowFallback, settings.MaxDownloadRetries, context.CancellationToken, (ready, owner) =>
                            {
                                if (!context.TryOwn(owner, transferOnSuccess: true)) throw new OperationCanceledException(token);
                                request.ConfirmHealthy = ready;
                            }, () => request.ExternalExit || request.Authenticating && request.AuthenticatedSession == null,
                            settings.UpdateTimeoutSeconds);
                    }
                    finally { updateGate.Release(); }
                }
                // Keep the existing external Bundle-only contract. The built-in server publishes complete release sets.
                if (server != null)
                {
                    bool resume = mode == Mode.Resume || mode == Mode.Interrupt;
                    string root = resume ? request.ProbeRoot ?? ResumeRoot : update.ReleaseRoot;
                    string probe = resume ? request.Probe ?? (mode == Mode.Interrupt ? "interrupt" : "paced") : null;
                    request.Update = new StartupUpdate();
                    await updateGate.WaitAsync(token);
                    try
                    {
                        return await ReleaseExercise.LoadStartupSetAsync(server.Address, root, mode == Mode.Fallback,
                            settings.AllowFallback, settings.MaxDownloadRetries, token, this, request.Update, probe);
                    }
                    finally { updateGate.Release(); }
                }
                await DriveAsync(update.InstallStartupVersion("v1", token), token);
                string version = mode == Mode.Fallback ? "v3" : "v2";
                try
                {
                    await DriveAsync(update.InstallStartupVersion(version, token), token);
                    if (mode == Mode.Fallback)
                        throw new InvalidOperationException("The corrupt fixture unexpectedly passed verification.");
                }
                catch (Exception error) when (settings.AllowFallback &&
                    (error is IOException || error is InvalidDataException))
                {
                    version = "v1";
                }
                string payload = null;
                await DriveAsync(update.ReadStartupVersion(version, text => payload = text), token);
                token.ThrowIfCancellationRequested();
                return (version, payload, 0, 0);
            }
            catch (OperationCanceledException) when (!context.CancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException($"Startup update exceeded {settings.UpdateTimeoutSeconds} seconds.");
            }
        }

        internal static async Task DriveAsync(IEnumerator routine, CancellationToken cancellation)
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
            flow = request.IsOnline ? (onlineFlow ??= CreateFlow(online: true)) : offlineFlow;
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
            var request = new Request(mode) { Limit = preloadLimit, Missing = missingNext, PauseAfter = pauseNext ? 2 : -1 };
            missingNext = null;
            pauseNext = false;
            try
            {
                status = "Starting " + mode;
                var result = await Begin(request);
                if (!this || current != request || result.State == StartupState.Cancelled) return;
                if (result.State != StartupState.Succeeded)
                {
                    status = result.Stage + ": " + result.Error.Message +
                        (request.Prepared?.IsDisposed == true ? " Prepared data released." : "");
                    return;
                }

                entering = true;
                status = "Entering lobby with " + request.Published.Version;
                await EnterLobbyAsync(request, result);
            }
            catch (Exception error)
            {
                if (this && current == request)
                {
                    entering = false;
                    status = error.Message;
                }
            }
        }

        private async Task<FrameworkShowcase> EnterLobbyAsync(Request request, StartupStatus result)
        {
            var startup = gameObject.scene;
            var (scene, lobby) = await LoadLobbyAsync(request, result);
            SceneManager.SetActiveScene(scene);
            await SceneManager.UnloadSceneAsync(startup);
            return lobby;
        }

#if UNITY_ANDROID && GGF_ANDROID_REGRESSION && !UNITY_EDITOR
        private bool preparing = true;
#endif

        private void OnGUI()
        {
#if UNITY_ANDROID && GGF_ANDROID_REGRESSION && !UNITY_EDITOR
            if (preparing)
            {
                GUI.Label(new Rect(10, 10, Screen.width - 20, 60), "Preparing Android fixtures...");
                return;
            }
#endif
            sky ??= new SkyportUI(backdrops);
#if !GG_DEMO_NO_DIAGNOSTICS
            diagnostics.HandleShortcut();
            sky.Begin(!diagnostics.Open);
#else
            sky.Begin(true);
#endif
            try
            {
#if !GG_DEMO_NO_DIAGNOSTICS
                if (diagnostics.Open)
                {
                    double now = Time.realtimeSinceStartupAsDouble;
                    if (diagnostics.Due(now)) diagnostics.Publish(CaptureDiagnostics(), now);
                    diagnostics.Draw(sky);
                    return;
                }
#endif
                DrawDeparture();
            }
            finally { sky.End(); }
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private void DrawStartupTools(Rect area)
        {
            GUILayout.BeginArea(area);
            scroll = GUILayout.BeginScrollView(scroll);
            GUILayout.Label("<size=24>Client startup</size>", new GUIStyle(GUI.skin.label) { richText = true });
            GUILayout.Label(status);
            if (flow == null)
            {
                GUILayout.EndScrollView();
                GUILayout.EndArea();
                return;
            }
            GUILayout.Label("Environment: " + settings.Environment);
            var step = flow.Current;
            GUILayout.Label($"{step.State}  ·  {step.CompletedStages}/{step.TotalStages}  {step.Stage}");
            if (stale?.Discarded == true) GUILayout.Label("Late result discarded.");
            if (current?.ReplyHeld?.Task.IsCompletedSuccessfully == true && !current.Gate.Task.IsCompleted)
                GUILayout.Label(current.CreatedSession.State == GameServerSessionState.SignedOut && step.State == StartupState.Cancelled
                    ? "Online session released." : "Online login response held.");
            if (current?.Prepared != null)
                GUILayout.Label(current.Prepared.IsDisposed ? "Prepared data released." : "Prepared data ready.");
            GUI.enabled = !entering;
            DrawUpdate();
            DrawPreload();
            if (GUILayout.Button("Start offline · activate v2")) Present(Mode.Normal);
            if (AsyncDemo.Provider != null && GUILayout.Button("Start offline + CsAsync · serial tasks")) Present(Mode.Orchestrated);
            if (GUILayout.Button("Start online · sign in")) Present(Mode.Online);
            string fallbackLabel = settings.AllowFallback ? "Reject corrupt update · use v1" : "Reject corrupt update · stop";
            if (GUILayout.Button(fallbackLabel)) Present(Mode.Fallback);
            if (GUILayout.Button("Fail lobby initialization")) Present(Mode.FailInitialization);
            if (GUILayout.Button("Hold a callback")) Present(Mode.Held);
            if (GUILayout.Button("Reject online authentication")) Present(Mode.RejectAuthentication);
            if (GUILayout.Button("Fail initialization after sign-in")) Present(Mode.OnlineFailInitialization);
            if (GUILayout.Button("Hold an online login response")) Present(Mode.OnlineHeld);
            if (GUILayout.Button("Cancel")) { CancelCurrent(); status = "Cancelled"; }
            if (GUILayout.Button("Retry from start"))
                Present(current?.Mode == Mode.Interrupt ? Mode.Resume : current?.Mode ?? Mode.Normal);
            if (GUILayout.Button("Deliver the old callback")) stale?.Gate?.TrySetResult(true);
            if (GUILayout.Button("Continue the current attempt")) current?.Gate?.TrySetResult(true);
            GUI.enabled = true;
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

#endif
        private void OnDestroy()
        {
#if !GG_DEMO_NO_DIAGNOSTICS
            diagnostics.Close();
#endif
            sky?.Dispose();
            onlineFlow?.Dispose();
            offlineFlow?.Dispose();
            current?.Gate?.TrySetResult(true);
            stale?.Gate?.TrySetResult(true);
        }

        public Task<string> VerifyAsync() => VerifyStagesAsync(null);

        public async Task<string> VerifyStagesAsync(Action<string, int> stage)
        {
            if (flow == null) throw new InvalidOperationException(status);
            var rows = new List<string>();
            Require(SceneUtility.GetScenePathByBuildIndex(0) == ScenePath &&
                SceneManager.GetActiveScene() == gameObject.scene && SceneManager.sceneCount == 1 &&
                FindFirstObjectByType<FrameworkShowcase>() == null && onlineFlow == null,
                "Default entry opens ClientStartup alone before choosing a mode", rows);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            var args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, "--showcase-star-phase") >= 0)
                return await RunStarPhaseAsync(args, rows);
#endif
#if UNITY_ANDROID && GGF_ANDROID_REGRESSION && DEVELOPMENT_BUILD && ENABLE_IL2CPP && !UNITY_EDITOR
            // Exercise the same Bundle, table and native Lua paths as the lobby before scene handoff.
            using (var server = new ShowcaseServer(BundleDirectory))
            using (var update = new ShowcaseHotUpdate(server.Address))
                await DriveAsync(update.Exercise(rows), CancellationToken.None);
#endif
            await VerifyUpdatesAsync(rows);
            var normal = new Request(Mode.Normal);
            int readyChecks = 0;
            normal.ConfirmHealthy = () =>
            {
                if (!SceneManager.GetSceneByPath(settings.LobbyScene).isLoaded || normal.Published.IsDisposed)
                    throw new InvalidOperationException("Health confirmed before scene handoff.");
                readyChecks++;
            };
            var normalResult = await Begin(normal);
            Require(readyChecks == 0 && normalResult.State == StartupState.Succeeded && normal.Published?.Version == "v2" &&
                (settings.UpdateEndpoint != null || (normal.Published.Coins == 20 && normal.Published.Reward == 14 &&
                    normal.Update.Shop.Matches(2) && ReferenceEquals(normal.Update.Shop.Table, normal.Batch.Products))),
                "Startup activates and reads v2", rows);
            var (scene, lobby) = await LoadLobbyAsync(normal, normalResult);
            Require(readyChecks == 1, "Normal startup enters the lobby", rows);
            Require(onlineFlow == null && normal.CreatedSession == null && lobby.StartupSession == null && lobby.AuthProfileReads == 0,
                "Offline startup skips game-server authentication", rows);
            VerifyPreloadHandoff(normal, lobby, rows);
            lobby.VerifyOfflineResume(message => rows.Add("PASS: " + message));
#if UNITY_EDITOR || DEVELOPMENT_BUILD
#if !GG_DEMO_NO_DIAGNOSTICS
            await lobby.VerifyLocalFaultsAsync(message => rows.Add("PASS: " + message));
#endif
            await lobby.VerifyStarFlightAsync(message => rows.Add("PASS: " + message));
#endif
            Require(ReferenceEquals(lobby.StartupData, normal.Published) && !lobby.StartupData.IsDisposed &&
                lobby.StartupData.Text == "GGFramework hot update payload v2",
                "Lobby receives live startup data exactly once", rows);
            await SceneManager.UnloadSceneAsync(scene);
            Require(normal.Published.IsDisposed, "Lobby unload releases handed-off data", rows);

            if (AsyncDemo.Provider != null)
            {
                var serial = new Request(Mode.Orchestrated);
                (scene, lobby) = await LoadLobbyAsync(serial, await Begin(serial));
                try { await lobby.VerifyAsyncPanel(message => rows.Add("PASS: " + message)); }
                finally { await SceneManager.UnloadSceneAsync(scene); }
            }

            stage?.Invoke("startup-fallback", rows.Count);
            var fallback = new Request(Mode.Fallback);
            var fallbackResult = await Begin(fallback);
            if (fallbackResult.State != StartupState.Succeeded)
                throw new InvalidOperationException(
                    $"Fallback startup ended in {fallbackResult.State} at {fallbackResult.Stage}", fallbackResult.Error);
            Require(fallbackResult.State == StartupState.Succeeded && fallback.Published?.Version == "v1" &&
                (settings.UpdateEndpoint != null || fallback.Update.RolledBack) &&
                (settings.UpdateEndpoint != null || (fallback.Published.Coins == 10 && fallback.Published.Reward == 7 &&
                    fallback.Update.Shop.Matches(1) && ReferenceEquals(fallback.Update.Shop.Table, fallback.Batch.Products) &&
                    fallback.Published.Text == "GGFramework hot update payload v1")),
                "Startup rejects corrupt v3 and reads retained v1", rows);
            (scene, lobby) = await LoadLobbyAsync(fallback, fallbackResult);
            bool retained = ReferenceEquals(lobby.StartupData, fallback.Published) &&
                !fallback.Published.IsDisposed && lobby.CurrentPage.Name == "Home" &&
                lobby.StartupData.Text == "GGFramework hot update payload v1";
            await SceneManager.UnloadSceneAsync(scene);
            Require(retained && fallback.Published.IsDisposed, "Journey Fallback v1 remains readable in the lobby and releases on exit", rows);
            Require(true, "Fallback startup enters the lobby", rows);

            var failed = new Request(Mode.FailInitialization);
            var failure = await Begin(failed);
            Require(failure.State == StartupState.Failed && failure.Stage == "Initialize lobby data" &&
                failed.Prepared?.IsDisposed == true && !flow.TryTakeHandoff(failure, out _) &&
                !SceneManager.GetSceneByPath(settings.LobbyScene).isLoaded,
                "Initialization failure releases prepared data and skips the lobby", rows);

            var old = new Request(Mode.Held);
            var pending = Begin(old);
            await WaitForPreparationAsync(old, pending);
            CancelCurrent();
            Require(flow.Current.State == StartupState.Cancelled, "Cancel immediately invalidates startup", rows);
            Require(old.Prepared.IsDisposed, "Cancel releases prepared data before the old callback arrives", rows);
            var replacement = new Request(Mode.Held);
            var retry = Begin(replacement);
            await WaitForPreparationAsync(replacement, retry);
            old.Gate.SetResult(true);
            var cancelled = await pending;
            Require(cancelled.State == StartupState.Cancelled && old.Discarded && old.Published == null &&
                replacement.Published == null && !replacement.Prepared.IsDisposed &&
                flow.Current.State == StartupState.Running && !flow.TryTakeHandoff(cancelled, out _),
                "Late result cannot publish or advance the retry", rows);
            replacement.Gate.SetResult(true);
            var retried = await retry;
            Require(retried.State == StartupState.Succeeded && replacement.Published?.Version == "v2",
                "Retry completes with its own data", rows);
            (scene, lobby) = await LoadLobbyAsync(replacement, retried);
            Require(ReferenceEquals(lobby.StartupData, replacement.Prepared) &&
                !ReferenceEquals(lobby.StartupData, old.Prepared) && !flow.TryTakeHandoff(retried, out _),
                "Only the successful retry hands its data to the lobby", rows);
            await SceneManager.UnloadSceneAsync(scene);
            stage?.Invoke("startup-preload", rows.Count);
            await VerifyPreloadsAsync(rows);
            stage?.Invoke("startup-cleanup", rows.Count);
            await VerifyCleanupAsync(rows);
            stage?.Invoke("startup-online", rows.Count);
            await VerifyOnlineAsync(rows);
            stage?.Invoke("startup-runtime", rows.Count);
            var runtimeRequest = new Request(Mode.Online);
            (scene, lobby) = await LoadLobbyAsync(runtimeRequest, await Begin(runtimeRequest));
            try { await lobby.VerifyRuntimeAsync(message => rows.Add("PASS: " + message)); }
            finally { await SceneManager.UnloadSceneAsync(scene); }
            stage?.Invoke("startup-handoff", rows.Count);
            var final = new Request(Mode.Online);
            var startup = gameObject.scene;
            var entered = await EnterLobbyAsync(final, await Begin(final));
            Require(!startup.isLoaded && SceneManager.GetActiveScene() == entered.gameObject.scene &&
                ReferenceEquals(entered.StartupSession, final.CreatedSession) && entered.AuthProfileReads == 1 &&
                entered.StartupData != null && !entered.StartupData.IsDisposed,
                "Main entry activates the lobby and unloads startup after handoff", rows);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            stage?.Invoke("startup-continuity", rows.Count);
            await entered.VerifyStarContinuityAsync(label => rows.Add("PASS: " + label));
#endif
            return "SUCCESS\n" + string.Join("\n", rows) + "\n";
        }

        private sealed class FailingLease : IDisposable
        {
            public readonly Exception Failure = new InvalidOperationException("Injected startup release failure");
            public int Releases;
            public void Dispose()
            {
                Releases++;
                throw Failure;
            }
        }

        private async Task VerifyCleanupAsync(List<string> rows)
        {
            var broken = new FailingLease();
            var request = new Request(Mode.Online) { ExtraResource = broken };
            var (scene, lobby) = await LoadLobbyAsync(request, await Begin(request));
            try
            {
                lobby.PublishCoin();
                var coins = lobby.Coins;
                var badge = lobby.SharedBadge;
                var pageCard = lobby.VisiblePageCard;
                var token = lobby.SpawnToken();
                lobby.LoadBudgetAsset("A");
                var texture = lobby.BudgetTexture("A");
                var effects = lobby.OpenHitScene();
                var playback = await effects.PlayAsync(30);
                Require(coins > 0 && token && texture && playback.IsPlaying && effects.Leases == 1 &&
                    lobby.AuthSignedIn, "Lobby owns live resources before a simulated release failure", rows);

#if !GG_DEMO_NO_DIAGNOSTICS
                var diagnostic = lobby.Diagnostics;
                diagnostic.Show();
                diagnostic.Publish(lobby.CaptureDiagnostics(), 1);
                diagnostic.ToggleFreeze();
                var sample = diagnostic.Sample;
#endif
                AggregateException failure = null;
                try { lobby.Shutdown(); }
                catch (AggregateException error) { failure = error; }
                lobby.Shutdown();
#if !GG_DEMO_NO_DIAGNOSTICS
                Require(sample.Effects == 1 && sample.Preloaded == 5 && !diagnostic.Open && !diagnostic.Frozen &&
                    diagnostic.Sample.Effects == 0 && lobby.CaptureDiagnostics().Badge == 0,
                    "Diagnostics shutdown clears frozen effect and preload data despite cleanup errors", rows);
#endif
                lobby.PublishCoin();
                Require(failure?.InnerExceptions.Count == 1 && failure.InnerException.InnerException is AggregateException handoff &&
                    handoff.InnerException == broken.Failure && broken.Releases == 1 &&
                    request.Published.IsDisposed && request.CreatedSession.State == GameServerSessionState.SignedOut,
                    "A failed handoff release is reported once and other startup resources are released", rows);

                // The registries must be empty immediately. Scene unload and
                // Unity's deferred Destroy calls can complete in different frames.
                bool Detached() => lobby.Events.SubscriberCount<FrameworkShowcase.CoinEvent>() == 0 &&
                    lobby.BudgetCache.Count == 0 && lobby.Coins == coins &&
                    lobby.ActiveCount == 0 && lobby.InactiveCount == 0 &&
                    badge.HoldCount == 0 && pageCard.HoldCount == 0;
                Require(Detached(), "Lobby detaches subscriptions and resource ownership during shutdown", rows);
                double started = Time.realtimeSinceStartupAsDouble;
                while (effects.Scene.isLoaded || playback.IsPlaying || effects.Leases != 0 ||
                    texture || token || badge.Asset || pageCard.Asset)
                {
                    if (Time.realtimeSinceStartupAsDouble - started >= 5)
                        throw new TimeoutException($"Lobby cleanup incomplete: scene={effects.Scene.isLoaded} " +
                            $"playing={playback.IsPlaying} leases={effects.Leases} texture={(bool)texture} " +
                            $"token={(bool)token} badge={(bool)badge.Asset} card={(bool)pageCard.Asset}");
                    await Awaitable.NextFrameAsync();
                }
                Debug.Log($"[Lobby cleanup] released in {(Time.realtimeSinceStartupAsDouble - started) * 1000:F0}ms");
                Require(Detached() && !effects.Scene.isLoaded && !playback.IsPlaying && effects.Leases == 0 &&
                    !texture && !token, "Lobby still clears effects, cache, event listeners and pooled objects after a release failure", rows);
                Require(!badge.Asset && badge.HoldCount == 0 && !pageCard.Asset && pageCard.HoldCount == 0,
                    "Scope cleanup survives a throwing handoff and repeated shutdown", rows);
            }
            finally { await SceneManager.UnloadSceneAsync(scene); }
        }

        private async Task VerifyOnlineAsync(List<string> rows)
        {
            var online = new Request(Mode.Online) { TraceStartup = true };
            var onlineResult = await Begin(online);
            var (scene, lobby) = await LoadLobbyAsync(online, onlineResult);
            Require(ReferenceEquals(lobby.StartupSession, online.CreatedSession) && lobby.AuthSignedIn &&
                lobby.AuthProfileReads == 1 && lobby.StartupSession.UserId == ShowcaseAuthFixture.ChannelUid,
                "Online lobby reads a protected profile with the handed-off session", rows);
            void Passed(string message) => rows.Add("PASS: " + message);
            Require(ReferenceEquals(lobby.StartupData, online.Published) && !online.Published.IsDisposed &&
                online.Published.Version == "v2" && lobby.CurrentPage.Name == "Home" &&
                lobby.SharedBadge.HoldCount == 3 && lobby.VisiblePageCard.HoldCount == 1,
                "Journey Online handoff owns v2 data account and home", rows);
            Require(online.Batch.Holds == 5 && ReferenceEquals(lobby.StartupData.Preload, online.Batch) &&
                lobby.AuthProfileReads == 1, "Preload Online handoff keeps resources and authenticated session", rows);
            await lobby.VerifyOnlineRecoveryAsync(Passed);
#if (UNITY_EDITOR || DEVELOPMENT_BUILD) && !GG_DEMO_NO_DIAGNOSTICS
            await lobby.VerifyOnlineFaultsAsync(Passed);
#endif
            await lobby.VerifyRetryLogoutAsync(Passed);
            await lobby.VerifyRecoveryLogoutAsync(Passed);
            var verifyExit = await lobby.PrepareRetryExitAsync(Passed);
            await SceneManager.UnloadSceneAsync(scene);
            await verifyExit();
            Require(online.CreatedSession.State == GameServerSessionState.SignedOut && online.CreatedSession.UserId == null,
                "Leaving the online lobby releases the handed-off session", rows);

            await VerifyOnlineFailureAsync(Mode.RejectAuthentication, "Authenticate game server",
                "Rejected authentication releases the attempt session", rows);
            await VerifyOnlineFailureAsync(Mode.OnlineFailInitialization, "Initialize lobby data",
                "Initialization failure after login releases the attempt session", rows);

            var old = new Request(Mode.OnlineHeld);
            var pending = Begin(old);
            await WaitForLoginReplyAsync(old, pending);
            CancelCurrent();
            Require(old.CreatedSession.State == GameServerSessionState.SignedOut && old.CreatedSession.UserId == null &&
                !pending.IsCompleted, "Cancel releases the online session before the login response arrives", rows);

            var replacement = new Request(Mode.OnlineHeld);
            var retry = Begin(replacement);
            await WaitForLoginReplyAsync(replacement, retry);
            old.Gate.SetResult(true);
            var cancelled = await pending;
            Require(cancelled.State == StartupState.Cancelled && old.Discarded && old.AuthenticatedSession == null &&
                old.CreatedSession.State == GameServerSessionState.SignedOut && old.CreatedSession.UserId == null &&
                replacement.AuthenticatedSession == null && flow.Current.State == StartupState.Running &&
                !flow.TryTakeHandoff(cancelled, out _), "Late online login cannot restore the old session or alter the retry", rows);

            replacement.Gate.SetResult(true);
            (scene, lobby) = await LoadLobbyAsync(replacement, await retry);
            Require(ReferenceEquals(lobby.StartupSession, replacement.CreatedSession) &&
                !ReferenceEquals(lobby.StartupSession, old.CreatedSession) && lobby.AuthProfileReads == 1,
                "Retry hands off only the new online session", rows);
            await lobby.VerifyRetrySwitchAsync(Passed);
            await SceneManager.UnloadSceneAsync(scene);

            // Switching accounts retires startup data. Exercise shutdown with a fresh live handoff.
            var closing = new Request(Mode.Online);
            (scene, lobby) = await LoadLobbyAsync(closing, await Begin(closing));
            try { await lobby.VerifyRecoveryShutdownAsync(Passed); }
            finally { await SceneManager.UnloadSceneAsync(scene); }
        }

        private async Task VerifyOnlineFailureAsync(Mode mode, string stage, string message, List<string> rows)
        {
            var request = new Request(mode) { TraceStartup = true };
            var result = await Begin(request);
            Require(result.State == StartupState.Failed && result.Stage == stage &&
                (mode != Mode.RejectAuthentication || request.LoginStatus == 401) &&
                request.CreatedSession?.State == GameServerSessionState.SignedOut && request.CreatedSession.UserId == null &&
                request.Prepared?.IsDisposed == true && !flow.TryTakeHandoff(result, out _) &&
                !SceneManager.GetSceneByPath(settings.LobbyScene).isLoaded, message, rows);
        }

        private static async Task WaitForLoginReplyAsync(Request request, Task<StartupStatus> running,
            CancellationToken token = default)
        {
            // Content loading has its own deadline. Only a dispatched login uses
            // the reply budget. Never replay a login if its response is lost.
            using var timer = CancellationTokenSource.CreateLinkedTokenSource(token);
            var expired = Task.Delay(Timeout.Infinite, timer.Token);
            try
            {
                await Task.WhenAny(request.LoginStarted.Task, running, expired);
                token.ThrowIfCancellationRequested();
                if (!running.IsCompleted)
                {
                    timer.CancelAfter(15000);
                    await Task.WhenAny(request.ReplyHeld.Task, running, expired);
                }
                token.ThrowIfCancellationRequested();
                int count = request.AuthServer?.Auth.LoginRequests ?? 0;
                if (running.IsCompleted)
                {
                    var result = await running;
                    throw new InvalidOperationException(
                        $"Startup ended before held login: {result.State} stage={result.Stage} requests={count}", result.Error);
                }
                if (!request.ReplyHeld.Task.IsCompleted)
                    throw new TimeoutException($"Held login response exceeded 15s after dispatch; requests={count}");
                if (!await request.ReplyHeld.Task || count != 1)
                    throw new InvalidOperationException($"Expected one successful held login; requests={count}");
            }
            finally { timer.Cancel(); }
        }

        private static async Task WaitForPreparationAsync(Request request, Task<StartupStatus> attempt)
        {
            while (request.Prepared == null && !attempt.IsCompleted) await Awaitable.NextFrameAsync();
            if (request.Prepared == null) throw new InvalidOperationException("Startup failed to prepare data.", (await attempt).Error);
        }

        private async Task<(Scene Scene, FrameworkShowcase Lobby)> LoadLobbyAsync(Request request, StartupStatus result)
        {
            if (current != request || !flow.TryTakeHandoff(result, out var handoff))
                throw new InvalidOperationException("Startup handoff is unavailable.");
            Scene scene = default;
            bool committed = false;
            try
            {
                await SceneManager.LoadSceneAsync(settings.LobbyScene, LoadSceneMode.Additive);
                scene = SceneManager.GetSceneByPath(settings.LobbyScene);
                var root = Array.Find(scene.GetRootGameObjects(), item => item.GetComponent<FrameworkShowcase>());
                if (!this || current != request || !root)
                    throw new InvalidOperationException("Cannot find the real showcase lobby.");
                var lobby = root.GetComponent<FrameworkShowcase>();
                lobby.AcceptStartupHandoff(handoff, request.Published, request.AuthenticatedSession, request.AuthServer);
                handoff = null;
                try { await lobby.ReadStartupProfileAsync(); }
                catch (Exception e) when (e is IOException || e is TimeoutException ||
                    e is OperationCanceledException || e is System.Net.Http.HttpRequestException)
                {
                    request.ExternalExit = true;
                    throw;
                }
                if (!this || current != request || !lobby)
                {
                    request.ExternalExit = true;
                    throw new OperationCanceledException();
                }
                if (request.ConfirmHealthy != null && request.IsOnline && (!lobby.AuthSignedIn || lobby.AuthProfileReads == 0))
                {
                    request.ExternalExit = true;
                    throw new InvalidOperationException("Startup profile unavailable.");
                }
                if (lobby.StartupData != request.Published || request.Published.IsDisposed || lobby.CurrentPage == null)
                    throw new InvalidDataException("Lobby content is not ready.");
                request.ConfirmHealthy?.Invoke();
                committed = true;
                return (scene, lobby);
            }
            finally
            {
                if (!committed)
                {
                    try { handoff?.Dispose(); }
                    finally { if (scene.isLoaded) await SceneManager.UnloadSceneAsync(scene); }
                }
            }
        }

        private static void Require(bool condition, string message, List<string> rows)
        {
            if (!condition) throw new InvalidOperationException(message);
            rows.Add("PASS: " + message);
        }

#if !UNITY_EDITOR
        private async void Start()
        {
#if UNITY_ANDROID && GGF_ANDROID_REGRESSION && !UNITY_EDITOR
            try
            {
                await ShowcaseFiles.PrepareAsync();
#if DEVELOPMENT_BUILD && ENABLE_IL2CPP
                if (await ShowcaseFiles.TryVerifyAsync(this)) return;
#endif
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                status = "Android startup: " + error.Message;
                flow = null;
                return;
            }
            finally { preparing = false; }
#endif
            var args = Environment.GetCommandLineArgs();
#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD
            if (Array.IndexOf(args, "--showcase-skyport") >= 0)
            {
                await VerifySkyportAsync(args);
                return;
            }
            if (await RunRestartProbeAsync(args)) return;
#endif
            if (Array.IndexOf(args, "--showcase-ugui") < 0 && Array.IndexOf(args, "--ugui") >= 0)
            {
                ShowcaseUguiNavigation.Open();
                return;
            }

#if DEVELOPMENT_BUILD
            bool lifecycle = Array.IndexOf(args, "--showcase-lifecycle") >= 0;
            bool smoke = Array.IndexOf(args, "--showcase-smoke") >= 0;
            if (lifecycle || smoke || Array.IndexOf(args, "--showcase-lobby") >= 0)
            {
                await SceneManager.LoadSceneAsync(LobbyPath);
                if (lifecycle && !smoke)
                    ShowcaseLifecycleChecks.RunFromPlayerArgs(FindFirstObjectByType<FrameworkShowcase>(), args);
                return;
            }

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
#else
            if (Array.IndexOf(args, "--showcase-lobby") >= 0)
                await SceneManager.LoadSceneAsync(LobbyPath);
#endif
        }
#endif
    }
}
