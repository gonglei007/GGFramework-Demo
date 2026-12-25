using System;
using System.Threading;
using System.Threading.Tasks;
using GGFramework.GGNetwork.Socket;
using GGFramework.GGUser.Auth;
using SimpleJson;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        private TaskCompletionSource<(int generation, Action update)> heldScore;

        private void QueueScorePush(int generation, JsonObject row)
        {
            Action apply = () => ReceiveScore(generation, row);
            var held = Interlocked.Exchange(ref heldScore, null);
            if (held != null) held.TrySetResult((generation, apply));
            else socketUpdates.Enqueue((generation, apply));
        }

        private static void CheckIsolation(bool ok, string title, Action<string> passed)
        {
            if (!ok) throw new InvalidOperationException(title);
            passed(title);
        }

        // Hold a real score push before dispatch. Each server's first connection can have
        // the same numeric ID, so isolation has to use the client's connection generation.
        private async Task<Func<Task>> CaptureRetryAsync(string title, Action<string> passed)
        {
            var old = online;
            var peer = socketServer;
            var service = AuthServer.Auth;
            int generation = socketGeneration, id = SocketConnectionId;
            int attempts = old.Connections, runs = old.Runs, requests = service.ProfileRequests;
            int unavailable = service.UnavailableReplies, pushes = old.Pushes, score = old.Score;
            var held = new TaskCompletionSource<(int generation, Action update)>();
            Interlocked.Exchange(ref heldScore, held);
            try
            {
                RequestScore();
                await WaitUntil(() => held.Task.IsCompleted, "hold a real score push");
            }
            finally { Interlocked.CompareExchange(ref heldScore, null, held); }
            var late = await held.Task;
            await EnterReconnectWaitAsync();
            CheckIsolation(late.generation == generation && old.WaitingToReconnect && Restoring &&
                old.Runs == runs + 1 && old.Recovery.Attempts == 1 && socketClient == null &&
                socketGeneration != generation && peer.ActiveSubscriptions == 0 &&
                service.UnavailableReplies == unavailable + 1 && service.ProfileRequests == requests + 1,
                title, passed);

            int delay = retryPolicy.DelayMilliseconds;
            return async () =>
            {
                // Inject delayed state notifications through the same queue as the socket worker.
                // Even an unloaded lobby must reject them if its queue is drained after teardown.
                int fresh = socketGeneration;
                QueueSocketState(generation, id, WsNetWorkState.CONNECTED);
                socketUpdates.Enqueue(late);
                QueueSocketState(generation, id, WsNetWorkState.DISCONNECTED);
                UpdateShowcaseSocket();
                await Task.Delay(delay + 150);
                if (old.Scope.IsCurrent || old.Recovery.IsRecovering || old.Recovery.Attempts != 1 ||
                    old.Connections != attempts || old.Pushes != pushes || old.Score != score ||
                    peer.ActiveSubscriptions != 0 || socketGeneration != fresh || socketRetryAt >= 0 ||
                    !socketUpdates.IsEmpty)
                    throw new InvalidOperationException("Retired connection crossed the retry deadline.");
            };
        }

        private async Task VerifyFreshSubscriptionAsync(string uid, string isolated, string live, Action<string> passed)
        {
            CheckIsolation(LiveReady && AuthSignedIn && authSession.UserId == uid && online.Auth == authSession &&
                online.Score == 0 && online.Cursor == 0 && online.Pushes == 0 && online.Runs == 1 &&
                online.Subscriptions == 1 && socketServer.ActiveSubscriptions == 1 &&
                socketServer.IsSubscribed(SocketConnectionId) && SocketDisconnects == 0, isolated, passed);
            RequestScore();
            await WaitUntil(() => online.Cursor == 1, "first push on replacement connection");
            CheckIsolation(online.Pushes == 1 && online.Score == 1 && socketServer.Revision == 1 &&
                socketServer.SubscriptionRequests == 1 && socketServer.PeakSubscriptions == 1, live, passed);
        }

        internal async Task VerifyRetryLogoutAsync(Action<string> passed)
        {
            string uid = authSession.UserId;
            int previous = AuthGeneration;
            var service = AuthServer.Auth;
            var deliverLate = await CaptureRetryAsync("Reconnect isolation Logout starts during the first retry delay after a real disconnect and profile 503", passed);
            int requests = service.ProfileRequests, logins = service.LoginRequests;
            LogoutFromShowcaseGameServer();
            await WaitUntil(() => !AuthBusy, "logout during retry");
            await Task.Delay(retryPolicy.DelayMilliseconds + 150);
            CheckIsolation(AuthLogoutConfirmed && !AuthSignedIn && !service.HasSession && !socketWanted &&
                !SocketConnected && online == null && service.ProfileRequests == requests &&
                service.LoginRequests == logins, "Reconnect isolation Logout revokes the session and cancels every pending retry", passed);
            await SignInAsync();
            if (AuthGeneration <= previous) throw new InvalidOperationException("Expected a fresh login.");
            await deliverLate();
            await VerifyFreshSubscriptionAsync(uid, "Reconnect isolation A new login ignores late connection states and the previous score push", "Reconnect isolation Explicit login retains one live subscription with a clean score", passed);
        }

        internal async Task<Func<Task>> PrepareRetryExitAsync(Action<string> passed)
        {
            var session = authSession;
            var service = AuthServer.Auth;
            var deliverLate = await CaptureRetryAsync("Reconnect isolation Lobby exit starts during the first retry delay after a real disconnect and profile 503", passed);
            int requests = service.ProfileRequests;
            return async () =>
            {
                await deliverLate();
                CheckIsolation(disposed && !socketWanted && !SocketConnected && online == null &&
                    socketClient == null && socketServer == null && service.ProfileRequests == requests &&
                    session.State == GameServerSessionState.SignedOut && session.UserId == null,
                    "Reconnect isolation Unloading the lobby cancels recovery and late callbacks cannot reopen the socket", passed);
            };
        }

        internal async Task VerifyRetrySwitchAsync(Action<string> passed)
        {
            var token = runtime.SessionContext.Token;
            var root = runtime.RootContext.Token;
            var session = authSession;
            var service = AuthServer.Auth;
            var room = await SwitchRoomAsync("训练场");
            var card = ActiveRoomCard;
            OpenInventory();
            ShowDetails();
            if (!WindowShowing || card.refCount != 1) throw new InvalidOperationException("Missing account A room");
            var deliverLate = await CaptureRetryAsync("Reconnect isolation Account replacement starts during the first retry delay after a real disconnect and profile 503", passed);
            int requests = service.ProfileRequests;
            await SwitchOnlineAccountAsync();
            await deliverLate();
            CheckIsolation(!token.IsCurrent && root.IsCurrent && runtime.SessionContext.IsCurrent &&
                session != authSession && session.UserId == null && !service.HasSession &&
                service.ProfileRequests == requests && StartupSession == null,
                "Reconnect isolation Account replacement retires the original session but keeps client services", passed);
            await VerifyFreshSubscriptionAsync(ShowcaseAuthFixture.OtherUid, "Reconnect isolation The new account ignores the old connection callbacks and score push", "Reconnect isolation Only the new account receives its first live score update", passed);
            await WaitForRoomExit(room);
            await UnityEngine.Awaitable.NextFrameAsync();
            CheckIsolation(card.refCount == 0 && !card.assetObject && roomCards.Count == 0 &&
                !WindowShowing && CurrentPage.Name == "Home" && authSession.UserId == ShowcaseAuthFixture.OtherUid,
                "Journey Account B enters home without the retired room or window", passed);
            await VerifyTrainingRoundsAsync(passed);
        }
    }
}
