using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text;
using System.Threading;
using LuaInterface;
using SimpleJson;
using UnityEngine;

namespace GGFramework.Demo
{
    public static partial class ShowcaseSmoke
    {
        private static IEnumerator ExerciseLegacyHttp(string bundleDirectory, List<string> passed)
        {
            using var server = new ShowcaseServer(bundleDirectory);
            using var lua = new LuaState();
            // Exercise the generated bindings without booting the legacy game.
            LuaBinder.Bind(lua);
            DelegateFactory.Init();

            string previousToken = HttpNetworkSystem.Token;
            string previousProductAddress = Global.productAddress;
            bool wasQuitting = SingletonLifetime.IsQuitting;
            var host = new GameObject("Legacy HttpNetworkSystem probe");
            var http = host.AddComponent<HttpNetworkSystem>();
            const string prefix = "legacy-http-check/";
            try
            {
                HttpNetworkSystem.Token = "demo-loopback";
                Global.productAddress = server.Address + prefix;
                http.SetServiceUrl("fixture", server.Address);
                var errors = new List<int>();
                var waiting = new List<bool>();
                http.onResponseError = errors.Add;
                http.onWaiting = waiting.Add;
                lua["legacyHttp"] = http;
                lua.DoString<bool>(@"
                    legacyHttp.onResponseErrorX = function(status)
                        legacyError = status
                        legacyErrorCount = (legacyErrorCount or 0) + 1
                    end
                    return true");

                int mainThread = Thread.CurrentThread.ManagedThreadId;
                int completionThread = 0;
                JsonObject response = null;
                var get = http.GetWebRequest(server.Address, prefix + "get?test=1",
                    callback: body =>
                    {
                        response = body;
                        completionThread = Thread.CurrentThread.ManagedThreadId;
                    });
                yield return Until(() => response != null, "Legacy signed HTTP GET", 10);
                var captured = LastLegacyRequest(server, "/get");
                int signatureIndex = captured.Target.LastIndexOf("&__sign=", StringComparison.Ordinal);
                Check(captured.Method == "GET" && signatureIndex > 0 && captured.Target.Contains("&__timestamp=") &&
                    captured.Target.Substring(signatureIndex + "&__sign=".Length) ==
                        NetworkUtil.Sign(captured.Target.Substring(0, signatureIndex), Global.HttpSecretKey) &&
                    captured.Headers["Authorization"] == "Bearer demo-loopback" &&
                    captured.Headers["x-deviceId"] == Global.GetDeviceUID() &&
                    captured.Headers["x-channel"] == Global.GetChannel() &&
                    captured.Headers["x-version"] == Global.GetClientVersion() &&
                    completionThread == mainThread && get.State == DemoHttpRequestState.Finished &&
                    get.Response.StatusCode == 200 && get.Response.Data.Length > 0 &&
                    get.Response.GetFirstHeaderValue("content-type").StartsWith("application/json") &&
                    waiting.SequenceEqual(new[] { true, false }),
                    "Legacy HTTP GET keeps signing, headers, handle state and main-thread callbacks", passed);

                string json = "{\"hello\":\"你好\"}";
                lua["legacyJson"] = json;
                lua.DoString<bool>(@"
                    legacyHttp:PostServiceRequestX('fixture', 'legacy-http-check/json', legacyJson,
                        HttpNetworkSystem.ExceptionAction.ConfirmRetry, function(body) legacyPost = body end)
                    return true");
                yield return Until(() => lua["legacyPost"] is string, "Legacy ToLua JSON POST", 10);
                captured = LastLegacyRequest(server, "/json");
                var sent = SimpleJson.SimpleJson.DeserializeObject<JsonObject>(Encoding.UTF8.GetString(captured.Body));
                string signature = (string)sent["__sign"];
                sent.Remove("__sign");
                Check(captured.Method == "POST" && captured.Headers["Content-Type"].StartsWith("application/json") &&
                    captured.Headers["Content-Length"] == captured.Body.Length.ToString() &&
                    (string)sent["hello"] == "你好" && sent.ContainsKey("__timestamp") &&
                    signature == NetworkUtil.Sign(sent, Global.HttpSecretKey) &&
                    ((string)lua["legacyPost"]).Contains("\"code\":200"),
                    "Legacy ToLua POST keeps JSON signing, UTF-8 body and string callback", passed);

                int formsCompleted = 0;
                const string encodedForm = "name=demo&count=1";
                http.PostWebRequest(server.Address, prefix + "encoded", encodedForm, callback: _ => formsCompleted++);
                var form = new WWWForm();
                form.AddField("name", "demo");
                form.AddBinaryData("file", Encoding.ASCII.GetBytes("payload"), "test.txt", "text/plain");
                byte[] formBody = form.data;
                http.PostWebRequest(server.Address, prefix + "form", form, callback: _ => formsCompleted++);
                yield return Until(() => formsCompleted == 2, "Legacy form POST overloads", 10);
                var encoded = LastLegacyRequest(server, "/encoded");
                captured = LastLegacyRequest(server, "/form");
                Check(encoded.Headers["Content-Type"].StartsWith("application/x-www-form-urlencoded") &&
                    Encoding.UTF8.GetString(encoded.Body) == encodedForm &&
                    captured.Headers["Content-Type"] == form.headers["Content-Type"] &&
                    captured.Body.SequenceEqual(formBody),
                    "Legacy HTTP POST overloads preserve string form and WWWForm multipart data", passed);

                int dialogs = 0;
                Action<bool> confirm = null;
                string message = null;
                bool canRetry = false;
                http.onDialog = (_, text, retry, answer) =>
                {
                    dialogs++;
                    message = text;
                    canRetry = retry;
                    confirm = answer;
                };
                waiting.Clear();
                lua.DoString<bool>(@"
                    legacyHttp:GetServiceRequestX('fixture', 'legacy-http-check/retry?test=1',
                        HttpNetworkSystem.ExceptionAction.ConfirmRetry, function(body)
                            legacyGet = body
                            legacyGetCount = (legacyGetCount or 0) + 1
                        end)
                    return true");
                yield return Until(() => confirm != null, "Legacy HTTP retry confirmation", 10);
                bool surfacedErrors = errors.SequenceEqual(new[] { 503 }) && canRetry &&
                    Convert.ToInt32(lua["legacyError"]) == 503 && lua["legacyGet"] == null;
                confirm(true);
                confirm(true);
                yield return Until(() => lua["legacyGet"] is string, "Legacy ToLua HTTP retry success", 10);
                var attempts = server.LegacyHttpRequests.Where(req => req.Target.StartsWith("/" + prefix + "retry?")).ToArray();
                Check(surfacedErrors && dialogs == 1 && Convert.ToInt32(lua["legacyErrorCount"]) == 1 &&
                    Convert.ToInt32(lua["legacyGetCount"]) == 1 && ((string)lua["legacyGet"]).Contains("\"code\":200") &&
                    attempts.Length == 2 && attempts[0].Target == attempts[1].Target &&
                    waiting.SequenceEqual(new[] { true, false, true, false }),
                    "Legacy HTTP retry reports HTTP status to C# and ToLua and sends one confirmed retry", passed);

                confirm = null;
                int businessCallbacks = 0;
                http.GetWebRequest(server.Address, prefix + "business?test=1", callback: body =>
                {
                    if (Convert.ToInt32(body["code"]) == 409)
                        businessCallbacks++;
                });
                yield return Until(() => businessCallbacks > 0, "Legacy HTTP business error", 10);
                bool warned = confirm != null && message == "Out of stock" && errors.Count == 1;
                confirm?.Invoke(true);
                confirm = null;
                int declinedCallbacks = 0;
                http.PostServiceRequest("fixture", prefix + "decline", new JsonObject(), callback: _ => declinedCallbacks++);
                yield return Until(() => confirm != null, "Legacy HTTP declined retry", 10);
                yield return Until(() => server.LegacyHttpRequests.Any(req => req.Target.EndsWith("/getService")) && !waiting.Last(),
                    "Legacy HTTP service host refresh", 10);
                confirm(false);
                confirm(true);

                int abortCallbacks = 0;
                var aborted = http.GetWebRequest(server.Address, prefix + "abort?test=1", callback: _ => abortCallbacks++);
                yield return Until(() => server.LegacyHttpRequests.Any(req => req.Target.StartsWith("/" + prefix + "abort?")),
                    "Legacy HTTP request to abort", 10);
                aborted.Abort();
                yield return Until(() => aborted.State == DemoHttpRequestState.Aborted, "Legacy HTTP abort callback", 10);
                Check(warned && businessCallbacks == 1 && declinedCallbacks == 0 && dialogs == 3 &&
                    server.LegacyHttpRequests.Count(req => req.Target.StartsWith("/" + prefix + "business?")) == 1 &&
                    server.LegacyHttpRequests.Count(req => req.Target == "/" + prefix + "decline") == 1 &&
                    errors.SequenceEqual(new[] { 503, 503 }) && abortCallbacks == 0 && waiting.Last() == false,
                    "Legacy HTTP business warnings, declined retries and aborts preserve callback behavior", passed);

                confirm = null;
                http.HttpRequestTimeout = 1;
                int timeoutCallbacks = 0;
                var timedOut = http.GetWebRequest(server.Address, prefix + "timeout?test=1",
                    HttpNetworkSystem.ExceptionAction.AutoRetry, _ => timeoutCallbacks++);
                yield return Until(() => confirm != null, "Legacy HTTP request timeout", 10);
                confirm(false);
                Check(timedOut.State == DemoHttpRequestState.TimedOut && timedOut.Response == null && canRetry &&
                    timeoutCallbacks == 0 && errors.Count == 2 && waiting.Last() == false,
                    "Legacy HTTP timeouts complete the handle and request retry confirmation", passed);

                http.HttpRequestTimeout = 10;
                lua["legacyAddress"] = server.Address;
                lua.DoString<bool>(@"
                    rawGet = legacyHttp:GetWebRequest(legacyAddress, 'legacy-http-check/lua-get?test=1')
                    rawPost = legacyHttp:PostWebRequest(legacyAddress, 'legacy-http-check/lua-post', 'hello=world',
                        HttpNetworkSystem.ExceptionAction.ConfirmRetry, System.Action_SimpleJson_JsonObject(function(body)
                            rawPostCallbacks = (rawPostCallbacks or 0) + 1
                        end))
                    return rawGet.State == DemoHttpRequestState.Processing
                ");
                yield return Until(() => lua.DoString<bool>(
                    "return rawGet.State == DemoHttpRequestState.Finished and rawPost.State == DemoHttpRequestState.Finished"),
                    "Low-level ToLua HTTP handles", 10);
                Check(lua.DoString<bool>(@"
                    return rawGet.Response.StatusCode == 200 and rawGet.Response.IsSuccess
                        and rawGet.Response:GetFirstHeaderValue('content-type'):find('application/json', 1, true) ~= nil
                        and rawGet.Response.DataAsText:find('""code"":200', 1, true) ~= nil
                        and rawPost.Response.StatusCode == 200 and rawPostCallbacks == 1
                ") && Encoding.UTF8.GetString(LastLegacyRequest(server, "/lua-post").Body) == "hello=world",
                    "ToLua low-level GET and POST return readable Demo request handles", passed);

                var downloader = host.AddComponent<DownloadSystem>();
                string downloadPath = Path.Combine(Application.temporaryCachePath, "LuaAbort-" + Guid.NewGuid().ToString("N"));
                lua["legacyDownloader"] = downloader;
                lua["legacyDownloadPath"] = downloadPath;
                lua.DoString<bool>(@"
                    rawAbort = legacyHttp:GetWebRequest(legacyAddress, 'legacy-http-check/abort?test=lua')
                    rawAbort.Callback = rawAbort.Callback + function(request, response)
                        if request.State == DemoHttpRequestState.Aborted and response == nil then
                            rawAbortCallbacks = (rawAbortCallbacks or 0) + 1
                        end
                    end
                    rawDownload = legacyDownloader:RequestDownload(legacyAddress .. 'download-check/small',
                        legacyDownloadPath, nil, nil, function() rawDownloadSuccess = true end)
                    rawDownload.Callback = rawDownload.Callback + function(request, response)
                        if request.State == DemoHttpRequestState.Aborted and response == nil then
                            rawDownloadAborts = (rawDownloadAborts or 0) + 1
                        end
                    end
                    rawDownload:Abort()
                    return true
                ");
                yield return Until(() => server.LegacyHttpRequests.Any(req =>
                    req.Target.StartsWith("/" + prefix + "abort?test=lua")),
                    "Low-level ToLua abort reaches the server", 10);
                lua.DoString<bool>("rawAbort:Abort(); rawAbort:Abort(); return true");
                yield return Until(() => lua.DoString<bool>(@"
                    return rawAbort.State == DemoHttpRequestState.Aborted and rawDownload.State == DemoHttpRequestState.Aborted
                "), "ToLua HTTP and download cancellation callbacks", 10);
                Check(lua.DoString<bool>("return rawAbortCallbacks == 1 and rawDownloadAborts == 1 and not rawDownloadSuccess") &&
                    !File.Exists(downloadPath) && waiting.Last() == false,
                    "ToLua HTTP and download Abort notify their handle callbacks exactly once", passed);
            }
            finally
            {
                http.onResponseErrorX?.Dispose();
                http.onResponseErrorX = null;
                HttpNetworkSystem.Token = previousToken;
                Global.productAddress = previousProductAddress;
                UnityEngine.Object.DestroyImmediate(host);
                SingletonLifetime.IsQuitting = wasQuitting;
            }
        }

        private static ShowcaseServer.LegacyHttpRequest LastLegacyRequest(ShowcaseServer server, string route)
        {
            return server.LegacyHttpRequests.Last(req =>
                req.Target.Split('?')[0] == "/legacy-http-check" + route);
        }
    }
}
