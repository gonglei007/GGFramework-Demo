using System;
using System.IO;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GGFramework.GGNetwork.Transport;
using Newtonsoft.Json.Linq;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        private RawHttpClient httpClient;
        private CancellationTokenSource httpAttempt;
        private string retryRoute;
        private string dialogMessage;

        public bool NetworkBusy => httpAttempt != null;
        public bool HasNetworkDialog => dialogMessage != null;
        public int NetworkHttpStatus { get; private set; }
        public int NetworkCode { get; private set; }
        internal int UnavailableRequests => server?.UnavailableRequests ?? 0;

        public void SendRequest(string route)
        {
            if (disposed || server == null || NetworkBusy || HasNetworkDialog) return;
            if (route != "success" && route != "business-error" && route != "unavailable")
                throw new ArgumentException("Unknown loopback fixture route.", nameof(route));

            httpClient ??= new RawHttpClient();
            NetworkHttpStatus = NetworkCode = 0;
            var attempt = new CancellationTokenSource();
            httpAttempt = attempt;
            Log("HTTP POST " + route);
            _ = SendLoopbackAsync(route, attempt);
        }

        private async Task SendLoopbackAsync(string route, CancellationTokenSource attempt)
        {
            try
            {
                var uri = new Uri(new Uri(server.Address), route);
                var headers = new Dictionary<string, string> { ["Content-Type"] = "application/json; charset=utf-8" };
                using var request = httpClient.Create(new RawHttpRequest(
                    uri.AbsoluteUri, "POST", Encoding.UTF8.GetBytes("{}"), headers, timeoutSeconds: 10));
                var reply = await request.SendAsync(attempt.Token);
                if (!ReferenceEquals(httpAttempt, attempt)) return;

                NetworkHttpStatus = NetworkCode = (int)reply.StatusCode;
                if (reply.StatusCode == 0) throw new IOException(reply.Error ?? "HTTP 请求失败。");

                if (!(ShowcaseServer.ReadJsonObject(reply.Text) is JObject json) ||
                    !int.TryParse(json["code"]?.ToString(), out var code))
                    throw new InvalidDataException("回环服务返回了无法识别的 JSON。");

                NetworkCode = code;
                Log($"HTTP {NetworkHttpStatus} / JSON {NetworkCode}: {reply.Text}");
                if (!reply.Succeeded || NetworkCode != 200)
                {
                    dialogMessage = json.TryGetValue("msg", out var message) ? message?.ToString() : null;
                    dialogMessage ??= "请求失败。";
                    retryRoute = reply.StatusCode == 503 ? route : null;
                }
            }
            catch (Exception error)
            {
                if (ReferenceEquals(httpAttempt, attempt))
                {
                    dialogMessage = error.Message;
                    Log("HTTP 请求失败：" + error.Message);
                }
            }
            finally
            {
                if (ReferenceEquals(httpAttempt, attempt)) httpAttempt = null;
                attempt.Dispose();
            }
        }

        public void ResolveNetworkDialog(bool retry)
        {
            var route = retryRoute;
            retryRoute = null;
            dialogMessage = null;
            Log(retry ? "手动重试" : "取消重试");
            if (retry && route != null) SendRequest(route);
        }

        public void CancelRequest()
        {
            CancelLoopbackRequest();
            ResolveNetworkDialog(false);
        }

        private void CancelLoopbackRequest()
        {
            var attempt = httpAttempt;
            httpAttempt = null;
            attempt?.Cancel();
        }

        private void DisposeLoopbackHttp(ShowcaseCleanup cleanup)
        {
            cleanup.Run("HTTP request", CancelLoopbackRequest);
            cleanup.Run("HTTP client", () => httpClient?.Dispose());
            httpClient = null;
        }
    }
}
