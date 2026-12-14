using System;
using Newtonsoft.Json.Linq;

namespace GGFramework.Demo
{
    // Single test account and in-memory credentials for the loopback fixture.
    internal sealed class ShowcaseAuthFixture
    {
        internal const string Channel = "showcase";
        internal const string ChannelUid = "local-player";
        internal const string ChannelTicket = "showcase-local-ticket";
        internal const string Login = "/ggaccount/token";
        internal const string Profile = "/ggaccount/profile";
        internal const string Refresh = "/ggaccount/refresh";
        internal const string Logout = "/ggaccount/logout";

        private readonly object gate = new object();
        private string access;
        private string refresh;
        private string previousRefresh;
        private DateTime expires;
        private bool refreshRevoked;
        private int generation;
        private bool failNextProfile;
        internal void FailNextProfile() { lock (gate) failNextProfile = true; }
        private int unauthorizedProfiles;
        private int acceptedRefreshes;
        private int rejectedRefreshes;
        internal bool HasSession { get { lock (gate) return !string.IsNullOrEmpty(refresh); } }
        internal int UnauthorizedProfiles { get { lock (gate) return unauthorizedProfiles; } }
        internal int AcceptedRefreshes { get { lock (gate) return acceptedRefreshes; } }
        internal int RejectedRefreshes { get { lock (gate) return rejectedRefreshes; } }

        internal bool ExpireAccess(bool revokeRefresh)
        {
            lock (gate)
            {
                if (refresh == null) return false;
                expires = DateTime.MinValue;
                refreshRevoked = revokeRefresh;
                return true;
            }
        }

        internal (string status, JObject body) Post(string path, string authorization, JObject request)
        {
            lock (gate)
            {
                switch (path)
                {
                    case Login:
                        if (Value(request, "channel") != Channel || Value(request, "channelUid") != ChannelUid ||
                            Value(request, "channelToken") != ChannelTicket) return Rejected("invalid login ticket");
                        previousRefresh = null;
                        return IssueTokens();
                    case Profile:
                        if (access == null || authorization != "Bearer " + access || DateTime.UtcNow >= expires)
                        {
                            unauthorizedProfiles++;
                            return Rejected("access token expired or invalid");
                        }
                        if (failNextProfile)
                        {
                            failNextProfile = false;
                            return ("503 Service Unavailable", new JObject { ["error"] = "temporary" });
                        }
                        return ("200 OK", new JObject { ["platformUid"] = ChannelUid, ["coins"] = 128, ["sessionGeneration"] = generation });
                    case Refresh:
                        if (refresh == null || Value(request, "refreshToken") != refresh)
                        {
                            rejectedRefreshes++;
                            return Rejected("invalid refresh token");
                        }
                        if (refreshRevoked)
                        {
                            rejectedRefreshes++;
                            Clear();
                            return Rejected("refresh token revoked");
                        }
                        acceptedRefreshes++;
                        previousRefresh = refresh;
                        return IssueTokens();
                    case Logout:
                        // Let the fixture revoke a token family while its newest grant is still in transit.
                        string grant = Value(request, "refreshToken");
                        if (refresh == null || grant == null || (grant != refresh && grant != previousRefresh))
                            return Rejected("invalid session");
                        Clear();
                        return ("200 OK", new JObject { ["loggedOut"] = true });
                    default:
                        return ("404 Not Found", new JObject { ["error"] = "unknown auth route" });
                }
            }
        }

        private (string, JObject) IssueTokens()
        {
            access = Guid.NewGuid().ToString("N");
            refresh = Guid.NewGuid().ToString("N");
            expires = DateTime.UtcNow.AddMinutes(2);
            refreshRevoked = false;
            return ("200 OK", new JObject
            {
                ["platformUid"] = ChannelUid,
                ["platformToken"] = access,
                ["refreshToken"] = refresh,
                ["sessionGeneration"] = ++generation
            });
        }

        private void Clear()
        {
            access = refresh = previousRefresh = null;
            expires = DateTime.MinValue;
            refreshRevoked = false;
        }

        private static (string, JObject) Rejected(string reason) =>
            ("401 Unauthorized", new JObject { ["error"] = reason });

        private static string Value(JObject body, string key) =>
            body != null && body.TryGetValue(key, out var value) ? value?.ToString() : null;
    }
}
