using System;
using System.Threading.Tasks;
using GGFramework.GGClient.Recovery;
using GGFramework.GGUser;
using GGFramework.GGUser.Auth;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        private GameServerSession authSession;
        private GGNetworkGameServerTransport authTransport;
        private ShowcaseServer startupAuthServer;
        // An explicit switch in the online lobby uses the lobby fixture and a new session.
        // Keep StartupSession reserved for the original handoff.
        private string switchedUid;
        private bool OnlineEnabled => startupAuthServer != null || switchedUid != null;
        private ShowcaseServer AuthServer => startupAuthServer ?? server;
        internal GameServerSession StartupSession => startupAuthServer == null ? null : authSession;

        public bool AuthBusy { get; private set; }
        public bool AuthSignedIn => authSession?.State == GameServerSessionState.SignedIn;
        public bool AuthNeedsLogin => authSession?.State == GameServerSessionState.ReauthenticationRequired;
        public bool AuthServerSessionActive => AuthServer?.Auth.HasSession == true;
        public int AuthGeneration { get; private set; }
        public int AuthProfileReads { get; private set; }
        public int AuthRefreshSuccesses => AuthServer?.Auth.AcceptedRefreshes ?? 0;
        public int AuthRefreshFailures => AuthServer?.Auth.RejectedRefreshes ?? 0;
        public int AuthUnauthorizedResponses => AuthServer?.Auth.UnauthorizedProfiles ?? 0;
        public bool AuthLogoutConfirmed { get; private set; }
        public string AuthStatus { get; private set; } = "未登录游戏服";

        public void LoginToShowcaseGameServer() => _ = SignInAsync();

        private Task SignInAsync()
        {
            if (AuthSignedIn) return Task.CompletedTask;
            return RunAuthAsync("正在用渠道票据登录游戏服…", async session =>
            {
                AuthLogoutConfirmed = false;
                var ticket = ShowcaseGameServerTicket();
                if (switchedUid != null) ticket.channelUid = switchedUid;
                bool signedIn = await session.LoginAsync(ticket);
                if (disposed) return;
                if (signedIn)
                {
                    await ReadProfile(session);
                    if (OnlineEnabled && session == authSession && AuthSignedIn) await BeginOnlineAsync(false);
                }
                else SetAuthStatus("登录失败，游戏服未签发会话。");
            });
        }

        public void ReadShowcaseGameProfile()
        {
            if (AuthSignedIn) RunAuth("正在请求受保护的资料…", ReadProfile);
        }

        public void ExpireShowcaseGameToken(bool rejectRefresh)
        {
            if (AuthBusy || !AuthSignedIn || AuthServer?.Auth.ExpireAccess(rejectRefresh) != true) return;
            Log(rejectRefresh ? "服务端已使访问 Token 过期并撤销刷新票据。" : "服务端已使访问 Token 过期。");
            ReadShowcaseGameProfile();
        }

        public void LogoutFromShowcaseGameServer()
        {
            if (!AuthSignedIn || AuthBusy || changingAccount) return;
            if (online != null) CloseShowcaseSocket();
            RunAuth("正在撤销服务端会话…", async session =>
            {
                AuthLogoutConfirmed = false;
                bool revoked = await session.LogoutAsync();
                if (disposed) return;
                AuthLogoutConfirmed = revoked;
                SetAuthStatus(revoked ? "已登出，游戏服会话已撤销。" : "本地已退出，游戏服尚未确认撤销。");
            });
        }

        private async Task ReadProfile(GameServerSession session)
        {
            // Only this idempotent profile read may be retried. GGUser owns credential refresh.
            GameServerHttpResponse response = default;
            var result = await recovery.RecoverAsync(async cancellation =>
            {
                response = await ShowcaseRecoveryRequests.ReadAsync(session, ShowcaseAuthFixture.Profile, cancellation);
                if (AuthNeedsLogin) return RecoveryResult.LoginRequired;
                if (response.StatusCode == 503) return RecoveryResult.Retry;
                return response.IsSuccess ? RecoveryResult.Restored : RecoveryResult.Exhausted;
            });
            if (disposed || session != authSession) return;
            if (result == RecoveryResult.LoginRequired)
            {
                if (online != null) CloseShowcaseSocket();
                SetAuthStatus("会话失效，请重新登录。");
                return;
            }
            if (result != RecoveryResult.Restored || !response.IsSuccess || !(ShowcaseServer.ReadJsonObject(response.Body) is JObject profile) ||
                Value(profile, "platformUid") != session.UserId ||
                !int.TryParse(Value(profile, "sessionGeneration"), out var generation))
            {
                SetAuthStatus("未能读取受保护资料，可重试。");
                return;
            }
            AuthGeneration = generation;
            AuthProfileReads++;
            SetAuthStatus($"已登录 · 会话 #{generation} · 金币 {Value(profile, "coins")}");
        }

        internal async Task ReadStartupProfileAsync()
        {
            if (StartupSession == null) return;
            int before = AuthProfileReads;
            await RunAuthAsync("正在使用启动阶段交接的会话读取游戏资料…", ReadProfile);
            if (before == 0 && AuthProfileReads == 1 && AuthSignedIn)
                await BeginOnlineAsync(true);
        }

        private async void RunAuth(string pending, Func<GameServerSession, Task> operation) =>
            await RunAuthAsync(pending, operation);

        private async Task RunAuthAsync(string pending, Func<GameServerSession, Task> operation)
        {
            if (disposed || changingAccount || AuthServer == null || AuthBusy) return;
            AuthBusy = true;
            AuthStatus = pending;
            try
            {
                if (authSession == null)
                {
                    authTransport ??= new GGNetworkGameServerTransport();
                    authSession = new GameServerSession(new Uri(AuthServer.Address), authTransport);
                }
                await operation(authSession);
            }
            catch (Exception)
            {
                if (!disposed)
                    SetAuthStatus(AuthNeedsLogin ? "会话失效，请重新登录。" : "游戏服请求未完成，请重试。");
            }
            finally
            {
                if (!disposed) AuthBusy = false;
            }
        }

        private static string Value(JObject data, string key) =>
            data.TryGetValue(key, out var value) ? value?.ToString() : null;

        internal static LoginResult ShowcaseGameServerTicket() => new LoginResult
        {
            success = true,
            channel = ShowcaseAuthFixture.Channel,
            channelUid = ShowcaseAuthFixture.ChannelUid,
            channelToken = ShowcaseAuthFixture.ChannelTicket
        };

        private void SetAuthStatus(string status)
        {
            AuthStatus = status;
            Log(status);
        }

        private void DisposeAuthExperience(ShowcaseCleanup cleanup)
        {
            if (startupAuthServer == null) cleanup.Run("Auth session", () => authSession?.Dispose());
            startupAuthServer = null;
            switchedUid = null;
            authSession = null;
            cleanup.Run("Auth transport", () => authTransport?.Dispose());
            authTransport = null;
        }

        private void DrawGameServerAuth()
        {
            bool idle = !AuthBusy && !Restoring && !changingAccount && online?.PairNextCheck != true;
            Heading("GGUser · 游戏服认证", "用本地渠道票据登录，观察访问 Token 过期后刷新。也可以撤销刷新票据，体验清理会话后重新登录。");
            GUILayout.Label(AuthStatus, textStyle);
            GUILayout.Label($"资料请求成功 {AuthProfileReads} 次    刷新成功 {AuthRefreshSuccesses} 次    刷新失败 {AuthRefreshFailures} 次", smallStyle);
            GUILayout.BeginHorizontal();
            Button(AuthNeedsLogin ? "重新登录游戏服" : "登录游戏服", LoginToShowcaseGameServer, idle && !AuthSignedIn && AuthServer != null);
            Button("读取游戏资料", ReadShowcaseGameProfile, idle && AuthSignedIn);
            Button("登出游戏服", LogoutFromShowcaseGameServer, AuthSignedIn && !AuthBusy && !changingAccount);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Button("模拟过期并刷新", () => ExpireShowcaseGameToken(false), idle && AuthSignedIn);
            Button("模拟过期且刷新被拒", () => ExpireShowcaseGameToken(true), idle && AuthSignedIn);
#endif
            GUILayout.EndHorizontal();
            GUILayout.Space(14);
        }
    }
}
