using System;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace GGFramework.Demo
{
    public sealed partial class ShowcaseServer
    {
        internal const int DownloadFixtureSize = 16 * 1024 * 1024;
        private const int DownloadBlockSize = 64 * 1024;
        private readonly ManualResetEventSlim heldDownload = new ManualResetEventSlim();
        private readonly ManualResetEventSlim exitingDownload = new ManualResetEventSlim();
        private int downloadRetryRequests;
        private int downloadFailureRequests;

        internal int DownloadRetryRequests => Volatile.Read(ref downloadRetryRequests);
        internal int DownloadFailureRequests => Volatile.Read(ref downloadFailureRequests);
        internal void ReleaseHeldDownload() => heldDownload.Set();
        internal void ReleaseExitingDownload() => exitingDownload.Set();

        private void SendDownloadFixture(NetworkStream stream, string target)
        {
            switch (target)
            {
                case "/download-check/large":
                    SendFixtureBytes(stream, null);
                    break;
                case "/download-check/held":
                    SendFixtureBytes(stream, heldDownload);
                    break;
                case "/download-check/exit":
                    SendFixtureBytes(stream, exitingDownload);
                    break;
                case "/download-check/retry":
                    Interlocked.Increment(ref downloadRetryRequests);
                    WriteResponse(stream, "503 Service Unavailable", "text/plain", Array.Empty<byte>());
                    break;
                case "/download-check/failed":
                    Interlocked.Increment(ref downloadFailureRequests);
                    WriteResponse(stream, "404 Not Found", "text/plain", Array.Empty<byte>());
                    break;
                case "/download-check/small":
                    WriteResponse(stream, "200 OK", "application/octet-stream", Encoding.ASCII.GetBytes("downloaded"));
                    break;
                default:
                    WriteResponse(stream, "404 Not Found", "text/plain", Array.Empty<byte>());
                    break;
            }
        }

        private static void SendFixtureBytes(NetworkStream stream, ManualResetEventSlim gate)
        {
            WriteHeaders(stream, "200 OK", "application/octet-stream", DownloadFixtureSize);
            var block = new byte[DownloadBlockSize];
            for (int i = 0; i < block.Length; i++) block[i] = (byte)(i ^ (i >> 8));
            for (int offset = 0; offset < DownloadFixtureSize; offset += block.Length)
            {
                stream.Write(block, 0, block.Length);
                if (offset + block.Length == 1024 * 1024 && gate != null) gate.Wait();
            }
        }
    }
}
