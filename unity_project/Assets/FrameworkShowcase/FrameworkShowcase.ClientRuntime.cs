using System;
using System.Threading.Tasks;
using GGFramework.GGClient.Flow;
using GGFramework.GGClient.Recovery;
using GGFramework.GGClient.Runtime;
using GGFramework.GGResource.Groups;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        private ClientFlow<Scene> rooms;
        private ClientRecovery recovery;
        private RetryPolicy retryPolicy;
        private bool pauseOnBackground;
        private bool suspendedBySystem;
        private bool changingAccount;
        private int roomNumber;

        private void BindSession()
        {
            StartupShowcaseSettings settings;
            try { settings = StartupShowcaseSettings.Load(); }
            catch (Exception error)
            {
                // A bad startup endpoint must not disable independent module entry.
                Log("启动配置不可用，采用运行期默认值：" + error.Message);
                settings = new StartupShowcaseSettings();
            }
            pauseOnBackground = settings.PauseOnBackground;
            retryPolicy = new RetryPolicy(settings.MaxRecoveryRetries, settings.RecoveryDelayMs);
            ResetJourney();
            accountCard = OwnCard(runtime.SessionContext, "account", $"会话 {++sessionNumber}");
            BindVisiblePage();
            rooms = new ClientFlow<Scene>(runtime.SessionContext);
            recovery = new ClientRecovery(runtime.SessionContext, retryPolicy);
        }

        private void OnApplicationPause(bool paused)
        {
            if (!ready || !pauseOnBackground) return;
            if (paused && runtime.State == ClientState.Running)
            {
                suspendedBySystem = true;
                runtime.Suspend();
            }
            else if (!paused && suspendedBySystem)
            {
                ResumeLobby();
            }
        }

        private void ResumeLobby()
        {
            suspendedBySystem = false;
            runtime.Resume();
            if (online == null) return;
            // Consume a queued disconnect before deciding whether the old socket is reusable.
            UpdateShowcaseSocket();
            _ = RecoverOnlineAsync("回到前台");
        }

        private async void ChangeRoom(string name, bool fail = false)
        {
            var session = runtime.SessionContext.Token;
            try
            {
                var pending = SwitchRoomAsync(name, fail, roomLimit, skipNextStar, pauseNextRoom);
                skipNextStar = pauseNextRoom = false;
                await pending;
                if (!session.IsCurrent) return;
                if (!disposed && rooms.LastExitError != null) Log(rooms.LastExitError.Message);
                if (!disposed) Log("流程已切换到 " + rooms.CurrentName);
            }
            catch (OperationCanceledException) { if (session.IsCurrent) Log("已取消切换"); }
            catch (Exception error) { if (session.IsCurrent) Log(error.Message); }
        }

        private async Task EndAccountAsync()
        {
            if (AuthBusy || changingAccount) throw new InvalidOperationException("请等待当前账号操作结束");
            changingAccount = true;
            try
            {
                LeaveFlight();
                rooms.Cancel();
                if (online != null) CloseShowcaseSocket();
                if (AuthSignedIn) await authSession.LogoutAsync();
                if (disposed) return;
                // Keep client services while retiring the user, their flow and all account-owned handles.
                var cleanup = new ShowcaseCleanup();
                pageGeneration.Advance();
                PageLoadedContent = "当前页尚未加载资料";
                Ui.HideAllWindows();
                if (CurrentPage?.Name == "Inventory") Ui.DismissPage();
                cleanup.Run("Session", () => runtime.ReplaceSession());
                DisposeAuthExperience(cleanup);
                CloseSocket(cleanup);
#if !GG_DEMO_NO_DIAGNOSTICS
                Diagnostics.Close();
#endif
                StartupData = null;
                AuthGeneration = AuthProfileReads = 0;
                AuthStatus = "已退出当前会话";
                BindSession();
                cleanup.ThrowIfFailed();
            }
            finally { changingAccount = false; }
        }

        private async void SwitchAccount(bool returnToStartup)
        {
            try
            {
                await EndAccountAsync();
                if (disposed) return;
                if (returnToStartup) ShowcaseUguiNavigation.ReturnToStartup();
                else Log($"旧会话已清理，进入本地会话 {sessionNumber}，共享徽标仍有 {SharedBadge.HoldCount} 份持有。");
            }
            catch (Exception error) { if (!disposed) Log("切换账号失败：" + error.Message); }
        }

        private void DrawClientRuntime()
        {
            Heading("GGClient · 客户端生命周期", "挂起后暂停大厅状态机和连接轮询。切换练习场景时先准备新场景，成功后卸载旧场景。");
            GUILayout.Label($"{runtime.State}  ·  模块 {runtime.StartedCount}/{runtime.ModuleCount}  ·  " +
                $"当前场景 {rooms.CurrentName ?? "未进入"}  ·  {rooms.Progress:P0}", textStyle);
            GUILayout.BeginHorizontal();
            Button("挂起", runtime.Suspend, runtime.State == ClientState.Running);
            Button("恢复", ResumeLobby, runtime.State == ClientState.Suspended);
            Button("切换账号并返回启动", () => SwitchAccount(true), !AuthBusy && !changingAccount);
            GUILayout.EndHorizontal();
            DrawResourceScopes();
            GUILayout.BeginHorizontal();
            Button("进入背包", OpenInventory, !PageLoadBusy && !changingAccount);
            Button("返回主页", Back, !PageLoadBusy && !changingAccount);
            Button("退出账号并留在大厅", () => SwitchAccount(false), !AuthBusy && !changingAccount);
            GUILayout.EndHorizontal();
            bool available = !rooms.IsSwitching && runtime.State == ClientState.Running && !changingAccount;
            DrawRoomLoad(available);
            GUILayout.Space(10);
            GUILayout.Label($"资料恢复尝试 {recovery.Attempts} 次  ·  最大重试 {retryPolicy.MaxRetries} 次  ·  间隔 {retryPolicy.DelayMilliseconds} ms", textStyle);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Button("让下一次资料请求返回 503 并恢复", () =>
            {
                AuthServer.Auth.FailNextProfile();
                ReadShowcaseGameProfile();
            }, AuthSignedIn && !AuthBusy && !changingAccount);
            Button("演练初始化失败、退出重开与旧回调隔离", () => ExerciseRuntime(Log));
#endif
            DrawGameServerAuth();
        }

        // A separate client allows injecting failures without destroying the user's live lobby.
        internal static void ExerciseRuntime(Action<string> passed)
        {
            int attempts = 0, leases = 0;
            using var probe = new GameClient().Use("fixture", scope =>
            {
                leases++;
                scope.Defer("lease", () => leases--);
                if (++attempts == 1) throw new FormatException("Injected initialization failure");
                return Task.CompletedTask;
            });
            try { probe.StartAsync().GetAwaiter().GetResult(); }
            catch (FormatException) { }
            if (probe.State != ClientState.Failed || leases != 0) throw new Exception("Rollback failed");
            passed("Runtime initialization failure rolls back the partial module");
            probe.StartAsync().GetAwaiter().GetResult();
            var old = probe.SessionContext.Token;
            int published = 0;
            Action late = () => { if (old.IsCurrent) published++; };
            probe.RestartAsync().GetAwaiter().GetResult();
            late();
            if (published != 0 || leases != 1 || !probe.SessionContext.IsCurrent) throw new Exception("Restart isolation failed");
            passed("Runtime restart ignores the previous session callback");
            probe.Stop();
            probe.Stop();
            if (leases != 0 || probe.State != ClientState.Stopped) throw new Exception("Stop failed");
            passed("Repeated runtime shutdown releases each lease once");
        }

        private sealed class ReleaseProbe : ScriptableObject
        {
            public Action Destroyed;
            private void OnDestroy() => Destroyed?.Invoke();
        }

        private async Task VerifyRetiredAssetAsync(Action<string> passed)
        {
            const string group = "retirement-test", key = "icon";
            const ResourceTag tag = ResourceTag.Other;
            using var groups = new ResourceGroups((_, _, _, done) => done(null));
            using var flow = new ClientFlow<string>(runtime.SessionContext);
            int destroyed = 0;
            var probe = ScriptableObject.CreateInstance<ReleaseProbe>();
            probe.Destroyed = () => destroyed++;
            var row = groups.RegisterAsset(group, tag, "test", key, probe);
            using var first = groups.AcquireAsset(group, tag, key, _ => { });
            await flow.SwitchAsync("old", stage =>
            {
                stage.Context.Own(groups.AcquireAsset(group, tag, key, _ => { }));
                return Task.FromResult("old");
            });
            first.Dispose();
            first.Dispose();
            var next = new TextAsset("next");
            groups.RegisterAsset(group, tag, "test", key, next);
            await Awaitable.NextFrameAsync();
            bool retained = row.HoldCount == 1 && probe && destroyed == 0;
            await flow.SwitchAsync("new", _ => Task.FromResult("new"));
            await Awaitable.NextFrameAsync();
            bool retired = destroyed == 1 && !probe && row.HoldCount == 0 &&
                groups.FindAsset(group, tag, key) == next;
            flow.Dispose();
            groups.Clear(group);
            groups.Clear(group);
            await Awaitable.NextFrameAsync();
            if (!retained || !retired || destroyed != 1 || next)
                throw new Exception("Unexpected retirement of a scene-owned asset");
            passed("Scope scene commit destroys a replaced asset exactly once after the last hold");
        }

        internal async Task VerifyRuntimeAsync(Action<string> passed)
        {
            await VerifyTaskBudgetAsync(passed);
            ExerciseRuntime(passed);
            await VerifyRetiredAssetAsync(passed);
            if (runtime.State != ClientState.Running || runtime.StartedCount != 3) throw new Exception("Missing modules");
            runtime.Suspend();
            if (runtime.State != ClientState.Suspended) throw new Exception("Suspend failed");
#if !GG_DEMO_NO_DIAGNOSTICS
            var paused = CaptureDiagnostics();
            Verify(paused.State == "Suspended" && paused.Started == 3 && paused.Preloaded == 5 &&
                paused.Account == 1 && paused.Page == 1 && paused.Badge == 3 && SharedBadge.HoldCount == 3,
                "Diagnostics show suspended state and handed off resources without changing owners");
#endif
            runtime.Resume();
            if (runtime.State != ClientState.Running) throw new Exception("Resume failed");
            passed("Runtime modules suspend and resume in the live lobby");

            void Verify(bool condition, string name)
            {
                if (!condition) throw new InvalidOperationException(name);
                passed(name);
            }

            var badge = SharedBadge;
            var account = accountCard;
            Verify(badge.HoldCount == 3 && badge.Asset && pageCard.HoldCount == 1 && account.HoldCount == 1,
                "Scope global account and page hold one shared badge each");
            var first = await SwitchRoomAsync("训练场", limit: 1);
            var training = ActiveLoad;
            var template = training.Template;
            var star = training.View.Star;
            var shield = training.View.Emblem;
            Verify(training.Started == 5 && training.Completed == 5 && training.Peak == 1 &&
                training.Holds == 5 && template.HoldCount == 1 && training.Progress == 1,
                training.Backend == "CsAsync" ? "Room CsAsync loads all five assets in serial mode" : "Room Coroutine loads all five assets in serial mode");
            Verify(training.View.gameObject.scene == first && training.View.gameObject.activeSelf &&
                training.View.Data.title == "训练场" && training.View.Cue && star && shield &&
                training.View.GetComponent<AudioSource>().clip == training.View.Cue,
                "Room Committed prefab uses the prepared config textures and sound");
            var original = ActiveRoomCard;
            var failure = SwitchRoomAsync("故障场景", true, limit: 1);
            var failed = PendingLoad;
            var rejected = CandidateCard;
            Verify(rejected != null && rejected.HoldCount == 1 && original.HoldCount == 1 &&
                !ReferenceEquals(rejected, original) && badge.HoldCount == 5,
                "Scope candidate and current scene coexist with separate cards");
            try { await failure; }
            catch (InvalidOperationException error) when (error.Message.Contains("缺少必要场景资源 Shop/Crystal")) { }
            await WaitForRoomExit(failed.Room);
            Verify(failure.IsFaulted && failed.Started == 3 && failed.Holds == 0 && failed.Queued == 2 &&
                ReferenceEquals(failed.Template, template) && failed.Template.HoldCount == 1,
                "Room Required miss stops queued reads and releases partial holds");
            Verify(ActiveLoad == training && training.View.Emblem == shield && shield &&
                training.Holds == 5 && template.Asset && roomLoads.Count == 1,
                "Room Rollback keeps the previous view and shared template");
            if (!first.isLoaded || rooms.Current != first) throw new Exception("Lost previous scene");
            passed("Failed scene preparation retains the live room");
            await Awaitable.NextFrameAsync();
            Verify(CandidateCard == null && rejected.HoldCount == 0 && !rejected.Asset &&
                ReferenceEquals(ActiveRoomCard, original) && original.HoldCount == 1 &&
                ((TextAsset)original.Asset).text == "训练场" && badge.HoldCount == 4,
                "Scope failed scene releases only the candidate and keeps the old card readable");

            var pending = SwitchRoomAsync("补给站", pause: true);
            var cancelled = CandidateCard;
            var stale = PendingLoad;
            await WaitForRoomPauseAsync(stale, pending);
            Verify(stale.Completed == 2 && stale.Holds == 2 && stale.Running == 2 && stale.Peak == 2 &&
                stale.Queued == 1 && Mathf.Approximately(rooms.Progress, .4f) && ActiveLoad == training,
                "Room Pause reports two delivered two running and one queued");
#if !GG_DEMO_NO_DIAGNOSTICS
            var dual = CaptureDiagnostics();
#endif
            stale.HoldLateForTest = true;
            rooms.Cancel();
            try { await pending; }
            catch (OperationCanceledException) { }
            await Awaitable.NextFrameAsync();
            Verify(pending.IsCanceled && !rooms.IsSwitching && !cancelled.Asset && cancelled.HoldCount == 0 &&
                first.isLoaded && ReferenceEquals(ActiveRoomCard, original) && original.Asset &&
                badge.HoldCount == 4 && roomCards.Count == 1,
                "Scope cancelled scene releases its card before same-name retry");

#if !GG_DEMO_NO_DIAGNOSTICS
            var afterCancel = CaptureDiagnostics();
            Verify(dual.Switching && dual.ActiveAssets == 5 && dual.PendingAssets == 2 && dual.Badge == 5 &&
                dual.Room == 1 && dual.Candidate == 1 && afterCancel.Room == 1 && afterCancel.Candidate == 0 &&
                afterCancel.ActiveAssets == 5 && afterCancel.PendingAssets == 0 && afterCancel.Badge == 4 && !cancelled.Asset,
                "Diagnostics keep active and pending room owners separate through cancellation");
#endif
            Verify(stale.Started == 4 && stale.Holds == 0 && stale.Completed == 2 &&
                PendingLoad == null && template.HoldCount == 1 && training.View.Star == star,
                "Room Cancel returns candidate holds without starting queued work");
            var retry = SwitchRoomAsync("补给站", limit: 4, skipStar: true, pause: true);
            var candidate = PendingLoad;
            await WaitForBoundaryAsync(() => retry.IsCompleted || candidate.Paused, "resume scene");
            candidate.Pause = false;
            var second = await retry;
            Verify(candidate == ActiveLoad && candidate.View.gameObject.scene == second &&
                candidate.View.Data.title == "补给站" && candidate.Completed == 5 && candidate.Deferred == 1 &&
                candidate.Peak == 4 && candidate.Holds == 4 && !candidate.View.Star && candidate.View.Cue,
                "Room Optional decoration loss commits four assets with limit four");
            await WaitForRoomExit(first);
            if (!second.isLoaded || rooms.Current != second) throw new Exception("Scene not switched");
            passed("Scene switch commits the new room and unloads the previous one");

            var nextCard = ActiveRoomCard;
            if (original.HoldCount != 0 || badge.HoldCount != 4)
                throw new Exception("Scene handles were not returned on commit");
            // Unload can mark a Scene unloaded before Unity processes Destroy at frame end.
            await Awaitable.NextFrameAsync();
            Verify(original.HoldCount == 0 && !original.Asset && nextCard.HoldCount == 1 &&
                ((TextAsset)nextCard.Asset).text == "补给站" && roomCards.Count == 1 &&
                ReferenceEquals(badge, SharedBadge) && badge.HoldCount == 4,
                "Scope successful retry replaces only the previous scene");

            Verify(!shield && !star && ReferenceEquals(candidate.Template, template) &&
                template.Asset && template.HoldCount == 1 && candidate.View.Emblem,
                "Room Commit reuses the shared template and destroys exclusive copies");
            stale.Pause = false;
            await WaitForBoundaryAsync(() => stale.Ignored == 2, "late scene callbacks");
            Verify(stale.Completed == 2 && stale.Started == 4 && stale.Holds == 0 &&
                ActiveLoad == candidate && candidate.Holds == 4 && !candidate.View.Star && roomLoads.Count == 1,
                "Room Late deliveries cannot change the same-name retry");

            AuthServer.Auth.FailNextProfile();
            await ReadStartupProfileAsync();
            if (AuthProfileReads != 2 || recovery.Attempts != 2) throw new Exception("Profile retry failed");
#if !GG_DEMO_NO_DIAGNOSTICS
            Verify(CaptureDiagnostics().ProfileRetries == 1 && AuthProfileReads == 2,
                "Diagnostics report exactly one profile retry after a transient 503");
#endif
            passed("ClientRecovery retries a transient 503 using the handed-off session");
            var old = runtime.SessionContext.Token;
            var root = runtime.RootContext.Token;
            var previous = StartupSession;
            OpenInventory();
            ShowDetails();
            var previousPage = pageCard;
            var previousPageToken = pageGeneration.Capture();
            var oldSocket = socketServer;
            var switching = SwitchRoomAsync("训练场", pause: true);
            var interrupted = PendingLoad;
            await WaitForRoomPauseAsync(interrupted, switching);
            interrupted.HoldLateForTest = true;
            var imported = template.Asset;
            var crystal = candidate.View.Emblem;
#if !GG_DEMO_NO_DIAGNOSTICS
            Diagnostics.Show();
            Diagnostics.Publish(CaptureDiagnostics(), Time.realtimeSinceStartupAsDouble);
            Diagnostics.ToggleFreeze();
            var frozen = Diagnostics.Sample;
#endif
            var release = await HoldRecoveryAsync(passed, "Account switch");
            await EndAccountAsync();
            if (account.HoldCount != 0 || previousPage.HoldCount != 0 || nextCard.HoldCount != 0)
                throw new Exception("Account handles survived session replacement");
            try { await switching; }
            catch (OperationCanceledException) { }
            await WaitForRoomExit(interrupted.Room);
            await WaitForRoomExit(second);
            await WaitForBoundaryAsync(() => oldSocket.ActiveSubscriptions == 0, "account switch");
            await Awaitable.NextFrameAsync();
            release();
            Verify(online == null && !socketWanted && !SocketConnected && AuthGeneration == 0 &&
                AuthProfileReads == 0 && StartupSession == null,
                "Recovery boundary Account switch leaves the local replacement offline");
            await Awaitable.NextFrameAsync();
            if (old.IsCurrent || !root.IsCurrent || !runtime.SessionContext.IsCurrent || previous.UserId != null ||
                StartupData != null || AuthSignedIn) throw new Exception("Account cleanup failed");
#if !GG_DEMO_NO_DIAGNOSTICS
            var replaced = CaptureDiagnostics();
            Verify(frozen.Session + 1 == replaced.Session && frozen.WindowOwner == "Inventory" &&
                !Diagnostics.Open && Diagnostics.Sample.Session == 0 && replaced.Preloaded == 0 &&
                replaced.ActiveAssets == 0 && replaced.PendingAssets == 0 && replaced.ProfileRetries == 0 &&
                replaced.Top == "Home" && replaced.WindowOwner == null && replaced.Badge == 3 && !crystal,
                "Diagnostics account replacement discards frozen data and retains only current owners");
#endif
            Verify(switching.IsCanceled && !crystal && interrupted.Holds == 0 && candidate.Holds == 0 &&
                roomLoads.Count == 0 && !rooms.IsSwitching && ActiveLoad == null,
                "Room Account switch cancels pending loads and unloads both scenes");
            Verify(template.HoldCount == 0 && imported &&
                localResourceGroups.Inspect("practice-assets", ResourceTag.Other, "RoomPanel") == null,
                "Room Last owner drops shared holds without destroying imported assets");
            interrupted.Pause = false;
            await WaitForBoundaryAsync(() => interrupted.Ignored == 2, "old account scene callbacks");
            Verify(interrupted.Completed == 2 && interrupted.Started == 4 && roomLoads.Count == 0 &&
                rooms.CurrentName == null && SharedBadge.HoldCount == 3 && template.HoldCount == 0,
                "Room Late account deliveries cannot repopulate the new session");
            passed("Account switch releases the session and room while retaining client services");
            Verify(!previousPageToken.IsCurrent && !WindowShowing && CurrentPage.Name == "Home" &&
                previousPage.HoldCount == 0 && !previousPage.Asset && account.HoldCount == 0 &&
                !account.Asset && nextCard.HoldCount == 0 && !nextCard.Asset && roomCards.Count == 0,
                "Scope account replacement clears old page window room and account");
            Verify(ReferenceEquals(SharedBadge, badge) && badge.Asset && badge.HoldCount == 3 &&
                accountCard.HoldCount == 1 && pageCard.HoldCount == 1 &&
                !ReferenceEquals(accountCard, account) && !ReferenceEquals(previousPage, pageCard),
                "Scope new account reuses the live global badge with fresh private cards");
        }

        // A training encounter uses the real lobby pool, page and additive hit scene.
        // RequestScore is a loopback push fixture, not an authoritative award endpoint.
        private async Task VerifyTrainingRoundsAsync(Action<string> passed)
        {
            var badge = SharedBadge;
            var connection = online;
            int coins = Coins;
            int baseline = active.Count;
            Action staleHit = null;
            for (int round = 1; round <= 3; round++)
            {
                var owner = runtime.SessionContext.CreateChild("Training/" + round);
                var token = owner.Token;
                var hits = OpenHitScene();
                var target = SpawnToken();
                int hp = 2;
                void Hit()
                {
                    if (!token.IsCurrent || hp == 0) return;
                    target.transform.localScale = Vector3.one * (--hp * .5f);
                    if (hp == 0) RequestScore();
                }

                var initialScale = target.transform.localScale;
                Func<bool> playing = null;
                try
                {
                    var playback = await hits.PlayAsync(30);
                    playing = () => playback.IsPlaying;
                    PublishCoin();
                    if (!ChangeFlow(Flow.Running) || !hits.Scene.isLoaded || !playback.IsPlaying ||
                        hits.Leases != 1 || hits.PrefabHolds(ShowcaseHitScope.Hit) != 1)
                        throw new InvalidOperationException("Training entry failed");
                    staleHit?.Invoke();
                    if (target.transform.localScale != initialScale || hp != 2)
                        throw new InvalidOperationException("Retired attack changed a reused target");
                    Hit();
                    if (hp != 1) throw new InvalidOperationException("Unexpected training damage");
                    Hit();
                    Hit(); // Duplicate terminal callback must not send another request.
                    await WaitUntil(() => connection.Cursor >= round + 1, "training score");
                    if (hp != 0 || connection.Cursor != round + 1 || connection.Pushes != round + 1)
                        throw new InvalidOperationException("Incorrect round credit");
                    OpenInventory();
                    ShowDetails();
                    if (!WindowShowing || CurrentPage.Name != "Inventory" || !ReferenceEquals(window.Parent, CurrentPage))
                        throw new InvalidOperationException("Training window lost its page");
                    staleHit = () =>
                    {
                        if (!token.IsCurrent) return;
                        target.transform.localScale = Vector3.zero;
                        RequestScore();
                    };
                }
                finally
                {
                    owner.Dispose();
                    target.transform.localScale = initialScale;
                    ReleaseToken();
                    HideDetails();
                    Back();
                    ChangeFlow(Flow.Idle);
                    await CloseHitScene();
                }
                await Awaitable.NextFrameAsync();
                if (token.IsCurrent || hits.Scene.isLoaded || playing() || hits.Leases != 0 ||
                    hits.PrefabHolds(ShowcaseHitScope.Hit) != 0 || active.Count != baseline ||
                    WindowShowing || CurrentPage.Name != "Home" || badge.HoldCount != 3)
                    throw new InvalidOperationException("Training exit leaked a round owner");
                passed($"Journey Battle {round} ends once and returns all round resources");
            }
            if (!ReferenceEquals(connection, online) || !LiveReady || socketServer.ActiveSubscriptions != 1 ||
                online.Cursor != 4 || online.Pushes != 4 || socketServer.Revision != 4 || Coins != coins + 3 ||
                !ReferenceEquals(badge, SharedBadge) || accountCard.HoldCount != 1 || pageCard.HoldCount != 1)
                throw new InvalidOperationException("Training changed the lobby baseline");
            passed("Journey Three rounds keep one live subscription and the lobby baseline");
        }

        private static async Task WaitForRoomPauseAsync(RoomLoad load, Task<Scene> task)
        {
            await WaitForBoundaryAsync(() => task.IsCompleted || (load.Paused && load.Running == 2), "room pause");
            if (task.IsCompleted)
            {
                await task;
                throw new InvalidOperationException("Scene committed before resume");
            }
        }

        private static async Task WaitForRoomExit(Scene room)
        {
            double deadline = Time.realtimeSinceStartupAsDouble + 5;
            while (room.isLoaded && Time.realtimeSinceStartupAsDouble < deadline) await Awaitable.NextFrameAsync();
            if (room.isLoaded) throw new TimeoutException("Previous practice room is still loaded.");
        }
    }
}
