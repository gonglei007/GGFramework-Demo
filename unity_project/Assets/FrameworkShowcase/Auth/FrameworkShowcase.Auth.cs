using System;
using BestHTTP;
using GGFramework.GGUser;
using SimpleJson;
using UnityEngine;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        private HTTPRequest authRequest;
        private int authRevision;
        private string authAccess;
        private string authRefresh;
        private string authUid;

        public bool AuthBusy { get; private set; }
        public bool AuthSignedIn => !string.IsNullOrEmpty(authAccess) && !string.IsNullOrEmpty(authRefresh);
        public bool AuthNeedsLogin { get; private set; }
        public bool AuthServerSessionActive => server?.Auth.HasSession == true;
        public int AuthGeneration { get; private set; }
        public int AuthProfileReads { get; private set; }
        public int AuthRefreshSuccesses { get; private set; }
        public int AuthRefreshFailures { get; private set; }
        public int AuthUnauthorizedResponses { get; private set; }
        public bool AuthLogoutConfirmed { get; private set; }
        public string AuthStatus { get; private set; } = "未登录游戏服";

        public void LoginToShowcaseGameServer()
        {
            if (server == null || http == null || AuthBusy || AuthSignedIn) return;
            AuthBusy = true;
            AuthLogoutConfirmed = false;
            AuthStatus = "正在用渠道票据登录游戏服…";
            var gateway = new GGGatewayClient();
            JsonObject reply = null;
            gateway.onPost = (_, payload, complete) =>
                SendAuth(ShowcaseAuthFixture.Login, payload, null, (status, json) =>
                {
                    if (status != 200 || json == null)
                    {
                        SignInRequired("登录失败，游戏服未签发会话。");
                        return;
                    }
                    reply = json;
                    complete(json.ToString());
                });
            gateway.ExchangeToken(new LoginResult
            {
                success = true,
                channel = ShowcaseAuthFixture.Channel,
                channelUid = ShowcaseAuthFixture.ChannelUid,
                channelToken = ShowcaseAuthFixture.ChannelTicket
            }, result =>
            {
                if (result == null || !result.success || string.IsNullOrEmpty(result.platformUid) ||
                    string.IsNullOrEmpty(result.platformToken) || !AcceptTokens(reply))
                {
                    SignInRequired("登录响应缺少会话信息，请重新登录。");
                    return;
                }
                AuthNeedsLogin = false;
                ReadProfile(false);
            });
        }

        public void ReadShowcaseGameProfile()
        {
            if (server == null || AuthBusy || !AuthSignedIn) return;
            AuthBusy = true;
            AuthStatus = "正在请求受保护的资料…";
            ReadProfile(true);
        }

        public void ExpireShowcaseGameToken(bool rejectRefresh)
        {
            if (AuthBusy || !AuthSignedIn || server?.Auth.ExpireAccess(rejectRefresh) != true) return;
            Log(rejectRefresh ? "服务端已使访问 Token 过期并撤销刷新票据。" : "服务端已使访问 Token 过期。");
            ReadShowcaseGameProfile();
        }

        public void LogoutFromShowcaseGameServer()
        {
            if (server == null || AuthBusy || !AuthSignedIn) return;
            AuthBusy = true;
            AuthLogoutConfirmed = false;
            AuthStatus = "正在撤销服务端会话…";
            var credentials = new JsonObject { ["refreshToken"] = authRefresh };
            SendAuth(ShowcaseAuthFixture.Logout, credentials.ToString(), null, (status, json) =>
            {
                AuthLogoutConfirmed = status == 200 && json != null &&
                    json.TryGetValue("loggedOut", out var acknowledged) && acknowledged is bool success && success;
                SignInRequired(AuthLogoutConfirmed ? "已登出，游戏服会话已撤销。" : "本地已退出，游戏服尚未确认撤销。",
                    requireLogin: false);
            });
        }

        private void ReadProfile(bool allowRefresh)
        {
            SendAuth(ShowcaseAuthFixture.Profile, "{}", authAccess, (status, json) =>
            {
                if (status == 401)
                {
                    AuthUnauthorizedResponses++;
                    if (allowRefresh) RefreshAndRetryProfile();
                    else SignInRequired("游戏服拒绝当前会话，请重新登录。");
                    return;
                }
                AuthBusy = false;
                if (status != 200 || json == null || Value(json, "platformUid") != authUid ||
                    !int.TryParse(Value(json, "sessionGeneration"), out var generation) || generation != AuthGeneration)
                {
                    AuthStatus = "未能读取受保护资料，可重试。";
                    Log(AuthStatus);
                    return;
                }
                AuthProfileReads++;
                AuthStatus = $"已登录 · 会话 #{generation} · 金币 {Value(json, "coins")}";
                Log(AuthStatus);
            });
        }

        private void RefreshAndRetryProfile()
        {
            AuthStatus = "访问 Token 已过期，正在刷新…";
            Log(AuthStatus);
            var request = new JsonObject { ["refreshToken"] = authRefresh };
            SendAuth(ShowcaseAuthFixture.Refresh, request.ToString(), null, (status, json) =>
            {
                if (status != 200 || !AcceptTokens(json))
                {
                    AuthRefreshFailures++;
                    SignInRequired("刷新失败，已清空本地会话，请重新登录。");
                    return;
                }
                AuthRefreshSuccesses++;
                Log("Token 已轮换，重试受保护资料。");
                ReadProfile(false);
            });
        }

        private bool AcceptTokens(JsonObject json)
        {
            string uid = Value(json, "platformUid");
            string access = Value(json, "platformToken");
            string refresh = Value(json, "refreshToken");
            if (string.IsNullOrEmpty(uid) || string.IsNullOrEmpty(access) || string.IsNullOrEmpty(refresh) ||
                (authUid != null && authUid != uid) || !int.TryParse(Value(json, "sessionGeneration"), out var generation) ||
                generation <= AuthGeneration) return false;
            authUid = uid;
            authAccess = access;
            authRefresh = refresh;
            AuthGeneration = generation;
            return true;
        }

        private void SendAuth(string route, string payload, string accessToken, Action<int, JsonObject> completed)
        {
            int revision = ++authRevision;
            authRequest = http.PostJsonWithStatus(new Uri(new Uri(server.Address), route), payload, accessToken, (status, body) =>
            {
                if (disposed || authRevision != revision) return;
                authRequest = null;
                SimpleJson.SimpleJson.TryDeserializeObject(body ?? "", out var decoded);
                completed(status, decoded as JsonObject);
            });
        }

        private static string Value(JsonObject data, string key) =>
            data != null && data.TryGetValue(key, out var value) ? value?.ToString() : null;

        private void SignInRequired(string status, bool requireLogin = true)
        {
            authUid = authAccess = authRefresh = null;
            AuthBusy = false;
            AuthNeedsLogin = requireLogin;
            AuthStatus = status;
            Log(status);
        }

        private void DisposeAuthExperience()
        {
            authRevision++;
            authRequest?.Abort();
            authRequest = null;
            authUid = authAccess = authRefresh = null;
        }

        private void DrawGameServerAuth()
        {
            Heading("GGUser · 游戏服认证", "用本地渠道票据登录，观察访问 Token 过期后刷新。也可以撤销刷新票据，体验清理会话后重新登录。");
            GUILayout.Label(AuthStatus, textStyle);
            GUILayout.Label($"资料请求成功 {AuthProfileReads} 次    刷新成功 {AuthRefreshSuccesses} 次    刷新失败 {AuthRefreshFailures} 次", smallStyle);
            GUILayout.BeginHorizontal();
            Button(AuthNeedsLogin ? "重新登录游戏服" : "登录游戏服", LoginToShowcaseGameServer, !AuthBusy && !AuthSignedIn && server != null);
            Button("读取游戏资料", ReadShowcaseGameProfile, !AuthBusy && AuthSignedIn);
            Button("登出游戏服", LogoutFromShowcaseGameServer, !AuthBusy && AuthSignedIn);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            Button("模拟过期并刷新", () => ExpireShowcaseGameToken(false), !AuthBusy && AuthSignedIn);
            Button("模拟过期且刷新被拒", () => ExpireShowcaseGameToken(true), !AuthBusy && AuthSignedIn);
            GUILayout.EndHorizontal();
            GUILayout.Space(14);
        }
    }
}
