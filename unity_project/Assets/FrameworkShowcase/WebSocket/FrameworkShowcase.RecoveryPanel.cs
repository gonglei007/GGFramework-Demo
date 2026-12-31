using System;
using System.Threading.Tasks;
using GGFramework.GGClient.Runtime;
using SimpleJson;
using UnityEngine;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        private const int OnlineTab = 12;

        private void SimulateBackgroundLoss()
        {
            OnApplicationPause(true);
            DropShowcaseSocketFromServer();
        }

        private void DropWithBacklog() => socketClient.Notify("score.backlog", new JsonObject());

        private void RequestScore() => socketClient.Notify("score.award", new JsonObject());

        private void InjectRecoveryBurst()
        {
            if (!LiveReady || AuthBusy || online.PairNextCheck || !AuthServer.Auth.ExpireAccess(false)) return;
            online.PairNextCheck = true;
            AuthServer.Auth.FailNextProfile();
            socketClient.Notify("score.dropTwice", new JsonObject());
        }

        private Task RejectRecoveryRefreshAsync()
        {
            if (!LiveReady || AuthBusy || !AuthServer.Auth.ExpireAccess(true)) return Task.CompletedTask;
            online.PairNextCheck = true;
            return RecoverOnlineAsync("并发 401 · 刷新被拒");
        }

        private Task ExhaustRecoveryAsync()
        {
            AuthServer.Auth.FailProfiles(retryPolicy.MaxRetries + 1);
            return RecoverOnlineAsync("连续 503");
        }

        private async Task<int> ProbePaymentAsync(int fault)
        {
            int status = 0;
            await RunAuthAsync("模拟支付请求中…", async _ =>
            {
                var scope = online.Scope;
                status = await ShowcaseRecoveryRequests.MockPaymentAsync(
                    new Uri(AuthServer.Address), fault, scope.Cancellation);
                if (scope.IsCurrent) SetAuthStatus($"模拟支付返回 {status}，未自动重试。");
            });
            return status;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private void DrawRecoveryFaults(bool idle)
        {
            var server = AuthServer.Auth;
            GUILayout.Label("故障注入 · 仅使用本机回环服务", headingStyle);
            GUILayout.Label($"服务端累计  断线 {socketServer?.ForcedDrops ?? 0}  ·  有效订阅 {socketServer?.ActiveSubscriptions ?? 0}  ·  资料 401 × {server.UnauthorizedProfiles}  ·  503 × {server.UnavailableReplies}  ·  登录 {server.LoginRequests}  ·  模拟支付 {server.PaymentRequests}", smallStyle);
            if (AuthNeedsLogin)
            {
                Button("模拟登录 503（仅一次）", () =>
                {
                    server.FailNextLogin(503);
                    LoginToShowcaseGameServer();
                }, idle);
                return;
            }
            if (online == null) return;
            bool readyForFault = idle && LiveReady;
            GUILayout.BeginHorizontal();
            Button("双断线 + 并发 401 + 503", InjectRecoveryBurst, readyForFault);
            Button("连续 503 至上限", () => _ = ExhaustRecoveryAsync(), readyForFault);
            Button("并发 401 拒绝刷新", () => _ = RejectRecoveryRefreshAsync(), readyForFault);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            Button("模拟支付 401", () => _ = ProbePaymentAsync(401), readyForFault);
            Button("模拟支付 503", () => _ = ProbePaymentAsync(503), readyForFault);
            GUILayout.EndHorizontal();
        }

#endif
        private void DrawOnlineRecovery()
        {
            Heading("联机恢复", "验证游戏服会话  →  按需重连  →  恢复订阅  →  补拉遗漏积分");
            if (!OnlineEnabled)
            {
                GUILayout.Label("当前为离线或独立体验。返回启动页，选择 Start online · sign in 交接会话。", textStyle);
                Button("返回客户端启动", ShowcaseUguiNavigation.ReturnToStartup);
                return;
            }

            var current = online;
            bool running = runtime.State == ClientState.Running;
            bool idle = !armingDisconnect && !AuthBusy && !changingAccount && !Restoring && current?.PairNextCheck != true;
            if (current != null)
            {
                GUILayout.BeginVertical(GUI.skin.box);
                GUILayout.Label(running ? current.Stage : "后台挂起 · 回到前台后验证会话", headingStyle);
                GUILayout.Label($"会话 #{AuthGeneration}    连接 #{SocketConnectionId}    积分订阅 {(current.SubscribedGeneration == socketGeneration && SocketConnected ? 1 : 0)}    累计订阅 {current.Subscriptions}", textStyle);
                GUILayout.Label($"恢复 {current.Runs} 轮    合并 {current.Joins} 次    本轮重试 {Mathf.Max(0, current.Recovery.Attempts - 1)} / {retryPolicy.MaxRetries}    校验 {current.Checks} 次", smallStyle);
                GUILayout.Label($"积分 {current.Score}    本地序号 {current.Cursor} / 服务端 {socketServer?.Revision ?? 0}    推送 {current.Pushes} 条    补回 {current.Replayed} 条    快照 {current.Snapshots} 次", textStyle);
                GUILayout.EndVertical();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                GUILayout.Label("先收一条推送，再模拟后台断线。服务端新增两条积分记录（+2、+3），回到前台后只补回缺失部分。", smallStyle);
#endif
                GUILayout.BeginHorizontal();
                Button("推送积分 +1", RequestScore, idle && LiveReady);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                Button("模拟后台断线", SimulateBackgroundLoss, idle && LiveReady && pauseOnBackground);
#endif
                Button("回到前台", ResumeLobby, !running);
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                Button("模拟在线断线", DropShowcaseSocketFromServer, idle && LiveReady);
                Button("断线并积压 33 条", DropWithBacklog, idle && LiveReady);
#endif
                Button("验证并同步", () => _ = RecoverOnlineAsync("手动校验"), idle && running);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                Button("过期后恢复", () =>
                {
                    AuthServer.Auth.ExpireAccess(false);
                    _ = RecoverOnlineAsync("访问凭据过期");
                }, idle && running && AuthSignedIn);
#endif
                GUILayout.EndHorizontal();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (!pauseOnBackground) GUILayout.Label("启动配置已关闭后台挂起，仍可模拟在线断线。", smallStyle);
#endif
            }
            else if (AuthSignedIn)
                Button("重新开启联机恢复", OpenShowcaseSocket, idle && running);

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            DrawReconnectInterruptions(idle && running);
            DrawRecoveryFaults(idle && running);
#endif
            GUILayout.Space(12);
            DrawGameServerAuth();
        }
    }
}
