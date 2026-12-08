using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        private TaskCompletionSource<(int generation, Action update)> heldSocketPush;

        private void QueueSocketPush(int generation, string text)
        {
            Action update = () =>
            {
                SocketPush = text;
                SocketPushCount++;
                Log("WebSocket 推送：" + text);
            };
            var held = text == "server push" ? Interlocked.Exchange(ref heldSocketPush, null) : null;
            if (held != null) held.TrySetResult((generation, update));
            else socketUpdates.Enqueue((generation, update));
        }

        internal IEnumerator VerifyWebSocket(List<string> checks)
        {
            try
            {
                OpenShowcaseSocket();
                yield return ShowcaseSmoke.Until(() => SocketConnected && SocketPushCount == 1, "WebSocket handshake");
                int first = SocketConnectionId;
                ShowcaseSmoke.Check(first > 0 && SocketPush == "connected",
                    "WebSocket handshake returns a session and initial push", checks);

                const string message = "你好，GGNetwork";
                SendShowcaseSocketEcho(message);
                yield return ShowcaseSmoke.Until(() => SocketEcho == message, "WebSocket Unicode response");
                ShowcaseSmoke.Check(SocketEcho == message, "WebSocket request echoes Unicode", checks);

                RequestShowcaseSocketPush();
                yield return ShowcaseSmoke.Until(() => SocketPush == "server push", "WebSocket server push");
                ShowcaseSmoke.Check(SocketPushCount == 2, "WebSocket notification receives server push", checks);

                DropShowcaseSocketFromServer();
                yield return ShowcaseSmoke.Until(() => SocketConnected && SocketPushCount == 3, "WebSocket reconnect");
                ShowcaseSmoke.Check(SocketDisconnects == 1 && SocketConnectionId > first && SocketPush == "connected",
                    "WebSocket peer close reconnects with a new session", checks);

                SendShowcaseSocketEcho("after reconnect");
                yield return ShowcaseSmoke.Until(() => SocketEcho == "after reconnect", "WebSocket response after reconnect");
                ShowcaseSmoke.Check(SocketEcho == "after reconnect", "WebSocket request succeeds after reconnect", checks);

                // Hold a real push at the worker-to-main-thread boundary until a new session is live.
                var held = new TaskCompletionSource<(int generation, Action update)>();
                Interlocked.Exchange(ref heldSocketPush, held);
                RequestShowcaseSocketPush();
                yield return ShowcaseSmoke.Until(() => held.Task.IsCompleted, "Hold previous WebSocket push");
                var stale = held.Task.Result;

                DropShowcaseSocketFromServer();
                yield return ShowcaseSmoke.Until(() => socketRetryAt >= 0f, "WebSocket retry wait");
                CloseShowcaseSocket();
                int cancelledGeneration = socketGeneration;
                yield return new WaitForSecondsRealtime(SocketRetryDelay + .25f);
                ShowcaseSmoke.Check(!SocketConnected && !socketWanted && socketRetryAt < 0f &&
                    socketGeneration == cancelledGeneration && SocketStatus == "已断开",
                    "WebSocket disconnect cancels a pending reconnect", checks);

                OpenShowcaseSocket();
                yield return ShowcaseSmoke.Until(() => SocketConnected && SocketPushCount == 1, "Fresh WebSocket session");
                int current = SocketConnectionId;
                // The second queued callback is a barrier that proves Update drained the stale callback first.
                bool drained = false;
                socketUpdates.Enqueue(stale);
                socketUpdates.Enqueue((socketGeneration, () => drained = true));
                yield return ShowcaseSmoke.Until(() => drained, "Dispatch previous WebSocket push");
                ShowcaseSmoke.Check(SocketConnected && SocketConnectionId == current &&
                    SocketPushCount == 1 && SocketPush == "connected",
                    "WebSocket ignores a late push from a previous session", checks);
            }
            finally
            {
                Interlocked.Exchange(ref heldSocketPush, null);
                CloseShowcaseSocket();
            }
        }
    }
}
