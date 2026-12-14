using System;
using System.Threading.Tasks;
using GGFramework.GGClient.Flow;
using GGFramework.GGClient.Recovery;
using GGFramework.GGClient.Runtime;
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
            rooms = new ClientFlow<Scene>(runtime.Session);
            recovery = new ClientRecovery(runtime.Session, retryPolicy);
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
                suspendedBySystem = false;
                runtime.Resume();
            }
        }

        private Task<Scene> SwitchRoomAsync(string name, bool fail = false, bool interactive = false) =>
            rooms.SwitchAsync(name, async stage =>
            {
                var room = SceneManager.CreateScene("ClientRoom-" + GetEntityId() + "-" + ++roomNumber);
                stage.Scope.Defer("Unload practice room", () =>
                {
                    if (room.isLoaded) SceneManager.UnloadSceneAsync(room);
                });
                stage.Report(.25f);
                if (interactive) await Task.Delay(1200, stage.Scope.Cancellation);
                await Awaitable.NextFrameAsync();
                stage.Scope.Cancellation.ThrowIfCancellationRequested();
                if (fail) throw new InvalidOperationException("模拟加载失败，已保留原场景");
                var marker = new GameObject(name);
                SceneManager.MoveGameObjectToScene(marker, room);
                stage.Report(.8f);
                await Awaitable.NextFrameAsync();
                return room;
            });

        private async void ChangeRoom(string name, bool fail = false)
        {
            try
            {
                await SwitchRoomAsync(name, fail, interactive: true);
                if (!disposed && rooms.LastExitError != null) Log(rooms.LastExitError.Message);
                if (!disposed) Log("流程已切换到 " + rooms.CurrentName);
            }
            catch (OperationCanceledException) { if (!disposed) Log("已取消切换"); }
            catch (Exception error) { if (!disposed) Log(error.Message); }
        }

        private async Task EndAccountAsync()
        {
            if (AuthBusy || changingAccount) throw new InvalidOperationException("请等待当前账号操作结束");
            changingAccount = true;
            try
            {
                if (AuthSignedIn) await authSession.LogoutAsync();
                if (disposed) return;
                // Keep client services while retiring the user, their flow and all account-owned handles.
                var cleanup = new ShowcaseCleanup();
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

        private async void SwitchAccount()
        {
            try
            {
                await EndAccountAsync();
                if (!disposed) ShowcaseUguiNavigation.ReturnToStartup();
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
            Button("恢复", runtime.Resume, runtime.State == ClientState.Suspended);
            Button("切换账号并返回启动", SwitchAccount, !AuthBusy && !changingAccount);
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
            var old = probe.Session.Token;
            int published = 0;
            Action late = () => { if (old.IsCurrent) published++; };
            probe.RestartAsync().GetAwaiter().GetResult();
            late();
            if (published != 0 || leases != 1 || !probe.Session.IsCurrent) throw new Exception("Restart isolation failed");
            passed("Runtime restart ignores the previous session callback");
            probe.Stop();
            probe.Stop();
            if (leases != 0 || probe.State != ClientState.Stopped) throw new Exception("Stop failed");
            passed("Repeated runtime shutdown releases each lease once");
        }

        internal async Task VerifyRuntimeAsync(Action<string> passed)
        {
            ExerciseRuntime(passed);
            if (runtime.State != ClientState.Running || runtime.StartedCount != 3) throw new Exception("Missing modules");
            runtime.Suspend();
            if (runtime.State != ClientState.Suspended) throw new Exception("Suspend failed");
            runtime.Resume();
            if (runtime.State != ClientState.Running) throw new Exception("Resume failed");
            passed("Runtime modules suspend and resume in the live lobby");

            var first = await SwitchRoomAsync("训练场");
            try { await SwitchRoomAsync("故障场景", true); }
            catch (InvalidOperationException error) when (error.Message.StartsWith("模拟加载失败")) { }
            if (!first.isLoaded || rooms.Current != first) throw new Exception("Lost previous scene");
            passed("Failed scene preparation retains the live room");
            var second = await SwitchRoomAsync("补给站");
            await WaitForRoomExit(first);
            if (!second.isLoaded || rooms.Current != second) throw new Exception("Scene not switched");
            passed("Scene switch commits the new room and unloads the previous one");

            AuthServer.Auth.FailNextProfile();
            await ReadStartupProfileAsync();
            if (AuthProfileReads != 2 || recovery.Attempts != 2) throw new Exception("Profile retry failed");
            passed("ClientRecovery retries a transient 503 using the handed-off session");
            var old = runtime.Session.Token;
            var root = runtime.Root.Token;
            var previous = StartupSession;
            await EndAccountAsync();
            await WaitForRoomExit(second);
            if (old.IsCurrent || !root.IsCurrent || !runtime.Session.IsCurrent || previous.UserId != null ||
                StartupData != null || AuthSignedIn) throw new Exception("Account cleanup failed");
            passed("Account switch releases the session and room while retaining client services");
        }

        private static async Task WaitForRoomExit(Scene room)
        {
            double deadline = Time.realtimeSinceStartupAsDouble + 5;
            while (room.isLoaded && Time.realtimeSinceStartupAsDouble < deadline) await Awaitable.NextFrameAsync();
            if (room.isLoaded) throw new TimeoutException("Previous practice room is still loaded.");
        }
    }
}
