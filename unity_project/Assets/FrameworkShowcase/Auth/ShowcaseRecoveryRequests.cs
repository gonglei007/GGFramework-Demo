using System;
using System.Threading;
using System.Threading.Tasks;
using GGFramework.GGUser.Auth;

namespace GGFramework.Demo
{
    // GGUser can refresh and resend a protected POST. Only the exact profile read opts in.
    // The raw transport used for commands has no recovery or refresh loop.
    internal static class ShowcaseRecoveryRequests
    {
        internal static Task<GameServerHttpResponse> ReadAsync(GameServerSession session, string path, CancellationToken token)
        {
            if (path != ShowcaseAuthFixture.Profile)
                throw new InvalidOperationException("Only the profile read can be replayed.");
            return session.PostAuthorizedAsync(path, "{}", token);
        }

        internal static bool CanRepeatSocketRequest(string route) =>
            route == "score.subscribe" || route == "score.changes";

        internal static async Task<int> MockPaymentAsync(Uri server, int fault, CancellationToken token)
        {
            // This local endpoint only returns failures. Never submit a real channel order here.
            if (!server.IsLoopback) throw new ArgumentException("Payment probes require loopback.", nameof(server));
            if (fault != 401 && fault != 503) throw new ArgumentOutOfRangeException(nameof(fault));
            using var transport = new GGNetworkGameServerTransport();
            var response = await transport.PostAsync(new Uri(server, ShowcaseAuthFixture.Payment),
                "{\"fault\":" + fault + "}", null, token);
            return response.StatusCode;
        }
    }
}
