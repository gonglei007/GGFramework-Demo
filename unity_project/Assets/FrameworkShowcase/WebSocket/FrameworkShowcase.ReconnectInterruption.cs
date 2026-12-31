using System;
using System.Threading.Tasks;
using UnityEngine;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        private bool armingDisconnect;

        private async Task EnterReconnectWaitAsync()
        {
            if (armingDisconnect || !LiveReady || AuthBusy || changingAccount ||
                retryPolicy.MaxRetries == 0 || retryPolicy.DelayMilliseconds == 0)
                throw new InvalidOperationException("需要在线订阅、可用的重试次数和非零重试间隔。");

            var current = online;
            var token = current.Scope.Cancellation;
            int before = current.Runs;
            double deadline = Time.realtimeSinceStartupAsDouble + 15;
            armingDisconnect = true;
            try
            {
                AuthServer.Auth.FailNextProfile();
                DropShowcaseSocketFromServer();
                // Wait for the real HTTP 503, after ClientRecovery has entered its retry delay.
                // Never apply the selected action to a replacement connection or another user.
                do
                {
                    await Awaitable.NextFrameAsync(token);
                    token.ThrowIfCancellationRequested();
                    if (current != online || changingAccount || disposed || current.Runs > before + 1 ||
                        Time.realtimeSinceStartupAsDouble > deadline)
                        throw new InvalidOperationException("本轮断线演练已结束。");
                }
                while (current.Runs == before || (Restoring && !current.WaitingToReconnect &&
                       current.Recovery.Attempts == 1));

                if (!Restoring || !current.WaitingToReconnect || SocketConnected ||
                    current.Recovery.Attempts != 1 || AuthBusy)
                    throw new InvalidOperationException("未进入重连等待，请检查配置后重试。");
            }
            finally { armingDisconnect = false; }
        }

        private async Task SwitchOnlineAccountAsync()
        {
            string next = authSession.UserId == ShowcaseAuthFixture.ChannelUid
                ? ShowcaseAuthFixture.OtherUid : ShowcaseAuthFixture.ChannelUid;
            await EndAccountAsync();
            if (disposed) return;
            switchedUid = next;
            await SignInAsync();
        }

        private async void InterruptReconnect(Func<Task> interrupt)
        {
            try
            {
                var target = online;
                await EnterReconnectWaitAsync();
                if (target != null && target == online && target.Scope.IsCurrent && target.WaitingToReconnect &&
                    !disposed && !changingAccount && !AuthBusy && Restoring)
                    await interrupt();
            }
            catch (OperationCanceledException) { }
            catch (Exception error) { if (!disposed) Log("断线演练：" + error.Message); }
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private void DrawReconnectInterruptions(bool idle)
        {
            GUILayout.Label($"重连等待 · 当前账号 {authSession?.UserId ?? "未登录"}", headingStyle);
            GUILayout.Label("下方每个按钮都会先断开连接，让资料请求返回一次 503，再在首次重试前执行所选操作。", smallStyle);
            bool available = idle && LiveReady && !armingDisconnect &&
                retryPolicy.MaxRetries > 0 && retryPolicy.DelayMilliseconds > 0;
            GUILayout.BeginHorizontal();
            Button("等待时退出大厅", () => InterruptReconnect(() =>
            {
                CloseShowcaseSocket();
                ShowcaseUguiNavigation.ReturnToStartup();
                return Task.CompletedTask;
            }), available);
            Button("等待时登出", () => InterruptReconnect(() =>
            {
                LogoutFromShowcaseGameServer();
                return Task.CompletedTask;
            }), available);
            Button("等待时切换账号", () => InterruptReconnect(SwitchOnlineAccountAsync), available);
            GUILayout.EndHorizontal();
        }
#endif
    }
}
