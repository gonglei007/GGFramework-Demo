using System.Collections;
using GGFramework.GGNetwork.HttpDns;
using GGFramework.GGNetwork.Transport;
using UnityEngine;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        private HttpDnsResolver dnsResolver;
        private RawHttpDnsProvider dnsProvider;
        private RawHttpClient dnsBusiness;
        private double dnsClock;
        private bool dnsBusy;
        private string dnsStatus = "先解析 localhost。";

        private void DrawHttpDns()
        {
            Heading("HttpDNS：解析、TTL 与回退", "重复查询可命中缓存。用按钮推进示例时钟，观察重新查询或回退原域名。");
            GUILayout.Label(dnsStatus + "\n解析服务请求：" + (server?.DnsQueries ?? 0), textStyle);
            bool enabled = server != null && !dnsBusy;
            GUILayout.BeginHorizontal();
            Button("解析 / 再查", () => BeginDnsLookup(false, false), enabled);
            Button("TTL 到期后刷新", () => BeginDnsLookup(true, false), enabled && dnsResolver != null);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Button("解析失败并回退", () => BeginDnsLookup(true, true), enabled);
#endif
            GUILayout.EndHorizontal();
        }

        private void BeginDnsLookup(bool expire, bool reject)
        {
            if (server == null || dnsBusy) return;
            dnsProvider ??= new RawHttpDnsProvider(server.DnsEndpoint);
            dnsResolver ??= new HttpDnsResolver(dnsProvider, () => dnsClock);
            dnsBusiness ??= new RawHttpClient();
            if (expire) dnsClock += ShowcaseServer.HttpDnsTtl;
            server.RejectDns = reject;
            dnsBusy = true;
            StartCoroutine(RunDnsLookup());
        }

        private IEnumerator RunDnsLookup()
        {
            var original = server.DnsOriginal;
            var lookup = dnsResolver.ResolveAsync(original.IdnHost);
            while (!lookup.IsCompleted) yield return null;
            if (!lookup.IsCompletedSuccessfully)
            {
                dnsStatus = "解析已取消。";
                dnsBusy = false;
                yield break;
            }

            var result = lookup.Result;
            var route = result.GetHttpRoute(original);
            using var request = dnsBusiness.Create(new RawHttpRequest(route.AbsoluteUri, timeoutSeconds: 5, redirectLimit: 0));
            yield return request.Send();
            var response = request.Response;
            string resolution = result.Answer == null ? "解析失败，回退原域名"
                : result.FromCache ? "缓存命中" : "获得解析结果，TTL " + result.Answer.TtlSeconds + " 秒";
            dnsStatus = $"{resolution} · {route.Host} · HTTP {response.StatusCode}";
            Log(dnsStatus);
            dnsBusy = false;
        }

        private void DisposeHttpDns(ShowcaseCleanup cleanup)
        {
            cleanup.Run(nameof(dnsResolver), () => dnsResolver?.Dispose());
            cleanup.Run(nameof(dnsProvider), () => dnsProvider?.Dispose());
            cleanup.Run(nameof(dnsBusiness), () => dnsBusiness?.Dispose());
        }
    }
}
