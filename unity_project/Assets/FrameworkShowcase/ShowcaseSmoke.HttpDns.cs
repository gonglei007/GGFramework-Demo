using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using GGFramework.GGNetwork.HttpDns;
using GGFramework.GGNetwork.Transport;

namespace GGFramework.Demo
{
    public static partial class ShowcaseSmoke
    {
        private sealed class HeldDnsAnswer : IHttpDnsProvider
        {
            private readonly IHttpDnsProvider provider;
            public readonly TaskCompletionSource<HttpDnsAnswer> Received = new TaskCompletionSource<HttpDnsAnswer>();
            private readonly TaskCompletionSource<HttpDnsAnswer> released = new TaskCompletionSource<HttpDnsAnswer>();

            public HeldDnsAnswer(IHttpDnsProvider provider) => this.provider = provider;

            public async Task<HttpDnsAnswer> QueryAsync(string domain, CancellationToken token)
            {
                try
                {
                    var answer = await provider.QueryAsync(domain, token).ConfigureAwait(false);
                    Received.TrySetResult(answer);
                    return await released.Task.ConfigureAwait(false);
                }
                catch (Exception error)
                {
                    Received.TrySetException(error);
                    throw;
                }
            }

            public void Release() => released.TrySetResult(Received.Task.Result);
        }

        private static IEnumerator ExerciseHttpDns(string bundleDirectory, List<string> passed)
        {
            using var server = new ShowcaseServer(bundleDirectory);
            using var provider = new RawHttpDnsProvider(server.DnsEndpoint);
            using var business = new RawHttpClient();
            double tick = 0;
            using var resolver = new HttpDnsResolver(provider, () => tick);

            Uri original = server.DnsOriginal;
            var first = resolver.ResolveAsync(original.IdnHost);
            var parallel = resolver.ResolveAsync("LOCALHOST.");
            yield return Until(() => first.IsCompleted && parallel.IsCompleted, "HttpDNS shared loopback lookup", 10);
            var result = first.GetAwaiter().GetResult();
            var shared = parallel.GetAwaiter().GetResult();
            Check(result.Answer?.Address.ToString() == "127.0.0.1" && !result.FromCache &&
                ReferenceEquals(result, shared) && server.DnsQueries == 1,
                "HttpDNS concurrent loopback lookups send one resolver request", passed);

            var cached = resolver.ResolveAsync(original.IdnHost).GetAwaiter().GetResult();
            Check(cached.FromCache && cached.Answer.TtlSeconds == ShowcaseServer.HttpDnsTtl && server.DnsQueries == 1,
                "HttpDNS reuses a cached answer before its TTL", passed);

            tick += ShowcaseServer.HttpDnsTtl;
            var refreshed = resolver.ResolveAsync(original.IdnHost);
            yield return Until(() => refreshed.IsCompleted, "HttpDNS refresh at exact TTL", 10);
            result = refreshed.GetAwaiter().GetResult();
            Check(!result.FromCache && result.GetHttpRoute(original).Host == "127.0.0.1" && server.DnsQueries == 2,
                "HttpDNS requests a fresh answer at the TTL boundary", passed);

            server.RejectDns = true;
            tick += ShowcaseServer.HttpDnsTtl;
            var rejected = resolver.ResolveAsync(original.IdnHost);
            yield return Until(() => rejected.IsCompleted, "HttpDNS service failure", 10);
            result = rejected.GetAwaiter().GetResult();
            Uri fallback = result.GetHttpRoute(original);
            using (var request = business.Create(new RawHttpRequest(fallback.AbsoluteUri, timeoutSeconds: 5, redirectLimit: 0)))
            {
                yield return request.Send();
                Check(result.Answer == null && ReferenceEquals(fallback, original) && server.DnsQueries == 3 &&
                    !resolver.TryGetCached(original.IdnHost, out _) && request.Response.Succeeded &&
                    request.Response.Text.StartsWith("localhost:", StringComparison.OrdinalIgnoreCase),
                    "HttpDNS failure discards expired data and sends the request to the original domain", passed);
            }

            server.RejectDns = false;
            var held = new HeldDnsAnswer(provider);
            int lateCacheWrites = 0;
            using var closing = new HttpDnsResolver(held, () => { Interlocked.Increment(ref lateCacheWrites); return 0; });
            var pending = closing.ResolveAsync(original.IdnHost);
            yield return Until(() => held.Received.Task.IsCompleted, "HttpDNS holds a real resolver answer", 10);
            var late = held.Received.Task.GetAwaiter().GetResult();
            closing.Dispose();
            held.Release();
            yield return null;
            Check(late?.Address.ToString() == "127.0.0.1" && pending.IsCanceled && lateCacheWrites == 0 &&
                !closing.TryGetCached(original.IdnHost, out _) && server.DnsQueries == 4,
                "HttpDNS disposal cancels waiters and discards a late loopback answer", passed);
        }
    }
}
