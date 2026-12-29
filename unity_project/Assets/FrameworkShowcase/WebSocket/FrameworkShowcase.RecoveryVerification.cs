using System;
using System.Threading.Tasks;
using GGFramework.GGClient.Runtime;
using GGFramework.GGNetwork.Socket;
using UnityEngine;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        internal void VerifyOfflineResume(Action<string> passed)
        {
            OnApplicationPause(true);
            OnApplicationPause(false);
            if (runtime.State != ClientState.Running || online != null || socketWanted ||
                socketServer != null || authSession != null || AuthProfileReads != 0)
                throw new Exception("Offline resume activated an online service");
            passed("Online recovery skips authentication and sockets on offline resume");
        }

        private static async Task WaitUntil(Func<bool> done, string stage)
        {
            double deadline = Time.realtimeSinceStartupAsDouble + 15;
            while (!done())
            {
                if (Time.realtimeSinceStartupAsDouble > deadline)
                    throw new TimeoutException("Online recovery timed out: " + stage);
                await Awaitable.NextFrameAsync();
            }
        }

        // This check spans a rejected profile, refresh, replay and reconnect. Only actual
        // server milestones can extend it. Never extend a stalled frame or retry a request.
        private static bool RecoveryWithinBudget(double elapsed, double idle) => elapsed < 30 && idle < 15;

        private async Task VerifyMergedRecoveryAsync()
        {
            var server = AuthServer;
            int Progress() => server.Auth.ProfileRequests + server.Auth.AcceptedRefreshes;
            int initial = Progress(), progress = initial;
            double start = Time.realtimeSinceStartupAsDouble, last = start, changed = start, gap = 0;
            OnApplicationPause(false);
            while (true)
            {
                double now = Time.realtimeSinceStartupAsDouble;
                gap = Math.Max(gap, now - last);
                last = now;
                bool timely = RecoveryWithinBudget(now - start, now - changed);
                int current = Progress();
                if (!timely || !Restoring)
                {
                    server.TraceHttp($"merged-recovery elapsed={now - start:F3}s idle={now - changed:F3}s " +
                        $"gap={gap:F3}s progress={current - initial} timely={(timely ? 1 : 0)}");
                    if (!timely) throw new TimeoutException("Online recovery timed out: merged recovery");
                    return;
                }
                if (current > progress) { progress = current; changed = now; }
                await Awaitable.NextFrameAsync();
            }
        }

        internal async Task VerifyOnlineRecoveryAsync(Action<string> passed)
        {
            void Verify(bool condition, string title)
            {
                if (!condition) throw new Exception(title + " / " + online?.Stage + " / " + SocketStatus);
                passed(title);
            }

            SelectShowcaseTab(OnlineTab);
            var current = online;
            Verify(LiveReady && current.Auth == StartupSession && current.Subscriptions == 1 &&
                current.Pulls == 1 && current.Cursor == 0 && current.Connections == 1,
                "Online recovery subscribes on the handed-off session before reading changes");
            int first = SocketConnectionId;
            RequestScore();
            await WaitUntil(() => current.Cursor == 1, "first push");
            Verify(current.Score == 1 && current.Pushes == 1 && current.Replayed == 0,
                "Online recovery receives a live score push");

            OnApplicationPause(true);
            OnApplicationPause(false);
            await WaitUntil(() => !Restoring, "healthy resume");
            Verify(LiveReady && SocketConnectionId == first && current.Checks == 1 &&
                current.Subscriptions == 1 && current.Pulls == 2 && current.Score == 1,
                "Online recovery validates a healthy connection without resubscribing");

            int runs = current.Runs, joins = current.Joins, refreshes = AuthRefreshSuccesses;
            SimulateBackgroundLoss();
            await WaitUntil(() => socketServer.Revision == 3 &&
                socketClient.NetworkState != WsNetWorkState.CONNECTED && !socketUpdates.IsEmpty, "background disconnect");
            Verify(runtime.State == ClientState.Suspended && current.Runs == runs && current.Cursor == 1,
                "Online recovery defers a background disconnect while the server advances");
            AuthServer.Auth.ExpireAccess(false);
            await VerifyMergedRecoveryAsync();
            Verify(LiveReady && current.Runs == runs + 1 && current.Joins == joins + 1 &&
                current.Checks == 2 && AuthRefreshSuccesses == refreshes + 1 && current.Recovery.Attempts == 1,
                "Online recovery coalesces foreground and disconnect into one validated refresh");
            Verify(SocketConnectionId != first && current.Connections == 2 && current.Subscriptions == 2 &&
                current.Pulls == 3 && current.Cursor == 3 && current.Score == 6 && current.Replayed == 2,
                "Online recovery restores one subscription and replays two missed changes");

            await RecoverOnlineAsync("重复校验");
            RequestScore();
            await WaitUntil(() => current.Cursor == 4, "push after replay");
            Verify(current.Score == 7 && current.Replayed == 2 && current.Pushes == 2 && current.Subscriptions == 2,
                "Online recovery avoids duplicate credit and keeps the new subscription live");
            Verify(ReferenceEquals(current, online) && ReferenceEquals(current.Auth, StartupSession) &&
                CurrentPage.Name == "Home" && current.Cursor == 4 && socketServer.ActiveSubscriptions == 1 &&
                SharedBadge.HoldCount == 3 && AuthSignedIn, "Journey Resume keeps the same lobby and session at cursor four");
            DropShowcaseSocketFromServer();
            await WaitUntil(() => current.Connections == 3 && !Restoring, "foreground disconnect");
            Verify(LiveReady && current.Subscriptions == 3 && current.Cursor == 6 &&
                current.Score == 12 && current.Replayed == 4 && socketRetryAt < 0,
                "Online recovery routes a foreground disconnect through the same coordinator");

            DropWithBacklog();
            await WaitUntil(() => current.Connections == 4 && !Restoring, "snapshot");
            Verify(LiveReady && current.Cursor == 39 && current.Score == 45 &&
                current.Snapshots == 1 && current.Replayed == 4 && current.Subscriptions == 4,
                "Online recovery uses a snapshot when the cursor predates retained changes");

            AuthServer.Auth.ExpireAccess(true);
            await RecoverOnlineAsync("刷新被拒");
            Verify(AuthNeedsLogin && !socketWanted && !SocketConnected && online == null &&
                current.Connections == 4 && !current.Scope.IsCurrent,
                "Online recovery stops before reconnect when login is required");
            LoginToShowcaseGameServer();
            await WaitUntil(() => !AuthBusy && !Restoring, "login after refresh rejection");
            Verify(AuthSignedIn && LiveReady && !ReferenceEquals(current, online) &&
                online.Subscriptions == 1 && online.Cursor == 0 && online.Score == 0,
                "Online recovery reopens on a fresh subscription after signing in again");

            await VerifyRecoveryFaultsAsync(Verify, WaitUntil);
        }

        private async Task VerifyRecoveryFaultsAsync(Action<bool, string> verify, Func<Func<bool>, string, Task> wait)
        {
            var current = online;
            var service = AuthServer.Auth;
            var socket = socketServer;
            int logins = service.LoginRequests, payments = service.PaymentRequests;
            int accepted = AuthRefreshSuccesses, rejected = AuthRefreshFailures;
            int unauthorized = AuthUnauthorizedResponses, reads = service.ProfileRequests;
            int unavailable = service.UnavailableReplies, subscriptions = socket.SubscriptionRequests;
            int runs = current.Runs, joins = current.Joins;

            InjectRecoveryBurst();
            await wait(() => current.Runs > runs && !Restoring, "double disconnect");
            verify(LiveReady && socket.ForcedDrops == 2 && current.Runs == runs + 1 &&
                current.Joins == joins + 1 && current.Recovery.Attempts == 3 && socketRetryAt < 0,
                "Recovery faults Two forced drops share one recovery and one retry budget");
            verify(AuthUnauthorizedResponses == unauthorized + 2 && AuthRefreshSuccesses == accepted + 1 &&
                AuthRefreshFailures == rejected && service.UnavailableReplies == unavailable + 1 &&
                service.ProfileRequests == reads + 6 && service.LoginRequests == logins,
                "Recovery faults Concurrent profile 401s share one refresh and only the failed read retries on 503");
            verify(socket.SubscriptionRequests == subscriptions + 2 && socket.ActiveSubscriptions == 1 &&
                socket.PeakSubscriptions == 1 &&
                socket.IsSubscribed(SocketConnectionId) && current.Cursor == 4 && current.Score == 10 &&
                current.Replayed == 4 && current.Snapshots == 0,
                "Recovery faults Only the final connection has a subscription and both gaps are replayed once");
            RequestScore();
            await wait(() => current.Cursor == 5, "push after two losses");
            verify(current.Score == 11 && current.Pushes == 1 && socket.Revision == 5,
                "Recovery faults One live push follows the interrupted catch-up without duplicate credit");

            int connections = current.Connections;
            int limit = retryPolicy.MaxRetries + 1;
            unavailable = service.UnavailableReplies;
            reads = service.ProfileRequests;
            await ExhaustRecoveryAsync();
            await wait(() => socket.ActiveSubscriptions == 0, "unsubscribe after exhaustion");
            await Task.Delay(retryPolicy.DelayMilliseconds + 100, current.Scope.Cancellation);
            verify(!Restoring && !SocketConnected && socketRetryAt < 0 && AuthSignedIn &&
                current.Recovery.Attempts == limit && current.Connections == connections &&
                service.ProfileRequests == reads + limit && service.UnavailableReplies == unavailable + limit,
                "Recovery faults Continuous 503 stops at the configured limit without reconnect or background retry");
            await RecoverOnlineAsync("手动校验");
            verify(LiveReady && current.Recovery.Attempts == 1 && current.Connections == connections + 1 &&
                socket.ActiveSubscriptions == 1 && socket.IsSubscribed(SocketConnectionId) &&
                current.Cursor == 5 && current.Score == 11,
                "Recovery faults Manual recovery starts a fresh budget and restores one subscription");

            int beforePayment = service.ProfileRequests;
            int beforeRecovery = current.Runs;
            foreach (int status in new[] { 401, 503 })
            {
                int received = await ProbePaymentAsync(status);
                payments++;
                if (service.PaymentRequests != payments || received != status)
                    throw new Exception("Unexpected mock payment delivery: " + status);
            }
            verify(AuthRefreshSuccesses == accepted + 1 && AuthRefreshFailures == rejected &&
                service.LoginRequests == logins && service.ProfileRequests == beforePayment &&
                current.Runs == beforeRecovery && current.Score == 11 && current.Cursor == 5 &&
                socket.ActiveSubscriptions == 1 && LiveReady,
                "Recovery faults Payment 401 and 503 each reach the server once without refresh or replay");

            unauthorized = AuthUnauthorizedResponses;
            reads = service.ProfileRequests;
            connections = current.Connections;
            await RejectRecoveryRefreshAsync();
            await wait(() => socket.ActiveSubscriptions == 0, "unsubscribe after rejection");
            verify(AuthNeedsLogin && !AuthServerSessionActive && online == null && !socketWanted &&
                !current.Scope.IsCurrent && current.Connections == connections && current.Recovery.Attempts == 1 &&
                AuthRefreshFailures == rejected + 1 && AuthUnauthorizedResponses == unauthorized + 2 &&
                service.ProfileRequests == reads + 2 && service.LoginRequests == logins,
                "Recovery faults Concurrent 401s with a rejected refresh retire the connection and require login");

            foreach (int status in new[] { 401, 503 })
            {
                service.FailNextLogin(status);
                LoginToShowcaseGameServer();
                await wait(() => !AuthBusy, "single login attempt");
                logins++;
                if (!AuthNeedsLogin || online != null || service.LoginRequests != logins)
                    throw new Exception("Unexpected login replay: " + status);
            }
            verify(!AuthServerSessionActive && !SocketConnected && AuthRefreshSuccesses == accepted + 1 &&
                AuthRefreshFailures == rejected + 1 && service.PaymentRequests == payments,
                "Recovery faults Login 401 and 503 each reach the server once without automatic replay");
            LoginToShowcaseGameServer();
            await wait(() => !AuthBusy && !Restoring, "manual sign-in");
            verify(LiveReady && service.LoginRequests == logins + 1 && service.PaymentRequests == payments &&
                socketServer.ActiveSubscriptions == 1 && socketServer.SubscriptionRequests == 1 &&
                online.Cursor == 0 && online.Score == 0,
                "Recovery faults Only explicit sign-in resumes recovery with one fresh subscription");
        }
    }
}
