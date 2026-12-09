using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace GGFramework.Demo
{
    public sealed partial class ShowcaseServer
    {
        internal sealed class LegacyHttpRequest
        {
            public string Method;
            public string Target;
            public Dictionary<string, string> Headers;
            public byte[] Body;
        }

        internal readonly ConcurrentQueue<LegacyHttpRequest> LegacyHttpRequests =
            new ConcurrentQueue<LegacyHttpRequest>();
        private int legacyHttpRetryAttempts;

        private void SendLegacyHttpFixture(NetworkStream stream, string method, string target,
            Dictionary<string, string> headers, byte[] payload)
        {
            LegacyHttpRequests.Enqueue(new LegacyHttpRequest
            {
                Method = method, Target = target, Headers = headers, Body = payload
            });

            string path = target.Split('?')[0];
            bool unavailable = path.EndsWith("/decline", StringComparison.Ordinal) ||
                (path.EndsWith("/retry", StringComparison.Ordinal) &&
                 Interlocked.Increment(ref legacyHttpRetryAttempts) == 1);
            bool businessError = path.EndsWith("/business", StringComparison.Ordinal);
            if (path.EndsWith("/abort", StringComparison.Ordinal) || path.EndsWith("/timeout", StringComparison.Ordinal))
            {
                // Leave the response pending until the client closes the connection.
                stream.ReadTimeout = 5000;
                stream.ReadByte();
                return;
            }

            string body = unavailable ? "{\"code\":503,\"msg\":\"Unavailable\"}"
                : path.EndsWith("/getService", StringComparison.Ordinal)
                    ? new JObject { ["code"] = 200, ["address"] = Address }.ToString(Formatting.None)
                : businessError ? "{\"code\":409,\"msg\":\"Out of stock\"}"
                : "{\"code\":200,\"msg\":\"OK\"}";
            WriteResponse(stream, unavailable ? "503 Service Unavailable" : "200 OK",
                "application/json; charset=utf-8", Encoding.UTF8.GetBytes(body));
        }
    }
}
