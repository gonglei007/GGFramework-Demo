using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace GGFramework.Demo
{
    // A real HTTP fixture, bound only to loopback and an OS-assigned free port.
    // No HttpListener URL reservations, Python installation or public server required.
    public sealed partial class ShowcaseServer : IDisposable
    {
        private readonly TcpListener listener;
        private readonly Thread worker;
        private readonly Dictionary<string, string> releaseFiles = new Dictionary<string, string>(StringComparer.Ordinal);
        private volatile bool stopped;
        private int unavailableRequests;
        internal int UnavailableRequests => Volatile.Read(ref unavailableRequests);
        internal ShowcaseAuthFixture Auth { get; } = new ShowcaseAuthFixture();
        public string Address { get; private set; }

        public ShowcaseServer(string bundleDirectory)
        {
            string releases = Path.Combine(bundleDirectory, "Releases");
            if (Directory.Exists(releases))
                foreach (string file in Directory.GetFiles(releases, "*", SearchOption.AllDirectories))
                    releaseFiles.Add("/hot-update/releases/" + file.Substring(releases.Length + 1).Replace('\\', '/'), file);
            foreach (string version in new[] { "v1", "v2", "v3" })
                foreach (string name in new[] { "manifest", "bundle", "checksums" })
                    releaseFiles.Add("/hot-update/" + version + "/" + name,
                        ShowcaseHotUpdateFixture.ResolveFile(bundleDirectory, version, name));
            listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            port = ((IPEndPoint)listener.LocalEndpoint).Port;
            Address = "http://127.0.0.1:" + port + "/";
            worker = new Thread(Serve) { IsBackground = true, Name = "Showcase HTTP" };
            worker.Start();
        }

        // A single monotonic millisecond clock per server; never log headers, bodies or URLs.
        internal const int HttpTimeoutSeconds = 10;
        private readonly int port;
        private readonly System.Diagnostics.Stopwatch httpClock = System.Diagnostics.Stopwatch.StartNew();
        internal long HttpTime => httpClock.ElapsedMilliseconds;
        internal void TraceHttp(string fields) => UnityEngine.Debug.LogFormat(UnityEngine.LogType.Log,
            UnityEngine.LogOption.NoStacktrace, null, "[LoopbackHttp] port={0} {1}",
            port, fields);

        // Only the single listener thread owns these counters. A missing first byte
        // and a delayed worker are different failure modes on a busy build host.
        private long firstByte, maxPollMs;
        internal volatile bool TraceRecovery;

        private void Serve()
        {
            while (!stopped)
            {
                long accept = -1, line = -1, headers = -1, bodyRead = -1, write = -1, sent = -1;
                int id = 0;
                bool expectContinue = false, login = false;
                string failure = null, recovery = null;
                try
                {
                    using (var client = listener.AcceptTcpClient())
                    {
                        accept = HttpTime;
                        firstByte = -1;
                        maxPollMs = 0;
                        client.ReceiveTimeout = 1500;
                        client.SendTimeout = 1500;
                        using (var stream = client.GetStream())
                        {
                            string first = ReadHeaderLine(stream, client.Client, accept);
                            line = HttpTime;
                            string[] request = first.Split(' ');
                            bool legacyHttp = request.Length >= 2 &&
                                request[1].StartsWith("/legacy-http-check/", StringComparison.Ordinal);
                            var legacyHeaders = legacyHttp
                                ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) : null;
                            string header;
                            int length = 0;
                            string authorization = null;
                            string requestedHost = null;
                            int headerCount = 0;
                            while ((header = ReadHeaderLine(stream, client.Client, accept)).Length > 0)
                            {
                                if (++headerCount > 64) throw new IOException("Too many fixture headers.");
                                if (legacyHeaders != null)
                                {
                                    int separator = header.IndexOf(':');
                                    if (separator > 0)
                                        legacyHeaders[header.Substring(0, separator)] = header.Substring(separator + 1).Trim();
                                }
                                if (header.StartsWith("X-Showcase-Attempt:", StringComparison.OrdinalIgnoreCase))
                                    int.TryParse(header.Substring("X-Showcase-Attempt:".Length).Trim(), out id);
                                else if (header.StartsWith("Expect:", StringComparison.OrdinalIgnoreCase))
                                    expectContinue = header.Substring(7).Trim().Equals("100-continue", StringComparison.OrdinalIgnoreCase);
                                else if (header.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                                {
                                    if (!int.TryParse(header.Substring(15).Trim(), out length) || length < 0 || length > 65536)
                                        throw new IOException("Invalid fixture request size.");
                                }
                                else if (header.StartsWith("Authorization:", StringComparison.OrdinalIgnoreCase))
                                    authorization = header.Substring("Authorization:".Length).Trim();
                                else if (header.StartsWith("Host:", StringComparison.OrdinalIgnoreCase))
                                    requestedHost = header.Substring("Host:".Length).Trim();
                            }
                            headers = HttpTime;
                            var payload = new byte[length];
                            for (int offset = 0; offset < length;)
                            {
                                WaitForInput(client.Client, accept);
                                int read = stream.Read(payload, offset, length - offset);
                                if (read == 0) throw new EndOfStreamException();
                                offset += read;
                            }
                            bodyRead = HttpTime;
                            if (request.Length >= 2 && request[0] == "GET" && request[1].StartsWith("/httpdns-check/", StringComparison.Ordinal))
                            {
                                SendDnsFixture(stream, request[1], requestedHost);
                                continue;
                            }
                            if (legacyHttp)
                            {
                                SendLegacyHttpFixture(stream, request[0], request[1], legacyHeaders, payload);
                                continue;
                            }
                            if (request.Length >= 2 && request[0] == "POST" && request[1].StartsWith("/ggaccount/", StringComparison.Ordinal))
                            {
                                login = request[1] == ShowcaseAuthFixture.Login;
                                if (TraceRecovery && request[1] == ShowcaseAuthFixture.Profile) recovery = "profile";
                                if (TraceRecovery && request[1] == ShowcaseAuthFixture.Refresh) recovery = "refresh";
                                var decoded = ReadJsonObject(Encoding.UTF8.GetString(payload));
                                var (status, response) = Auth.Post(request[1], authorization, decoded);
                                write = HttpTime;
                                var bytes = Encoding.UTF8.GetBytes(response.ToString(Formatting.None));
                                if (login)
                                {
                                    // Submit a small login reply in one write, within the
                                    // remaining transport budget, without replaying Auth.Post.
                                    long left = accept + HttpTimeoutSeconds * 1000L - HttpTime;
                                    if (left <= 0) throw new SocketException((int)SocketError.TimedOut);
                                    client.SendTimeout = (int)left;
                                    var headersBytes = ResponseHeaders(status, "application/json; charset=utf-8", bytes.Length);
                                    var packet = new byte[headersBytes.Length + bytes.Length];
                                    headersBytes.CopyTo(packet, 0);
                                    bytes.CopyTo(packet, headersBytes.Length);
                                    stream.Write(packet, 0, packet.Length);
                                }
                                else WriteResponse(stream, status, "application/json; charset=utf-8", bytes);
                                sent = HttpTime;
                                continue;
                            }
                            if (request.Length >= 2 && request[1].StartsWith("/hot-update/", StringComparison.Ordinal))
                            {
                                if (request[0] == "POST" && request[1] == "/hot-update/releases/table/v1.json")
                                {
                                    var query = ReadJsonObject(Encoding.UTF8.GetString(payload));
                                    if ((string)query?["group"] == "table" && (string)query?["version"] == "1.2.3" &&
                                        (string)query?["channel"] == "demo") request[0] = "GET";
                                }
                                SendReleaseFile(stream, request[0], request[1]);
                                continue;
                            }
                            if (request.Length >= 2 && request[0] == "GET" && request[1].StartsWith("/download-check/", StringComparison.Ordinal))
                            {
                                SendDownloadFixture(stream, request[1]);
                                continue;
                            }
                            if (request.Length >= 2 && request[0] == "GET" && request[1].StartsWith("/legacy-package-check/", StringComparison.Ordinal))
                            {
                                SendLegacyPackageFixture(stream, request[1]);
                                continue;
                            }
                            bool error = first.Contains("/unavailable");
                            if (error) Interlocked.Increment(ref unavailableRequests);
                            bool business = first.Contains("/business-error");
                            string body = error ? "{\"code\":503,\"msg\":\"Fixture unavailable; cancel or retry\"}"
                                : business ? "{\"code\":409,\"msg\":\"Demo inventory is full\"}"
                                : "{\"code\":200,\"msg\":\"Loopback request succeeded\",\"coins\":128}";
                            write = HttpTime;
                            WriteResponse(stream, error ? "503 Service Unavailable" : "200 OK",
                                "application/json; charset=utf-8", Encoding.UTF8.GetBytes(body));
                            sent = HttpTime;
                        }
                    }
                }
                catch (Exception e) when (e is IOException || e is SocketException || e is ObjectDisposedException)
                {
                    var socket = e as SocketException ?? e.InnerException as SocketException;
                    failure = socket?.SocketErrorCode.ToString() ?? e.GetType().Name;
                }
                finally
                {
                    if (login)
                        TraceHttp($"login accept={accept} first={firstByte} line={line} headers={headers} poll={maxPollMs} body={bodyRead} write={write} sent={sent} end={HttpTime} " +
                            $"requests={Auth.LoginRequests} error={failure ?? "none"}");
                    else if (recovery != null)
                        TraceHttp($"{recovery} accept={accept} first={firstByte} line={line} headers={headers} poll={maxPollMs} " +
                            $"body={bodyRead} write={write} sent={sent} end={HttpTime} error={failure ?? "none"}");
                    else if (id > 0 || (failure != null && accept >= 0 && !stopped))
                        TraceHttp($"server id={id} accept={accept} line={line} headers={headers} expect={(expectContinue ? 1 : 0)} " +
                            $"body={bodyRead} write={write} sent={sent} end={HttpTime} error={failure ?? "none"} first={firstByte} poll={maxPollMs}");
                }
            }
        }

        private void WaitForInput(Socket socket, long accepted)
        {
            // One absolute budget across all fragments. Poll in short slices so Dispose
            // can stop the single worker even if the peer abandons a partial request.
            while (!stopped)
            {
                long remaining = accepted + HttpTimeoutSeconds * 1000L - HttpTime;
                if (remaining <= 0) throw new SocketException((int)SocketError.TimedOut);
                long before = HttpTime;
                bool ready = socket.Poll((int)Math.Min(remaining, 100) * 1000, SelectMode.SelectRead);
                maxPollMs = Math.Max(maxPollMs, HttpTime - before);
                if (ready) return;
            }
            throw new ObjectDisposedException(nameof(ShowcaseServer));
        }

        private string ReadHeaderLine(NetworkStream stream, Socket socket, long accepted)
        {
            var line = new StringBuilder();
            // The same deadline covers the first byte, split headers and the body.
            // One reader owns this socket. Poll only when its buffered bytes run out.
            int available = 0;
            while (line.Length < 8192)
            {
                if (available == 0)
                {
                    WaitForInput(socket, accepted);
                    available = socket.Available;
                    if (available > 0 && firstByte < 0) firstByte = HttpTime;
                    if (available == 0) throw new EndOfStreamException();
                }
                available--;
                int value = stream.ReadByte();
                if (value < 0) throw new EndOfStreamException();
                if (value == '\n') return line.ToString();
                if (value != '\r') line.Append((char)value);
            }
            throw new IOException("Fixture header too long.");
        }

        private void SendReleaseFile(NetworkStream stream, string method, string target)
        {
            if (method != "GET" || !releaseFiles.TryGetValue(target, out string file) || !File.Exists(file))
            {
                WriteResponse(stream, "404 Not Found", "text/plain", Array.Empty<byte>());
                return;
            }

            byte[] bytes = File.ReadAllBytes(file);
            // Version 3 serves the published length but one changed byte, exercising digest validation.
            if ((target == "/hot-update/v3/bundle" || target == "/hot-update/releases/table/v2/achieve.zip" ||
                target == "/hot-update/releases/bundle/v3/manifest.dat" ||
                target == "/hot-update/releases/bundle/v3/delta.zip" ||
                target == "/hot-update/releases/asset/v3/Hotfix/Reward_HF.lua") && bytes.Length != 0) bytes[0] ^= 1;
            WriteResponse(stream, "200 OK", "application/octet-stream", bytes);
        }

        internal static JObject ReadJsonObject(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try { return JObject.Parse(json); }
            catch (JsonReaderException) { return null; }
        }

        private static void WriteResponse(NetworkStream stream, string status, string contentType, byte[] bytes)
        {
            WriteHeaders(stream, status, contentType, bytes.Length);
            stream.Write(bytes, 0, bytes.Length);
        }

        private static void WriteHeaders(NetworkStream stream, string status, string contentType, int length)
        {
            byte[] headers = ResponseHeaders(status, contentType, length);
            stream.Write(headers, 0, headers.Length);
        }

        private static byte[] ResponseHeaders(string status, string contentType, int length) =>
            Encoding.ASCII.GetBytes("HTTP/1.1 " + status + "\r\nContent-Type: " + contentType +
                "\r\nContent-Length: " + length + "\r\nConnection: close\r\n\r\n");

        public void Dispose()
        {
            if (stopped) return;
            stopped = true;
            ReleaseHeldDownload();
            ReleaseExitingDownload();
            listener.Stop();
            if (!worker.IsAlive || worker.Join(2000))
            {
                heldDownload.Dispose();
                exitingDownload.Dispose();
            }
        }
    }
}
