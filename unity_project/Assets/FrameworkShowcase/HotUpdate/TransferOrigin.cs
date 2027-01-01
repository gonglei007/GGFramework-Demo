using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GGFramework.GGHotUpdate;
using UnityEngine;

namespace GGFramework.Demo
{
    // A private origin with deterministic partial reads, status codes and request counters.
    internal sealed class TransferOrigin : IDisposable
    {
        private readonly TcpListener server = new TcpListener(IPAddress.Loopback, 0);
        private readonly Dictionary<string, byte[]> payloads = new Dictionary<string, byte[]>();
        private readonly Dictionary<string, int> hits = new Dictionary<string, int>();
        private readonly Thread worker;
        private volatile bool closed;
        private int active, bodies;
        private int pacedBytes;
        private long maxGapMs;
        internal int PacedBytes => Volatile.Read(ref pacedBytes);
        internal long MaxGapMs => Interlocked.Read(ref maxGapMs);
        internal int Bodies => Volatile.Read(ref bodies);
        internal int Peak { get; private set; }
        internal string LastRange { get; private set; }
        internal Uri Endpoint { get; }
        internal string Mode;
        internal string ProbeRange { get; private set; }
        internal int Count(string path) { lock (hits) return hits.TryGetValue(path, out var n) ? n : 0; }

        internal TransferOrigin()
        {
            server.Start();
            Endpoint = new Uri("http://127.0.0.1:" + ((IPEndPoint)server.LocalEndpoint).Port + "/current.json");
            worker = new Thread(Accept) { IsBackground = true };
            worker.Start();
        }

        private static string Digest(byte[] data)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
        }

        internal ReleaseInfo Group(string name, string version, Dictionary<string, byte[]> files, bool mirrors = false)
        {
            string prefix = "/" + name + "/";
            var list = new StringBuilder();
            lock (hits)
            {
                foreach (var file in files)
                {
                    payloads[prefix + file.Key] = file.Value;
                    list.Append(file.Key + "|" + Digest(file.Value) + "|" + file.Value.Length + "\n");
                }
                byte[] bytes = Encoding.UTF8.GetBytes(list.ToString());
                payloads[prefix + "files.txt"] = bytes;
                return new ReleaseInfo
                {
                    group = name, version = version, plistName = "files.txt", manifestSha256 = Digest(bytes),
                    enableClientVersions = new[] { "1.2.*" },
                    dataUrlList = mirrors ? new[] { "/first" + prefix, prefix } : new[] { prefix }
                };
            }
        }

        internal void PublishDescriptor(string descriptor)
        {
            lock (hits) payloads["/current.json"] = Encoding.UTF8.GetBytes(descriptor);
        }

        internal void Publish(string id, params ReleaseInfo[] groups)
        {
            var set = new ReleaseSet { version = id, groups = groups };
            lock (hits) payloads["/current.json"] = Encoding.UTF8.GetBytes(JsonUtility.ToJson(set));
        }

        internal void Archive(ReleaseInfo group, string from, params string[] files)
        {
            using var buffer = new MemoryStream();
            lock (hits)
            {
                using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, true))
                    foreach (string file in files)
                    {
                        var data = payloads["/" + group.group + "/" + file];
                        using var stream = zip.CreateEntry(file).Open();
                        stream.Write(data, 0, data.Length);
                    }
                byte[] bytes = buffer.ToArray();
                if (from == null)
                {
                    group.archive = "achieve.zip";
                    group.archiveBytes = bytes.Length;
                    group.archiveSha256 = Digest(bytes);
                    payloads["/" + group.group + "/achieve.zip"] = bytes;
                }
                else
                {
                    group.deltaFrom = from;
                    group.deltaBytes = bytes.Length;
                    group.deltaSha256 = Digest(bytes);
                    payloads["/" + group.group + "/delta.zip"] = bytes;
                }
            }
        }

        private void Accept()
        {
            while (!closed)
            {
                try
                {
                    var client = server.AcceptTcpClient();
                    // A sleeping loopback producer must not occupy a worker needed by
                    // the HTTP reader or the cancellation timer on low-core CI hosts.
                    if (Mode == "slow" || Mode == "deadline" || Mode == "idle")
                        new Thread(() => Serve(client)) { IsBackground = true }.Start();
                    else
                        ThreadPool.QueueUserWorkItem(_ => Serve(client));
                }
                catch (SocketException) when (closed) { return; }
                catch (ObjectDisposedException) when (closed) { return; }
            }
        }

        private void Serve(TcpClient client)
        {
            using (client)
            try
            {
                client.ReceiveTimeout = client.SendTimeout = 3000;
                using var stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.ASCII);
                var line = reader.ReadLine();
                if (line == null) return;
                string path = line.Split(' ')[1];
                string header, range = null;
                while (!string.IsNullOrEmpty(header = reader.ReadLine()))
                    if (header.StartsWith("Range:", StringComparison.OrdinalIgnoreCase)) range = header.Substring(6).Trim();
                bool first = path.StartsWith("/first/", StringComparison.Ordinal);
                string key = first ? path.Substring(6) : path;
                byte[] data;
                int n;
                bool body = !key.EndsWith(".json", StringComparison.Ordinal) && !key.EndsWith(".txt", StringComparison.Ordinal);
                lock (hits)
                {
                    hits[path] = n = Count(path) + 1;
                    payloads.TryGetValue(key, out data);
                    if (body)
                    {
                        LastRange = range;
                        Peak = Math.Max(Peak, ++active);
                    }
                }
                try
                {
                    if (Mode == "slow-descriptor" && key == "/current.json") Thread.Sleep(2500);
                    int status = data == null ? 404 : 200;
                    if (Mode == "outage" && first) status = 503;
                    data ??= Array.Empty<byte>();
                    string extra = "";
                    int start = 0, length = data.Length, send = length;
                    if (body)
                    {
                        int request = Interlocked.Increment(ref bodies);
                        if (key == "/asset/continuation.bin")
                        {
                            ProbeRange = range;
                            if (Mode == "interrupt") send /= 2;
                            else if (Mode == "transient" && n == 1) status = 503;
                            else if (Mode != "ignore" && range != null && range.StartsWith("bytes=") &&
                                range.EndsWith("-") && int.TryParse(range.Substring(6, range.Length - 7), out int offset) &&
                                offset > 0 && offset < length)
                            {
                                status = 206;
                                start = offset;
                                extra = $"Content-Range: bytes {start}-{length - 1}/{length}\r\n";
                                send = length -= start;
                            }
                        }
                        if (Mode == "deny-batch")
                        {
                            if (request == 1) status = 403;
                            else Thread.Sleep(600);
                        }
                        if (Mode == "missing-first" && request == 1) status = 404;
                        if (Mode == "alias" && key == "/bundle/primary") status = 404;
                        if (Mode == "parallel") Thread.Sleep(100);
                        if (Mode == "drop" && n == 1) send /= 2;
                        else if (Mode == "drop" && range == "bytes=" + length / 2 + "-")
                        {
                            status = 206;
                            start = length / 2;
                            extra = $"Content-Range: bytes {start}-{length - 1}/{length}\r\n";
                            send = length -= start;
                        }
                        if (Mode == "invalid-range" && range != null)
                        {
                            status = 206;
                            extra = $"Content-Range: bytes 0-{length - 1}/{length}\r\n";
                        }
                        if (Mode == "unavailable" && key.EndsWith("/code", StringComparison.Ordinal)) status = 503;
                        if (Mode == "missing" && first) status = 404;
                        if (Mode == "auth" && first) status = 403;
                        if (Mode == "huge" && first) { data = new byte[65536]; length = send = data.Length; }
                        if (Mode == "budget")
                        {
                            if (n == 1) status = 503;
                            else { data = (byte[])data.Clone(); data[0] ^= 1; }
                        }
                    }
                    if (status >= 400) length = send = 0;
                    byte[] headers = Encoding.ASCII.GetBytes($"HTTP/1.1 {status} Test\r\nContent-Length: {length}\r\n{extra}Connection: close\r\n\r\n");
                    stream.Write(headers, 0, headers.Length);
                    if (body && (Mode == "slow" || Mode == "deadline" ||
                        key == "/asset/continuation.bin" && Mode == "paced"))
                    {
                        const int block = 32768;
                        var clock = System.Diagnostics.Stopwatch.StartNew();
                        long previous = 0;
                        for (int pos = 0; pos < send; pos += block)
                        {
                            if (pos > 0) Thread.Sleep(250);
                            int count = Math.Min(block, send - pos);
                            stream.Write(data, start + pos, count);
                            Interlocked.Add(ref pacedBytes, count);
                            long now = clock.ElapsedMilliseconds;
                            if (now - previous > MaxGapMs) Interlocked.Exchange(ref maxGapMs, now - previous);
                            previous = now;
                        }
                    }
                    else
                    {
                        if (body && Mode == "idle") Thread.Sleep(2300);
                        stream.Write(data, start, send);
                    }
                }
                finally { if (body) lock (hits) active--; }
            }
            catch (IOException) { }
            catch (SocketException) { }
        }

        public void Dispose()
        {
            closed = true;
            server.Stop();
            worker.Join(3000);
        }
    }
}
