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

        private Task<Scene> SwitchRoomAsync(string name, bool fail = false, bool interactive = false) =>
            rooms.SwitchAsync(name, async stage =>
            {
                var room = SceneManager.CreateScene("ClientRoom-" + GetEntityId() + "-" + ++roomNumber);
                stage.Context.Defer("Unload practice room", () =>
                {
                    if (room.isLoaded) SceneManager.UnloadSceneAsync(room);
                });
                BindRoom(stage.Context, room, name);
                stage.Report(.25f);
                if (interactive) await Task.Delay(1200, stage.Context.Cancellation);
                await Awaitable.NextFrameAsync();
                stage.Context.Cancellation.ThrowIfCancellationRequested();
                if (fail) throw new InvalidOperationException("模拟加载失败，已保留原场景");
                var marker = new GameObject(name);
                SceneManager.MoveGameObjectToScene(marker, room);
                stage.Report(.8f);
                await Awaitable.NextFrameAsync();
                return room;
            });

        private async void ChangeRoom(string name, bool fail = false)
        {
            var session = runtime.SessionContext.Token;
            try
            {
                await SwitchRoomAsync(name, fail, interactive: true);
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
                else Log($"旧会话已清理，进入本地会话 {sessionNumber}，共享徽标仍有 {SharedBadge.refCount} 份持有。");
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
            GUILayout.BeginHorizontal();
            Button("进入训练场", () => ChangeRoom("训练场"), available && rooms.CurrentName != "训练场");
            Button("进入补给站", () => ChangeRoom("补给站"), available && rooms.CurrentName != "补给站");
            Button("模拟切场失败", () => ChangeRoom("故障场景", true), available);
            Button("取消切换", rooms.Cancel, rooms.IsSwitching);
            GUILayout.EndHorizontal();
            GUILayout.Space(10);
            GUILayout.Label($"资料恢复尝试 {recovery.Attempts} 次  ·  最大重试 {retryPolicy.MaxRetries} 次  ·  间隔 {retryPolicy.DelayMilliseconds} ms", textStyle);
            Button("让下一次资料请求返回 503 并恢复", () =>
            {
                AuthServer.Auth.FailNextProfile();
                ReadShowcaseGameProfile();
            }, AuthSignedIn && !AuthBusy && !changingAccount);
            Button("演练初始化失败、退出重开与旧回调隔离", () => ExerciseRuntime(Log));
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
            var row = groups.Put(group, tag, new GroupResource("test", key, probe));
            using var first = groups.AcquireAsset(group, tag, key, _ => { });
            await flow.SwitchAsync("old", stage =>
            {
                stage.Context.Own(groups.AcquireAsset(group, tag, key, _ => { }));
                return Task.FromResult("old");
            });
            first.Dispose();
            first.Dispose();
            var next = new TextAsset("next");
            groups.Put(group, tag, new GroupResource("test", key, next));
            await Awaitable.NextFrameAsync();
            bool retained = row.refCount == 1 && probe && destroyed == 0;
            await flow.SwitchAsync("new", _ => Task.FromResult("new"));
            await Awaitable.NextFrameAsync();
            bool retired = destroyed == 1 && !probe && row.refCount == 0 &&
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
            ExerciseRuntime(passed);
            await VerifyRetiredAssetAsync(passed);
            if (runtime.State != ClientState.Running || runtime.StartedCount != 3) throw new Exception("Missing modules");
            runtime.Suspend();
            if (runtime.State != ClientState.Suspended) throw new Exception("Suspend failed");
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
            Verify(badge.refCount == 3 && badge.assetObject && pageCard.refCount == 1 && account.refCount == 1,
                "Scope global account and page hold one shared badge each");
            var first = await SwitchRoomAsync("训练场");
            var original = ActiveRoomCard;
            var failure = SwitchRoomAsync("故障场景", true);
            var rejected = CandidateCard;
            Verify(rejected != null && rejected.refCount == 1 && original.refCount == 1 &&
                !ReferenceEquals(rejected, original) && badge.refCount == 5,
                "Scope candidate and current scene coexist with separate cards");
            try { await failure; }
            catch (InvalidOperationException error) when (error.Message.StartsWith("模拟加载失败")) { }
            if (!first.isLoaded || rooms.Current != first) throw new Exception("Lost previous scene");
            passed("Failed scene preparation retains the live room");
            await Awaitable.NextFrameAsync();
            Verify(CandidateCard == null && rejected.refCount == 0 && !rejected.assetObject &&
                ReferenceEquals(ActiveRoomCard, original) && original.refCount == 1 &&
                ((TextAsset)original.assetObject).text == "训练场" && badge.refCount == 4,
                "Scope failed scene releases only the candidate and keeps the old card readable");

            var pending = SwitchRoomAsync("补给站", interactive: true);
            var cancelled = CandidateCard;
            rooms.Cancel();
            try { await pending; }
            catch (OperationCanceledException) { }
            await Awaitable.NextFrameAsync();
            Verify(pending.IsCanceled && !rooms.IsSwitching && !cancelled.assetObject && cancelled.refCount == 0 &&
                first.isLoaded && ReferenceEquals(ActiveRoomCard, original) && original.assetObject &&
                badge.refCount == 4 && roomCards.Count == 1,
                "Scope cancelled scene releases its card before same-name retry");

            var second = await SwitchRoomAsync("补给站");
            await WaitForRoomExit(first);
            if (!second.isLoaded || rooms.Current != second) throw new Exception("Scene not switched");
            passed("Scene switch commits the new room and unloads the previous one");

            var nextCard = ActiveRoomCard;
            if (original.refCount != 0 || badge.refCount != 4)
                throw new Exception("Scene handles were not returned on commit");
            // Unload can mark a Scene unloaded before Unity processes Destroy at frame end.
            await Awaitable.NextFrameAsync();
            Verify(original.refCount == 0 && !original.assetObject && nextCard.refCount == 1 &&
                ((TextAsset)nextCard.assetObject).text == "补给站" && roomCards.Count == 1 &&
                ReferenceEquals(badge, SharedBadge) && badge.refCount == 4,
                "Scope successful retry replaces only the previous scene");

            AuthServer.Auth.FailNextProfile();
            await ReadStartupProfileAsync();
            if (AuthProfileReads != 2 || recovery.Attempts != 2) throw new Exception("Profile retry failed");
            passed("ClientRecovery retries a transient 503 using the handed-off session");
            var old = runtime.SessionContext.Token;
            var root = runtime.RootContext.Token;
            var previous = StartupSession;
            OpenInventory();
            ShowDetails();
            var previousPage = pageCard;
            var previousPageToken = pageGeneration.Capture();
            var oldSocket = socketServer;
            var release = await HoldRecoveryAsync(passed, "Account switch");
            await EndAccountAsync();
            if (account.refCount != 0 || previousPage.refCount != 0 || nextCard.refCount != 0)
                throw new Exception("Account handles survived session replacement");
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
            passed("Account switch releases the session and room while retaining client services");
            Verify(!previousPageToken.IsCurrent && !WindowShowing && CurrentPage.Name == "Home" &&
                previousPage.refCount == 0 && !previousPage.assetObject && account.refCount == 0 &&
                !account.assetObject && nextCard.refCount == 0 && !nextCard.assetObject && roomCards.Count == 0,
                "Scope account replacement clears old page window room and account");
            Verify(ReferenceEquals(SharedBadge, badge) && badge.assetObject && badge.refCount == 3 &&
                accountCard.refCount == 1 && pageCard.refCount == 1 &&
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
                    WindowShowing || CurrentPage.Name != "Home" || badge.refCount != 3)
                    throw new InvalidOperationException("Training exit leaked a round owner");
                passed($"Journey Battle {round} ends once and returns all round resources");
            }
            if (!ReferenceEquals(connection, online) || !LiveReady || socketServer.ActiveSubscriptions != 1 ||
                online.Cursor != 4 || online.Pushes != 4 || socketServer.Revision != 4 || Coins != coins + 3 ||
                !ReferenceEquals(badge, SharedBadge) || accountCard.refCount != 1 || pageCard.refCount != 1)
                throw new InvalidOperationException("Training changed the lobby baseline");
            passed("Journey Three rounds keep one live subscription and the lobby baseline");
        }

        private static async Task WaitForRoomExit(Scene room)
        {
            double deadline = Time.realtimeSinceStartupAsDouble + 5;
            while (room.isLoaded && Time.realtimeSinceStartupAsDouble < deadline) await Awaitable.NextFrameAsync();
            if (room.isLoaded) throw new TimeoutException("Previous practice room is still loaded.");
        }
    }
}
