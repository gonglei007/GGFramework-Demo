using System;
using System.Collections.Concurrent;
using System.Threading.Tasks;
using GGFramework.GGNetwork.Socket;
using SimpleJson;
using UnityEngine;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        private float SocketRetryDelay => retryPolicy.DelayMilliseconds / 1000f;
        private readonly ConcurrentQueue<(int generation, Action update)> socketUpdates =
            new ConcurrentQueue<(int generation, Action update)>();
        private ShowcaseWebSocketServer socketServer;
        private WebSocketPomeloClient socketClient;
        private int socketGeneration;
        private int socketRetries;
        private float socketRetryAt = -1f;
        private float socketConnectDeadline = -1f;
        private bool socketWanted;
        private string socketMessage = "你好，GGNetwork";
        private bool echoPending;

        public bool SocketConnected { get; private set; }
        public int SocketConnectionId { get; private set; }
        public int SocketDisconnects { get; private set; }
        public int SocketPushCount { get; private set; }
        public string SocketEcho { get; private set; } = "";
        public string SocketPush { get; private set; } = "";
        public string SocketStatus { get; private set; } = "未连接";

        public void OpenShowcaseSocket()
        {
            if (socketWanted || disposed || changingAccount || AuthBusy) return;
            if (OnlineEnabled)
            {
                _ = BeginOnlineAsync(false);
                return;
            }
            try
            {
                socketServer = new ShowcaseWebSocketServer();
                socketWanted = true;
                socketRetries = 0;
                SocketDisconnects = SocketPushCount = SocketConnectionId = 0;
                SocketEcho = SocketPush = "";
                StartSocketAttempt(false);
            }
            catch (Exception error)
            {
                CloseShowcaseSocket();
                SocketStatus = "无法启动本地 WebSocket：" + error.Message;
                Log(SocketStatus);
            }
        }

        private void StartSocketAttempt(bool retry)
        {
            InvalidateSocketAttempt();
            int generation = socketGeneration;
            int connection = 0;
            var client = new WebSocketPomeloClient();
            socketClient = client;
            socketConnectDeadline = Time.realtimeSinceStartup + 10f;
            SocketStatus = retry ? $"第 {socketRetries} 次重连中…" : "正在连接并握手…";
            client.OnNetWorkStateChanged += state => QueueSocketState(generation, connection, state);
            client.On("score.changed", row => QueueScorePush(generation, row));
            client.On("demo.event", data =>
            {
                string text = data.TryGetValue("text", out var value) ? value?.ToString() : "";
                QueueSocketPush(generation, text);
            });
            client.Connect(socketServer.Address, null, handshake =>
            {
                if (handshake.TryGetValue("connection", out var id)) connection = Convert.ToInt32(id);
            });
        }

        private void QueueSocketState(int generation, int connection, WsNetWorkState state) =>
            socketUpdates.Enqueue((generation, () =>
            {
                if (state == WsNetWorkState.CONNECTED)
                {
                    SocketConnected = true;
                    SocketConnectionId = connection;
                    socketRetries = 0;
                    socketConnectDeadline = -1f;
                    SocketStatus = $"已连接 · 会话 #{SocketConnectionId}";
                    Log(SocketStatus);
                }
                else if (state == WsNetWorkState.DISCONNECTED || state == WsNetWorkState.ERROR || state == WsNetWorkState.TIMEOUT)
                    ScheduleSocketRetry();
            }));

        public void SendShowcaseSocketEcho(string text)
        {
            if (!SocketConnected || echoPending || string.IsNullOrEmpty(text)) return;
            echoPending = true;
            SocketEcho = "";
            _ = EchoAsync(socketClient, text, socketGeneration);
        }

        private async Task EchoAsync(WebSocketPomeloClient client, string text, int generation)
        {
            string echo = "", status;
            try
            {
                var data = await client.RequestAsync("demo.echo", new JsonObject { ["text"] = text }, 5000);
                echo = data.TryGetValue("text", out var value) ? value?.ToString() : "";
                status = "WebSocket 回显：" + echo;
            }
            catch (TimeoutException) { status = "WebSocket 回显超时，可重新发送。"; }
            catch (OperationCanceledException) { status = "WebSocket 回显取消。"; }
            catch (Exception error) { status = "WebSocket 回显失败：" + error.Message; }
            socketUpdates.Enqueue((generation, () =>
            {
                echoPending = false;
                SocketEcho = echo;
                Log(status);
            }));
        }

        public void RequestShowcaseSocketPush()
        {
            if (SocketConnected) socketClient.Notify("demo.push", new JsonObject());
        }

        public void DropShowcaseSocketFromServer()
        {
            if (SocketConnected) socketClient.Notify("demo.drop", new JsonObject());
        }

        public void CloseShowcaseSocket()
        {
            var cleanup = new ShowcaseCleanup();
            CloseSocket(cleanup);
            cleanup.ThrowIfFailed();
        }

        private void CloseSocket(ShowcaseCleanup cleanup)
        {
            socketWanted = false;
            var previous = online;
            online = null;
            if (previous != null) previous.WaitingToReconnect = false;
            cleanup.Run("Online recovery", () => previous?.Scope.Dispose());
            cleanup.Run("Socket client", InvalidateSocketAttempt);
            cleanup.Run("Socket server", () => socketServer?.Dispose());
            socketServer = null;
            SocketStatus = "已断开";
        }

        private void InvalidateSocketAttempt()
        {
            socketGeneration++;
            var client = socketClient;
            socketClient = null;
            SocketConnected = false;
            socketRetryAt = socketConnectDeadline = -1f;
            echoPending = false;
            client?.Dispose();
        }

        private void ScheduleSocketRetry()
        {
            if (!socketWanted || socketRetryAt >= 0f) return;
            if (SocketConnected) SocketDisconnects++;
            InvalidateSocketAttempt();
            if (online != null)
            {
                SocketStatus = "连接中断，等待联机恢复";
                _ = RecoverOnlineAsync("连接中断");
                return;
            }
            if (!retryPolicy.CanRetry(socketRetries))
            {
                CloseShowcaseSocket();
                SocketStatus = "达到重连上限，请重新连接。";
                Log(SocketStatus);
                return;
            }
            socketRetryAt = Time.realtimeSinceStartup + SocketRetryDelay;
            SocketStatus = "连接中断，等待自动重连…";
            Log(SocketStatus);
        }

        private void UpdateShowcaseSocket()
        {
            while (socketUpdates.TryDequeue(out var item))
                if (!disposed && !changingAccount && socketWanted && item.generation == socketGeneration &&
                    (online == null || online.Scope.IsCurrent)) item.update();
            if (disposed || changingAccount || !socketWanted) return;
            float now = Time.realtimeSinceStartup;
            if (socketConnectDeadline >= 0f && now >= socketConnectDeadline) ScheduleSocketRetry();
            if (socketRetryAt >= 0f && now >= socketRetryAt)
            {
                socketRetries++;
                StartSocketAttempt(true);
            }
        }

        private void DrawWebSocketExperience()
        {
            GUILayout.Space(18);
            Heading("GGNetwork · WebSocket 长连接", "连接本地服务后发送消息或请求推送。让服务端断开连接，观察自动重连和新会话编号。");
            GUILayout.Label(SocketStatus + (socketServer == null ? "" : "\n" + socketServer.Address), textStyle);
            GUILayout.BeginHorizontal();
            Button("连接本地 WebSocket", OpenShowcaseSocket, !socketWanted && (!OnlineEnabled || AuthSignedIn));
            Button("主动断开", CloseShowcaseSocket, socketWanted);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Button("模拟服务端断线", DropShowcaseSocketFromServer, SocketConnected);
#endif
            GUILayout.EndHorizontal();
            socketMessage = GUILayout.TextField(socketMessage, 120);
            GUILayout.BeginHorizontal();
            Button("发送并接收回显", () => SendShowcaseSocketEcho(socketMessage), SocketConnected && !echoPending);
            Button("请求服务端推送", RequestShowcaseSocketPush, SocketConnected);
            GUILayout.EndHorizontal();
            GUILayout.Label($"回显：{SocketEcho}\n最近推送：{SocketPush}（共 {SocketPushCount} 条）", smallStyle);
        }
    }
}
