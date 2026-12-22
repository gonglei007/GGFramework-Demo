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

        internal async Task VerifyOnlineRecoveryAsync(Action<string> passed)
        {
            static async Task WaitUntil(Func<bool> done, string stage)
            {
                double deadline = Time.realtimeSinceStartupAsDouble + 15;
                while (!done())
                {
                    if (Time.realtimeSinceStartupAsDouble > deadline)
                        throw new TimeoutException("Online recovery timed out: " + stage);
                    await Awaitable.NextFrameAsync();
                }
            }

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
            OnApplicationPause(false);
            await WaitUntil(() => !Restoring, "merged recovery");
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
        }
    }
}
