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

        private void DrawOnlineRecovery()
        {
            Heading("联机恢复", "验证游戏服会话  →  按需重连  →  恢复订阅  →  补拉遗漏积分");
            if (StartupSession == null)
            {
                GUILayout.Label("当前为离线或独立体验。返回启动页，选择 Start online · sign in 交接会话。", textStyle);
                Button("返回客户端启动", ShowcaseUguiNavigation.ReturnToStartup);
                return;
            }

            var current = online;
            bool running = runtime.State == ClientState.Running;
            bool idle = !AuthBusy && !changingAccount && !Restoring;
            if (current != null)
            {
                GUILayout.BeginVertical(GUI.skin.box);
                GUILayout.Label(running ? current.Stage : "后台挂起 · 回到前台后验证会话", headingStyle);
                GUILayout.Label($"会话 #{AuthGeneration}    连接 #{SocketConnectionId}    积分订阅 {(current.SubscribedGeneration == socketGeneration && SocketConnected ? 1 : 0)}    累计订阅 {current.Subscriptions}", textStyle);
                GUILayout.Label($"恢复 {current.Runs} 轮    合并 {current.Joins} 次    本轮重试 {Mathf.Max(0, current.Recovery.Attempts - 1)} / {retryPolicy.MaxRetries}    校验 {current.Checks} 次", smallStyle);
                GUILayout.Label($"积分 {current.Score}    本地序号 {current.Cursor} / 服务端 {socketServer?.Revision ?? 0}    推送 {current.Pushes} 条    补回 {current.Replayed} 条    快照 {current.Snapshots} 次", textStyle);
                GUILayout.EndVertical();
                GUILayout.Label("先收一条推送，再模拟后台断线。服务端新增两条积分记录（+2、+3），回到前台后只补回缺失部分。", smallStyle);
                GUILayout.BeginHorizontal();
                Button("推送积分 +1", RequestScore, idle && LiveReady);
                Button("模拟后台断线", SimulateBackgroundLoss, idle && LiveReady && pauseOnBackground);
                Button("回到前台", ResumeLobby, !running);
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                Button("模拟在线断线", DropShowcaseSocketFromServer, idle && LiveReady);
                Button("断线并积压 33 条", DropWithBacklog, idle && LiveReady);
                Button("验证并同步", () => _ = RecoverOnlineAsync("手动校验"), idle && running);
                Button("过期后恢复", () =>
                {
                    AuthServer.Auth.ExpireAccess(false);
                    _ = RecoverOnlineAsync("访问凭据过期");
                }, idle && running && AuthSignedIn);
                GUILayout.EndHorizontal();
                if (!pauseOnBackground) GUILayout.Label("启动配置已关闭后台挂起，仍可模拟在线断线。", smallStyle);
            }
            else if (AuthSignedIn)
                Button("重新开启联机恢复", OpenShowcaseSocket, idle && running);

            GUILayout.Space(12);
            DrawGameServerAuth();
        }
    }
}
