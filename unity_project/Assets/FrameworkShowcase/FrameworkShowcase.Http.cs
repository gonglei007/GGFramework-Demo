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
        private int httpSequence;
        private int manualRetries;
        private string diagnosticRoute;
        private string lastHttpResult;
        private long requestPayload;
        internal bool HasUnavailableResponse => !NetworkBusy && HasNetworkDialog &&
            NetworkHttpStatus == 503 && NetworkCode == 503 && retryRoute == "unavailable";
        internal string HttpDiagnostic => $"id={httpSequence} http={NetworkHttpStatus} code={NetworkCode} " +
            $"result={lastHttpResult} busy={NetworkBusy} dialog={HasNetworkDialog} canRetry={retryRoute != null} count={UnavailableRequests}";
        private CancellationTokenSource httpAttempt;
        private string retryRoute;
        private string dialogMessage;

        public bool NetworkBusy => httpAttempt != null;
        public bool HasNetworkDialog => dialogMessage != null;
        public int NetworkHttpStatus { get; private set; }
        public int NetworkCode { get; private set; }
        internal int UnavailableRequests => server?.UnavailableRequests ?? 0;

        public void SendRequest(string route) => SendRequest(route, false);

        private void SendRequest(string route, bool retry)
        {
            if (disposed || server == null || NetworkBusy || HasNetworkDialog) return;
            if (route != "success" && route != "business-error" && route != "unavailable")
                throw new ArgumentException("Unknown loopback fixture route.", nameof(route));

            diagnosticRoute = route; // Only the three fixed fixture names above.
            manualRetries = retry ? manualRetries + 1 : 0;
            httpClient ??= new RawHttpClient();
            NetworkHttpStatus = NetworkCode = 0;
            lastHttpResult = "pending";
            var attempt = new CancellationTokenSource();
            httpAttempt = attempt;
            Log("HTTP POST " + route);
            _ = SendLoopbackAsync(route, attempt, ++httpSequence, retry);
        }

        private async Task SendLoopbackAsync(string route, CancellationTokenSource attempt, int id, bool retry)
        {
            var host = server;
            long start = host.HttpTime;
            long sent = -1, received = -1;
            long status = 0;
            string outcome = "not-sent";
            try
            {
                var uri = new Uri(new Uri(host.Address), route);
                var headers = new Dictionary<string, string>
                {
                    ["Content-Type"] = "application/json; charset=utf-8",
                    ["X-Showcase-Attempt"] = id.ToString(System.Globalization.CultureInfo.InvariantCulture)
                };
                var body = Encoding.UTF8.GetBytes("{}");
                requestPayload = body.LongLength;
                using var request = httpClient.Create(new RawHttpRequest(
                    uri.AbsoluteUri, "POST", body, headers, timeoutSeconds: ShowcaseServer.HttpTimeoutSeconds));
                host.TraceHttp($"dispatch id={id} route={route} retry={(retry ? 1 : 0)} start={start}");
                sent = host.HttpTime;
                var reply = await request.SendAsync(attempt.Token);
                received = host.HttpTime;
                status = reply.StatusCode;
                outcome = reply.Result.ToString();
                if (!ReferenceEquals(httpAttempt, attempt)) return;

                NetworkHttpStatus = (int)reply.StatusCode;
                if (reply.StatusCode == 0 || reply.Result == UnityEngine.Networking.UnityWebRequest.Result.ConnectionError)
                {
                    // Only this side-effect-free fixture allows manual recovery after a
                    // connection failure. Never replay an ambiguous POST automatically.
                    if (route == "unavailable") retryRoute = route;
                    throw new IOException(reply.Error ?? "HTTP 请求失败。");
                }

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
                    outcome += "/" + error.GetType().Name;
                    dialogMessage = error.Message;
                    Log("HTTP 请求失败：" + error.Message);
                }
            }
            finally
            {
                bool current = ReferenceEquals(httpAttempt, attempt);
                if (current)
                {
                    httpAttempt = null;
                    lastHttpResult = outcome;
                    requestPayload = 0;
                }
                attempt.Dispose();
                host.TraceHttp($"client id={id} route={route} retry={(retry ? 1 : 0)} start={start} send={sent} " +
                    $"callback={received} end={host.HttpTime} status={status} result={outcome} current={(current ? 1 : 0)} dialog={(current && HasNetworkDialog ? 1 : 0)}");
            }
        }

        public void ResolveNetworkDialog(bool retry)
        {
            var route = retryRoute;
            retryRoute = null;
            dialogMessage = null;
            Log(retry ? "手动重试" : "取消重试");
            if (retry && route != null) SendRequest(route, true);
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
