using System;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace GGFramework.Demo
{
    public sealed partial class ShowcaseServer
    {
        internal const int HttpDnsTtl = 2;
        private int dnsQueries;
        private volatile bool rejectDns;
        internal int DnsQueries => Volatile.Read(ref dnsQueries);
        internal bool RejectDns { set => rejectDns = value; }
        internal Uri DnsEndpoint => new Uri(new Uri(Address), "httpdns-check/v1/dns/query");
        internal Uri DnsOriginal => new UriBuilder(new Uri(new Uri(Address), "httpdns-check/business"))
        {
            Host = "localhost"
        }.Uri;

        private void SendDnsFixture(NetworkStream stream, string target, string host)
        {
            if (target == "/httpdns-check/v1/dns/query?domain=localhost")
            {
                Interlocked.Increment(ref dnsQueries);
                WriteResponse(stream, rejectDns ? "503 Service Unavailable" : "200 OK", "application/json",
                    Encoding.UTF8.GetBytes(rejectDns ? "{}" : "{\"ipv4\":[\"127.0.0.1\"],\"ttl\":" + HttpDnsTtl + "}"));
            }
            else if (target == "/httpdns-check/business")
            {
                WriteResponse(stream, "200 OK", "text/plain", Encoding.UTF8.GetBytes(host ?? ""));
            }
            else
            {
                WriteResponse(stream, "404 Not Found", "text/plain", Array.Empty<byte>());
            }
        }
    }
}
