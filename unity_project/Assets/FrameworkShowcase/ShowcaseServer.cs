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
            Address = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port + "/";
            worker = new Thread(Serve) { IsBackground = true, Name = "Showcase HTTP" };
            worker.Start();
        }

        private void Serve()
        {
            while (!stopped)
            {
                try
                {
                    using (var client = listener.AcceptTcpClient())
                    {
                        client.ReceiveTimeout = 1500;
                        client.SendTimeout = 1500;
                        using (var stream = client.GetStream())
                        {
                            string first = ReadHeaderLine(stream);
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
                            while ((header = ReadHeaderLine(stream)).Length > 0)
                            {
                                if (++headerCount > 64) throw new IOException("Too many fixture headers.");
                                if (legacyHeaders != null)
                                {
                                    int separator = header.IndexOf(':');
                                    if (separator > 0)
                                        legacyHeaders[header.Substring(0, separator)] = header.Substring(separator + 1).Trim();
                                }
                                if (header.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                                {
                                    if (!int.TryParse(header.Substring(15).Trim(), out length) || length < 0 || length > 65536)
                                        throw new IOException("Invalid fixture request size.");
                                }
                                else if (header.StartsWith("Authorization:", StringComparison.OrdinalIgnoreCase))
                                    authorization = header.Substring("Authorization:".Length).Trim();
                                else if (header.StartsWith("Host:", StringComparison.OrdinalIgnoreCase))
                                    requestedHost = header.Substring("Host:".Length).Trim();
                            }
                            var payload = new byte[length];
                            for (int offset = 0; offset < length;)
                            {
                                int read = stream.Read(payload, offset, length - offset);
                                if (read == 0) throw new EndOfStreamException();
                                offset += read;
                            }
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
                                var decoded = ReadJsonObject(Encoding.UTF8.GetString(payload));
                                var (status, response) = Auth.Post(request[1], authorization, decoded);
                                WriteResponse(stream, status, "application/json; charset=utf-8",
                                    Encoding.UTF8.GetBytes(response.ToString(Formatting.None)));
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
                            WriteResponse(stream, error ? "503 Service Unavailable" : "200 OK",
                                "application/json; charset=utf-8", Encoding.UTF8.GetBytes(body));
                        }
                    }
                }
                catch (Exception e) when (e is IOException || e is SocketException || e is ObjectDisposedException)
                {
                    // A canceled request or listener shutdown is normal for this fixture.
                }
            }
        }

        private static string ReadHeaderLine(NetworkStream stream)
        {
            var line = new StringBuilder();
            while (line.Length < 8192)
            {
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
            byte[] headers = Encoding.ASCII.GetBytes("HTTP/1.1 " + status + "\r\nContent-Type: " + contentType +
                "\r\nContent-Length: " + length + "\r\nConnection: close\r\n\r\n");
            stream.Write(headers, 0, headers.Length);
        }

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
