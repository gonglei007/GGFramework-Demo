using System;
using System.Threading.Tasks;
using UnityEngine;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        // Only armed by the startup suite. Hold one real reply at the main-thread
        // dispatch boundary, without delaying the server or fabricating a score.
        private sealed class HeldCatchUp
        {
            internal Action Release;
            internal bool Applied;
        }

        private HeldCatchUp nextCatchUp;

        private static async Task WaitForBoundaryAsync(Func<bool> condition, string phase)
        {
            double deadline = Time.realtimeSinceStartupAsDouble + 15;
            while (!condition())
            {
                if (Time.realtimeSinceStartupAsDouble >= deadline)
                    throw new TimeoutException("Recovery boundary: " + phase);
                await Awaitable.NextFrameAsync();
            }
        }

        private static void Boundary(bool condition, Action<string> passed, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
            passed(message);
        }

        private async Task<Action> HoldRecoveryAsync(Action<string> passed, string scenario)
        {
            if (!LiveReady || nextCatchUp != null || AuthBusy)
                throw new InvalidOperationException("Expected a live, idle online lobby");
            var retired = online;
            var service = socketServer;
            int cursor = retired.Cursor, score = retired.Score, pulls = retired.Pulls;
            int subscriptions = retired.Subscriptions;
            var hold = nextCatchUp = new HeldCatchUp();
            try
            {
                DropShowcaseSocketFromServer();
                await WaitForBoundaryAsync(() => hold.Release != null, scenario);
            }
            finally { nextCatchUp = null; }

            int generation = socketGeneration;
            if (!Restoring || !SocketConnected || service.Revision != cursor + 2 ||
                !service.IsSubscribed(SocketConnectionId) || retired.Subscriptions != subscriptions + 1 ||
                retired.Pulls != pulls || retired.Score != score || retired.Cursor != cursor)
                throw new InvalidOperationException("Catch-up was not pending: " + scenario);

            // Join the actual in-flight operation so disposal must wake a waiting caller.
            var waiter = RecoverOnlineAsync("等待补拉时结束会话");
            if (waiter.IsCompleted) throw new InvalidOperationException("Missing recovery waiter");
            return () =>
            {
                hold.Release();
                UpdateShowcaseSocket();
                if (hold.Applied || retired.Scope.IsCurrent || generation == socketGeneration ||
                    !waiter.IsCompletedSuccessfully || service.ActiveSubscriptions != 0 ||
                    retired.Cursor != cursor || retired.Score != score || retired.Pulls != pulls ||
                    retired.Subscriptions != subscriptions + 1 || socketRetryAt >= 0)
                    throw new InvalidOperationException("Late reply escaped: " + scenario);
                passed("Recovery boundary " + scenario + " cancels the waiter and discards the held catch-up");
            };
        }

        internal async Task VerifyRecoveryLogoutAsync(Action<string> passed)
        {
            var previous = online;
            var service = socketServer;
            var release = await HoldRecoveryAsync(passed, "Logout");
            LogoutFromShowcaseGameServer();
            await WaitForBoundaryAsync(() => !AuthBusy && service.ActiveSubscriptions == 0, "logout");
            Boundary(AuthLogoutConfirmed && !AuthSignedIn && !AuthServerSessionActive &&
                online == null && !socketWanted && !SocketConnected && !previous.Scope.IsCurrent,
                passed, "Recovery boundary Logout revokes auth and retires the subscription");

            LoginToShowcaseGameServer();
            await WaitForBoundaryAsync(() => !AuthBusy && !Restoring, "new login");
            release();
            Boundary(LiveReady && online != previous && online.Cursor == 0 && online.Score == 0 &&
                online.Subscriptions == 1 && socketServer.ActiveSubscriptions == 1,
                passed, "Recovery boundary New login ignores the previous connection and starts at zero");
            RequestScore();
            await WaitForBoundaryAsync(() => online.Cursor == 1, "fresh push");
            Boundary(online.Score == 1 && online.Pushes == 1 && online.Replayed == 0 &&
                online.Subscriptions == 1 && socketServer.Revision == 1,
                passed, "Recovery boundary New login accepts exactly one fresh push");
        }

        internal async Task VerifyRecoveryShutdownAsync(Action<string> passed)
        {
            var root = runtime.RootContext.Token;
            var session = runtime.SessionContext.Token;
            var data = StartupData;
            var badge = SharedBadge;
            var service = socketServer;
            if (data == null || data.IsDisposed || badge == null || !badge.assetObject || badge.refCount <= 0)
                throw new InvalidOperationException("Shutdown requires live startup data and a shared badge");
            var release = await HoldRecoveryAsync(passed, "Shutdown");
            Shutdown();
            Shutdown();
            await WaitForBoundaryAsync(() => service.ActiveSubscriptions == 0, "shutdown");
            await Awaitable.NextFrameAsync();
            release();
            Boundary(disposed && !root.IsCurrent && !session.IsCurrent && data.IsDisposed &&
                !AuthSignedIn && online == null && !socketWanted && !SocketConnected &&
                badge.refCount == 0 && !badge.assetObject,
                passed, "Recovery boundary Repeated shutdown releases startup data and the last shared badge");
        }
    }
}
