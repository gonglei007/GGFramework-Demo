using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GGFramework.GGNetwork.Socket;
using SimpleJson;

namespace GGFramework.Demo
{
    // A loopback-only fixture for GGNetwork's binary Pomelo transport.
    internal sealed class ShowcaseWebSocketServer : IDisposable
    {
        private readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource shutdown = new CancellationTokenSource();
        private readonly HashSet<TcpClient> peers = new HashSet<TcpClient>();
        private readonly object peerLock = new object();
        private int connectionId;
        public string Address { get; }

        public ShowcaseWebSocketServer()
        {
            listener.Start();
            Address = $"ws://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/showcase";
            _ = Accept(shutdown.Token);
        }

        private async Task Accept(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                TcpClient peer;
                try { peer = await listener.AcceptTcpClientAsync().ConfigureAwait(false); }
                catch (SocketException) { break; }
                catch (ObjectDisposedException) { break; }
                lock (peerLock)
                {
                    if (token.IsCancellationRequested) { peer.Dispose(); break; }
                    peers.Add(peer);
                }
                _ = Serve(peer, token);
            }
        }

        private async Task Serve(TcpClient peer, CancellationToken token)
        {
            try
            {
                using (var stream = peer.GetStream())
                {
                    using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
                    {
                        timeout.CancelAfter(TimeSpan.FromSeconds(5));
                        await Upgrade(stream, timeout.Token).ConfigureAwait(false);
                    }
                    int id = Interlocked.Increment(ref connectionId);
                    using var ws = System.Net.WebSockets.WebSocket.CreateFromStream(stream, true, null, TimeSpan.FromSeconds(15));
                    try { await RunProtocol(ws, id, token).ConfigureAwait(false); }
                    finally { Unsubscribe(id); }
                }
            }
            catch (Exception error) when (error is IOException || error is WebSocketException ||
                error is OperationCanceledException || error is ObjectDisposedException || error is SocketException)
            {
                // Closing the demo or dropping a peer terminates its pending reads.
            }
            finally
            {
                lock (peerLock) peers.Remove(peer);
                peer.Dispose();
            }
        }

        private static async Task Upgrade(NetworkStream stream, CancellationToken token)
        {
            var header = new StringBuilder();
            var one = new byte[1];
            int end = 0;
            while (header.Length < 8192 && end < 4)
            {
                if (await stream.ReadAsync(one, 0, 1, token).ConfigureAwait(false) == 0) throw new EndOfStreamException();
                char c = (char)one[0];
                header.Append(c);
                end = c == "\r\n\r\n"[end] ? end + 1 : c == '\r' ? 1 : 0;
            }
            var lines = header.ToString().Split(new[] { "\r\n" }, StringSplitOptions.None);
            if (end != 4 || lines[0] != "GET /showcase HTTP/1.1") throw new InvalidDataException("Invalid showcase upgrade.");
            string key = null;
            foreach (string line in lines)
                if (line.StartsWith("Sec-WebSocket-Key:", StringComparison.OrdinalIgnoreCase))
                    key = line.Substring("Sec-WebSocket-Key:".Length).Trim();
            if (string.IsNullOrEmpty(key)) throw new InvalidDataException("WebSocket key missing.");
            using (var sha = SHA1.Create())
            {
                string accept = Convert.ToBase64String(sha.ComputeHash(Encoding.ASCII.GetBytes(
                    key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
                var response = Encoding.ASCII.GetBytes("HTTP/1.1 101 Switching Protocols\r\n" +
                    "Connection: Upgrade\r\nUpgrade: websocket\r\nSec-WebSocket-Accept: " + accept + "\r\n\r\n");
                await stream.WriteAsync(response, 0, response.Length, token).ConfigureAwait(false);
            }
        }

        // Each demo server belongs to one account. A subscription belongs to one transport connection.
        private readonly object scoreLock = new();
        private readonly Queue<JsonObject> history = new();
        private int revision, score;
        private readonly HashSet<int> subscribers = new();
        private int subscriptionRequests, forcedDrops, peakSubscriptions;
        private bool interruptCatchUp;
        internal int SubscriptionRequests { get { lock (scoreLock) return subscriptionRequests; } }
        internal int ActiveSubscriptions { get { lock (scoreLock) return subscribers.Count; } }
        internal int PeakSubscriptions { get { lock (scoreLock) return peakSubscriptions; } }
        internal void CancelPendingDrop() { lock (scoreLock) interruptCatchUp = false; }
        internal int ForcedDrops { get { lock (scoreLock) return forcedDrops; } }
        internal bool IsSubscribed(int id) { lock (scoreLock) return subscribers.Contains(id); }

        private void Unsubscribe(int id) { lock (scoreLock) subscribers.Remove(id); }

        private bool InjectDrop(string route)
        {
            lock (scoreLock)
            {
                if (route == "score.dropTwice") interruptCatchUp = true;
                else if (route == "score.changes" && interruptCatchUp) interruptCatchUp = false;
                else return false;
                forcedDrops++;
                return true;
            }
        }

        internal int Revision { get { lock (scoreLock) return revision; } }

        private JsonObject Award(int points)
        {
            lock (scoreLock)
            {
                score += points;
                var item = new JsonObject { ["seq"] = ++revision, ["points"] = points };
                history.Enqueue(item);
                if (history.Count > 32) history.Dequeue();
                return item;
            }
        }

        private JsonObject Changes(int after)
        {
            lock (scoreLock)
            {
                var rows = new JsonArray();
                bool snapshot = after < revision - history.Count || after > revision;
                if (!snapshot)
                    foreach (var item in history)
                        if ((int)item["seq"] > after) rows.Add(item);
                return new JsonObject { ["seq"] = revision, ["total"] = score,
                    ["snapshot"] = snapshot, ["changes"] = rows };
            }
        }

        private async Task RunProtocol(System.Net.WebSockets.WebSocket ws, int id, CancellationToken token)
        {
            var hello = await Receive(ws, token).ConfigureAwait(false);
            if (hello == null || hello.type != PackageType.PKG_HANDSHAKE) return;
            await Send(ws, PackageType.PKG_HANDSHAKE, Json(new JsonObject
            {
                ["code"] = 200, ["sys"] = new JsonObject { ["heartbeat"] = 1000 },
                ["user"] = new JsonObject { ["connection"] = id }
            }), token).ConfigureAwait(false);
            var ack = await Receive(ws, token).ConfigureAwait(false);
            if (ack == null || ack.type != PackageType.PKG_HANDSHAKE_ACK) return;
            await Push(ws, "connected", id, token).ConfigureAwait(false);

            bool subscribed = false;
            while (ws.State == WebSocketState.Open)
            {
                var packet = await Receive(ws, token).ConfigureAwait(false);
                if (packet == null) return;
                if (packet.type == PackageType.PKG_HEARTBEAT)
                {
                    await Send(ws, PackageType.PKG_HEARTBEAT, null, token).ConfigureAwait(false);
                    continue;
                }
                if (packet.type != PackageType.PKG_DATA) continue;
                var (route, requestId, data) = DecodeRequest(packet.body);
                // The second physical disconnect happens after re-subscription but before the
                // first delta reply. The same client recovery must handle both failures.
                if (route == "demo.drop" || route == "score.backlog" || (subscribed && InjectDrop(route)))
                {
                    if (subscribed)
                    {
                        // Nothing is pushed on the lost connection. Only a later catch-up can see these.
                        if (route == "score.backlog")
                        {
                            for (int i = 0; i < 33; ++i) Award(1);
                        }
                        else
                        {
                            Award(2);
                            Award(3);
                        }
                    }
                    Unsubscribe(id);
                    await ws.CloseOutputAsync(WebSocketCloseStatus.EndpointUnavailable, "showcase disconnect", token).ConfigureAwait(false);
                    return;
                }
                if (route == "demo.push") await Push(ws, "server push", id, token).ConfigureAwait(false);
                if (route == "score.award" && subscribed)
                    await PushPayload(ws, "score.changed", Award(1), token).ConfigureAwait(false);
                if (requestId == 0) continue;
                JsonObject result;
                if (route == "score.subscribe")
                {
                    lock (scoreLock)
                    {
                        subscriptionRequests++;
                        subscribers.Add(id);
                        peakSubscriptions = Math.Max(peakSubscriptions, subscribers.Count);
                    }
                    subscribed = true;
                    result = new JsonObject { ["connection"] = id, ["topic"] = "score" };
                }
                else if (route == "score.changes" && subscribed && data.TryGetValue("after", out var cursor) &&
                    int.TryParse(cursor?.ToString(), out var after) && after >= 0)
                    result = Changes(after);
                else if (route == "demo.echo")
                    result = new JsonObject { ["text"] = data.TryGetValue("text", out var message) ? message : "", ["connection"] = id };
                else continue;
                var reply = Json(result);
                var body = new List<byte> { (byte)((int)MessageType.MSG_RESPONSE << 1) };
                body.AddRange(WsEncoder.EncodeUInt32(requestId));
                body.AddRange(reply);
                await Send(ws, PackageType.PKG_DATA, body.ToArray(), token).ConfigureAwait(false);
            }
        }

        private static (string route, uint id, JsonObject data) DecodeRequest(byte[] body)
        {
            if (body.Length < 2) throw new InvalidDataException("Missing Pomelo message header.");
            // The demo handshake never enables route compression.
            if ((body[0] & 1) != 0) throw new InvalidDataException("Compressed routes are disabled.");
            var type = (MessageType)(body[0] >> 1);
            int i = 1;
            uint id = 0;
            if (type == MessageType.MSG_REQUEST)
            {
                int shift = 0;
                while (true)
                {
                    if (i >= body.Length || shift > 28) throw new InvalidDataException("Invalid request id.");
                    byte next = body[i++];
                    id |= (uint)(next & 127) << shift;
                    if ((next & 128) == 0) break;
                    shift += 7;
                }
            }
            else if (type != MessageType.MSG_NOTIFY) throw new InvalidDataException("Unexpected message type.");
            if (i >= body.Length) throw new InvalidDataException("Missing route.");
            int length = body[i++];
            if (length > body.Length - i) throw new InvalidDataException("Invalid route length.");
            string route = Encoding.UTF8.GetString(body, i, length);
            i += length;
            var data = SimpleJson.SimpleJson.DeserializeObject(Encoding.UTF8.GetString(body, i, body.Length - i)) as JsonObject;
            return (route, id, data ?? new JsonObject());
        }

        private static async Task<Package> Receive(System.Net.WebSockets.WebSocket ws, CancellationToken token)
        {
            var buffer = new byte[4096];
            using (var stream = new MemoryStream())
            {
                while (true)
                {
                    var part = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), token).ConfigureAwait(false);
                    if (part.MessageType == WebSocketMessageType.Close) return null;
                    if (part.MessageType != WebSocketMessageType.Binary || stream.Length + part.Count > 16384)
                        throw new InvalidDataException("Unexpected WebSocket payload.");
                    stream.Write(buffer, 0, part.Count);
                    if (part.EndOfMessage) break;
                }
                var bytes = stream.ToArray();
                if (bytes.Length < 4 || ((bytes[1] << 16) | (bytes[2] << 8) | bytes[3]) != bytes.Length - 4)
                    throw new InvalidDataException("Invalid Pomelo packet size.");
                return PackageProtocol.Decode(bytes);
            }
        }

        private static Task Push(System.Net.WebSockets.WebSocket ws, string message, int id, CancellationToken token) =>
            PushPayload(ws, "demo.event", new JsonObject { ["text"] = message, ["connection"] = id }, token);

        private static Task PushPayload(System.Net.WebSockets.WebSocket ws, string topic, JsonObject data, CancellationToken token)
        {
            var route = Encoding.UTF8.GetBytes(topic);
            var body = new List<byte> { (byte)((int)MessageType.MSG_PUSH << 1), (byte)route.Length };
            body.AddRange(route);
            body.AddRange(Json(data));
            return Send(ws, PackageType.PKG_DATA, body.ToArray(), token);
        }

        private static Task Send(System.Net.WebSockets.WebSocket ws, PackageType type, byte[] body, CancellationToken token) =>
            ws.SendAsync(new ArraySegment<byte>(PackageProtocol.Encode(type, body)), WebSocketMessageType.Binary, true, token);

        private static byte[] Json(JsonObject data) => Encoding.UTF8.GetBytes(data.ToString());

        public void Dispose()
        {
            shutdown.Cancel();
            listener.Stop();
            lock (peerLock)
                foreach (var peer in peers) peer.Dispose();
            shutdown.Dispose();
        }
    }
}
