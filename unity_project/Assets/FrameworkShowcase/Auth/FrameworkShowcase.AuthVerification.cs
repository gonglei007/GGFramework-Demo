using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using GGFramework.GGUser.Auth;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        internal IEnumerator VerifyGameServerAuth(List<string> checks)
        {
            LoginToShowcaseGameServer();
            yield return ShowcaseSmoke.Until(() => !AuthBusy, "Game server login");
            ShowcaseSmoke.Check(AuthSignedIn && AuthProfileReads == 1, "Game server login reads the protected profile", checks);
            int firstGeneration = AuthGeneration;

            ExpireShowcaseGameToken(false);
            yield return ShowcaseSmoke.Until(() => !AuthBusy, "Game server token renewal");
            ShowcaseSmoke.Check(AuthSignedIn && AuthProfileReads == 2 && AuthRefreshSuccesses == 1 &&
                AuthUnauthorizedResponses == 1 && AuthGeneration > firstGeneration, "Game server 401 refreshes and retries", checks);
            int renewedGeneration = AuthGeneration;

            ExpireShowcaseGameToken(true);
            yield return ShowcaseSmoke.Until(() => !AuthBusy, "Rejected game server refresh");
            ShowcaseSmoke.Check(AuthNeedsLogin && !AuthServerSessionActive && AuthProfileReads == 2 &&
                AuthRefreshFailures == 1, "Rejected game server refresh requires a fresh login", checks);

            LoginToShowcaseGameServer();
            yield return ShowcaseSmoke.Until(() => !AuthBusy, "Game server relogin");
            ShowcaseSmoke.Check(AuthSignedIn && AuthProfileReads == 3 && AuthGeneration > renewedGeneration,
                "Fresh game server login restores access", checks);

            LogoutFromShowcaseGameServer();
            yield return ShowcaseSmoke.Until(() => !AuthBusy, "Game server logout");
            ShowcaseSmoke.Check(AuthLogoutConfirmed && !AuthSignedIn && !AuthServerSessionActive,
                "Game server logout revokes the session", checks);

            yield return VerifyConcurrentUnauthorized(checks);
            yield return VerifyLateRefresh(checks);
        }

        private IEnumerator VerifyConcurrentUnauthorized(List<string> checks)
        {
            using var transport = new GGNetworkGameServerTransport();
            using var held = new HeldRefresh(transport, delayResponse: false);
            using var session = new GameServerSession(new Uri(server.Address), held);
            var login = session.LoginAsync(ShowcaseGameServerTicket());
            yield return ShowcaseSmoke.Until(() => login.IsCompleted, "Concurrent fixture login");
            if (!login.GetAwaiter().GetResult() || !server.Auth.ExpireAccess(false))
                throw new InvalidOperationException("Concurrent fixture could not expire an active session.");

            int unauthorized = AuthUnauthorizedResponses;
            int refreshes = AuthRefreshSuccesses;
            var first = session.PostAuthorizedAsync(ShowcaseAuthFixture.Profile, "{}");
            var second = session.PostAuthorizedAsync(ShowcaseAuthFixture.Profile, "{}");
            yield return ShowcaseSmoke.Until(() => held.Ready && AuthUnauthorizedResponses == unauthorized + 2,
                "Both original protected requests return HTTP 401");
            held.Release();
            yield return ShowcaseSmoke.Until(() => first.IsCompleted && second.IsCompleted, "Concurrent protected request retries");
            ShowcaseSmoke.Check(first.GetAwaiter().GetResult().IsSuccess && second.GetAwaiter().GetResult().IsSuccess &&
                held.Attempts == 1 && AuthRefreshSuccesses == refreshes + 1,
                "Concurrent game server 401 responses share one refresh", checks);

            var logout = session.LogoutAsync();
            yield return ShowcaseSmoke.Until(() => logout.IsCompleted, "Concurrent fixture logout");
            if (!logout.GetAwaiter().GetResult()) throw new InvalidOperationException("Concurrent fixture logout was rejected.");
        }

        private IEnumerator VerifyLateRefresh(List<string> checks)
        {
            using var transport = new GGNetworkGameServerTransport();
            using var held = new HeldRefresh(transport, delayResponse: true);
            using var session = new GameServerSession(new Uri(server.Address), held);
            var login = session.LoginAsync(ShowcaseGameServerTicket());
            yield return ShowcaseSmoke.Until(() => login.IsCompleted, "Late refresh fixture login");
            if (!login.GetAwaiter().GetResult()) throw new InvalidOperationException("Late refresh fixture could not log in.");

            var refresh = session.RefreshAsync();
            yield return ShowcaseSmoke.Until(() => held.Ready || refresh.IsCompleted, "Hold the real successful refresh response");
            if (!held.Ready || refresh.IsCompleted || !held.ReceivedSuccess)
                throw new InvalidOperationException("The HTTP refresh did not reach the response barrier.");

            var logout = session.LogoutAsync();
            yield return ShowcaseSmoke.Until(() => logout.IsCompleted, "Logout while the successful response is held");
            bool revoked = logout.GetAwaiter().GetResult();
            held.Release();
            yield return ShowcaseSmoke.Until(() => refresh.IsCompleted, "Deliver the late refresh response");
            ShowcaseSmoke.Check(revoked && !AuthServerSessionActive && refresh.IsCanceled &&
                session.State == GameServerSessionState.SignedOut && session.UserId == null,
                "Late successful refresh cannot restore a logged-out game server session", checks);
        }

        private sealed class HeldRefresh : IGameServerTransport, IDisposable
        {
            private readonly IGameServerTransport inner;
            private readonly bool delayResponse;
            private readonly TaskCompletionSource<bool> ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
            private readonly TaskCompletionSource<bool> release = new(TaskCreationOptions.RunContinuationsAsynchronously);
            private int attempts;

            internal HeldRefresh(IGameServerTransport inner, bool delayResponse)
            {
                this.inner = inner;
                this.delayResponse = delayResponse;
            }

            internal bool Ready => ready.Task.IsCompleted;
            internal bool ReceivedSuccess => Ready && ready.Task.Result;
            internal int Attempts => Volatile.Read(ref attempts);

            public async Task<GameServerHttpResponse> PostAsync(Uri uri, string json, string bearerToken, CancellationToken token)
            {
                if (uri.AbsolutePath != ShowcaseAuthFixture.Refresh)
                    return await inner.PostAsync(uri, json, bearerToken, token).ConfigureAwait(false);

                Interlocked.Increment(ref attempts);
                if (!delayResponse)
                {
                    ready.TrySetResult(false);
                    await release.Task.ConfigureAwait(false);
                }

                var response = await inner.PostAsync(uri, json, bearerToken, token).ConfigureAwait(false);
                if (delayResponse)
                {
                    ready.TrySetResult(response.IsSuccess);
                    // Emulate a completed response arriving at the session after logout.
                    await release.Task.ConfigureAwait(false);
                }
                return response;
            }

            internal void Release() => release.TrySetResult(true);
            public void Dispose() => Release();
        }
    }
}
