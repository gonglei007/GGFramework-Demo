using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using BestHTTP;
using System.Runtime.CompilerServices;
using SimpleJson;
using System.Text;
using LuaInterface;
using GGFramework;
using GGFramework.GGNetwork.Transport;
using UnityEngine.Networking;

public static class HTTPRequestAdapter
{
    private sealed class ServiceMetadata
    {
        public string Type;
    }

    private static readonly ConditionalWeakTable<HTTPRequest, ServiceMetadata> Services =
        new ConditionalWeakTable<HTTPRequest, ServiceMetadata>();

    public static void SetServiceType(this HTTPRequest request, string serviceType)
    {
        Services.GetValue(request, _ => new ServiceMetadata()).Type = serviceType;
    }

    public static string GetServiceType(this HTTPRequest request)
    {
        if (request == null)
        {
            throw new Exception("Illegal http request!");
        }

        return Services.TryGetValue(request, out var service) ? service.Type : null;
    }
}

/// <summary>
/// 旧 C# 和 ToLua 服务接口。请求由 GGNetwork Transport 发送。
/// </summary>
public class HttpNetworkSystem: Singleton<HttpNetworkSystem>
{
    //TODO: GL - 从服务端获取、更新此参数
    public int HttpConnectTimeout = 8;
    public int HttpRequestTimeout = 10;

    public enum RequestType
    {
        Get,
        Post
    }

    public enum RequsetCallBackType
    {
        NeedRemoveItemsAddCallBack,
        RetryRequestCallback
    }

    public enum ExceptionAction
    {
        Ignore,
        // 忽略。如果回调中会自行处理异常情况，就使用Ignore类型。
        ConfirmRetry,
        // 弹出消息框，等玩家操作。
        AutoRetry,
        // 沿用旧实现，由调用方确认后重试。
        Silence,
        // 静默，只发，无UI响应。
        Tips,
    }

    Dictionary<string, string> serviceUrls = new Dictionary<string, string>();
    public Action<string, string, bool, Action<bool>> onDialog = null;
    public Action<bool> onWaiting = null;
    public Action<int> onResponseError = null;
    public LuaFunction onResponseErrorX = null;

    private readonly Dictionary<HTTPRequest, RawHttpExchange> activeRequests =
        new Dictionary<HTTPRequest, RawHttpExchange>();
    private RawHttpClient client;
    private int lifetime;

    public void Awake()
    {
        client ??= new RawHttpClient();
    }

    private void OnDisable()
    {
        lifetime++;
        StopAllCoroutines();
        foreach (var pair in activeRequests)
        {
            pair.Value.Dispose();
            pair.Key.AbortExternalTransport = null;
            pair.Key.State = HTTPRequestStates.Aborted;
        }
        activeRequests.Clear();
    }

    public new void OnDestroy()
    {
        client?.Dispose();
        base.OnDestroy();
    }

    public void SetServiceUrl(string service, string url) {
        Uri uriResult;
        bool result = Uri.TryCreate(url, UriKind.Absolute, out uriResult)
            && (uriResult.Scheme == Uri.UriSchemeHttp || uriResult.Scheme == Uri.UriSchemeHttps);
        if (!result) {
            string errorMessage = "Illegal URL format!!!Url-" + url;
            GameDebugger.sPushLog(errorMessage);
            throw new Exception(errorMessage);
        }
        serviceUrls[service] = url;
    }

    public string GetServiceUrl(string service) {
        if (!serviceUrls.ContainsKey(service)) {
            return null;
        }
        return serviceUrls[service];
    }

    public List<RequestItem> needRetryItems = new List<RequestItem>();

    private static string token = null;

    public bool windowRequest = false;//是否已有窗口请求，如有，等待玩家操作(不进行自动重连)

    public const float RETRY_TIME_DURATION = 3.0f;

	public float retryTimer = RETRY_TIME_DURATION;

    public static string Token {
        get {
            return token;
        }
        set {
            token = value;
        }
    }

    private void DoSendRequest(HTTPRequest request)
    {
        if (!isActiveAndEnabled || activeRequests.ContainsKey(request))
        {
            return;
        }

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        request.EnumerateStoredHeaders((name, values) =>
        {
            // Unity calculates Content-Length from the byte payload.
            if (!name.Equals("Content-Length", StringComparison.OrdinalIgnoreCase))
            {
                headers[name] = string.Join(", ", values);
            }
        });
        // Transport uses a single overall deadline. Keep the legacy fields
        // and use the connection deadline as a fallback when Timeout is disabled.
        int timeout = (int)(request.Timeout > TimeSpan.Zero
            ? request.Timeout.TotalSeconds : Math.Max(0, request.ConnectTimeout.TotalSeconds));
        var descriptor = new RawHttpRequest(request.Uri.AbsoluteUri,
            request.MethodType.ToString().ToUpperInvariant(), request.RawData, headers, timeout);
        var exchange = client.Create(descriptor);
        activeRequests.Add(request, exchange);
        request.Response = null;
        request.Exception = null;
        request.State = HTTPRequestStates.Processing;
        request.AbortExternalTransport = exchange.Abort;
        StartCoroutine(SendRequest(request, exchange));
        onWaiting?.Invoke(true);
    }

    private IEnumerator SendRequest(HTTPRequest request, RawHttpExchange exchange)
    {
        using (exchange)
        {
            yield return exchange.Send();
        }

        activeRequests.Remove(request);
        request.AbortExternalTransport = null;
        RawHttpResponse result = exchange.Response;
        if (result.Cancelled)
        {
            request.State = HTTPRequestStates.Aborted;
        }
        else if (result.Succeeded || result.Result == UnityWebRequest.Result.ProtocolError || result.StatusCode == 304)
        {
            request.State = HTTPRequestStates.Finished;
            request.Response = new TransportResponse(request, result);
        }
        else
        {
            bool timedOut = result.Error?.IndexOf("timed out", StringComparison.OrdinalIgnoreCase) >= 0 ||
                result.Error?.IndexOf("timeout", StringComparison.OrdinalIgnoreCase) >= 0;
            request.State = timedOut ? HTTPRequestStates.TimedOut : HTTPRequestStates.Error;
            request.Exception = new InvalidOperationException(result.Error);
        }
        request.CallCallback();
    }

    // Keep the response observable through the existing C# handle and Lua binding.
    private sealed class TransportResponse : HTTPResponse
    {
        public TransportResponse(HTTPRequest request, RawHttpResponse response) : base(request, null, false, false)
        {
            StatusCode = (int)response.StatusCode;
            Message = response.Error ?? string.Empty;
            Data = response.Bytes;
            foreach (var header in response.Headers)
            {
                AddHeader(header.Key, header.Value);
            }
        }
    }

    /// <summary>
    /// 此接口为底层接口。建议使用的时候使用应用层的接口，那里会根据接口类型来决定使用哪种异常响应。
    /// </summary>
    /// <param name="httpAddress"></param>
    /// <param name="command"></param>
    /// <param name="paramObject"></param>
    /// <param name="exceptionAction">应用层定义不同的请求接口，根据消息类型（游戏消息、内购消息、流程消息、帐号消息）来决定异常响应类型。</param>
    /// <param name="callback"></param>
    public HTTPRequest PostWebRequest (string httpAddress, string command, JsonObject paramObject, ExceptionAction exceptionAction = ExceptionAction.ConfirmRetry, Action<JsonObject> callback = null)
	{
        Debug.Assert(httpAddress != null && paramObject != null, "Illegal parameters!!!");
        paramObject["__timestamp"] = NetworkUtil.GetTimeStamp();
        paramObject["__sign"] = NetworkUtil.Sign(paramObject, Global.HttpSecretKey) ;
        return PostWebRequest(httpAddress, command, Encoding.UTF8.GetBytes(paramObject.ToString()),
            new Dictionary<string, string> { ["Content-Type"] = "application/json; charset=UTF-8" }, exceptionAction, callback);
    }

    public HTTPRequest PostWebRequest(string httpAddress, string command, string paramString, ExceptionAction exceptionAction = ExceptionAction.ConfirmRetry, Action<JsonObject> callback = null)
    {
        return PostWebRequest(httpAddress, command, Encoding.UTF8.GetBytes(paramString),
            new Dictionary<string, string> { ["Content-Type"] = "application/x-www-form-urlencoded; charset=UTF-8" }, exceptionAction, callback);
    }

    public HTTPRequest PostWebRequest(string httpAddress, string command, WWWForm form, ExceptionAction exceptionAction = ExceptionAction.ConfirmRetry, Action<JsonObject> callback = null)
    {
        return PostWebRequest(httpAddress, command, form.data, form.headers, exceptionAction, callback);
    }

    private HTTPRequest PostWebRequest(string httpAddress, string command, byte[] body,
        Dictionary<string, string> headers, ExceptionAction exceptionAction, Action<JsonObject> callback)
    {
        if (httpAddress == null)
        {
            Debug.LogWarning("http address is null!!!command-" + command);
            return null;
        }

        var request = CreateRequest(httpAddress, command, HTTPMethods.Post, exceptionAction, callback);
        foreach (var header in headers)
        {
            request.AddHeader(header.Key, header.Value);
        }
        request.AddHeader("Content-Length", body.Length.ToString());
        request.RawData = body;
        DoSendRequest(request);
        return request;
    }

    public HTTPRequest GetWebRequest(string httpAddress, string command, ExceptionAction exceptionAction = ExceptionAction.ConfirmRetry, Action<JsonObject> callback = null)
    {
        if (httpAddress == null)
        {
            throw new Exception("Illegal null http address!!!");
        }
        command += "&__timestamp=" + NetworkUtil.GetTimeStamp().ToString();
        command += "&__sign=" + NetworkUtil.Sign(command, Global.HttpSecretKey);
        var request = CreateRequest(httpAddress, command, HTTPMethods.Get, exceptionAction, callback);
        DoSendRequest(request);
        return request;
    }

    private HTTPRequest CreateRequest(string httpAddress, string command, HTTPMethods method,
        ExceptionAction exceptionAction, Action<JsonObject> callback)
    {
        var request = new HTTPRequest(new Uri(new Uri(httpAddress), command), method)
        {
            ConnectTimeout = TimeSpan.FromSeconds(HttpConnectTimeout),
            Timeout = TimeSpan.FromSeconds(HttpRequestTimeout),
            Callback = (originalRequest, response) => OnRequestFinished(originalRequest, response, exceptionAction, callback)
        };
        if (Token != null)
        {
            request.AddHeader("Authorization", "Bearer " + Token);
        }
        request.AddHeader("x-deviceId", Global.GetDeviceUID());
        request.AddHeader("x-channel", Global.GetChannel());
        request.AddHeader("x-version", Global.GetClientVersion());
        return request;
    }

    /// <summary>
    /// 刷新指定类型服务的host。
    /// </summary>
    /// <param name="type"></param>
    private void RefereshServiceHost(string type) {
        if (type == null) {
            return;
        }
        JsonObject paramObject = new JsonObject();
        paramObject["type"] = type;
        PostWebRequest(Global.productAddress, "getService", paramObject, ExceptionAction.Silence, (JsonObject response) => {
            try
            {
                int code = Convert.ToInt32(response["code"]);

                if (NetworkConst.CODE_OK == code)
                {
                    string host = response["address"].ToString();
                    SetServiceUrl(type, host);
                }
            }
            catch (Exception e)
            {
                GameDebugger.sPushLog("Request getServiceList failed!!!" + e.ToString());
            }
        });
    }

    private void TriggerResponseError(int statusCode) {
        if (onResponseError != null) {
            onResponseError(statusCode);
        }
        if (onResponseErrorX != null)
        {
            onResponseErrorX.Call(statusCode);
        }
    }

    private void OnExceptionHandler(HTTPRequest request, string message, ExceptionAction exceptionAction)
    {
        if (exceptionAction == ExceptionAction.AutoRetry || exceptionAction == ExceptionAction.ConfirmRetry)
        {
            RefereshServiceHost(request.GetServiceType());
            int requestLifetime = lifetime;
            bool decided = false;
            onDialog?.Invoke(TextSystem.GetText("server_error"), message, true, retry =>
            {
                if (decided)
                {
                    return;
                }

                decided = true;
                if (retry && this != null && requestLifetime == lifetime)
                {
                    DoSendRequest(request);
                }
            });
        }
        else if (exceptionAction == ExceptionAction.Tips)
        {
            onDialog?.Invoke(TextSystem.GetText("server_error"), message, false, _ => { });
        }
    }

    public void OnRequestFinished(HTTPRequest originalRequest, HTTPResponse response, ExceptionAction exceptionAction, Action<JsonObject> callback)
    {
        onWaiting?.Invoke(false);
        if (originalRequest.State == HTTPRequestStates.Finished && response != null)
        {
            if (response.IsSuccess)
            {
                DeliverResponse(originalRequest, response, callback);
            }
            else
            {
                TriggerResponseError(response.StatusCode);
                OnExceptionHandler(originalRequest, TextSystem.GetText("Error Status Code:\n{0};\n{1};\n{2}.",
                    response.StatusCode.ToString(), response.Message, response.DataAsText), ExceptionAction.ConfirmRetry);
            }
        }
        else if (originalRequest.State == HTTPRequestStates.Error ||
                 originalRequest.State == HTTPRequestStates.ConnectionTimedOut)
        {
            OnExceptionHandler(originalRequest, TextSystem.GetText("Connection Timed Out!"), exceptionAction);
        }
        else if (originalRequest.State == HTTPRequestStates.TimedOut)
        {
            OnExceptionHandler(originalRequest, TextSystem.GetText("Processing the request Timed Out!"), exceptionAction);
        }
    }

    private void DeliverResponse(HTTPRequest request, HTTPResponse response, Action<JsonObject> callback)
    {
        if (callback == null)
        {
            return;
        }

        JsonObject body = null;
        try
        {
            body = SimpleJson.SimpleJson.DeserializeObject<JsonObject>(response.DataAsText);
            int code = Convert.ToInt32(body["code"]);
            if (code != NetworkConst.CODE_OK && onDialog != null)
            {
                onDialog(TextSystem.GetText("server_warning"), body["msg"].ToString(), true, _ => { });
            }
        }
        catch (Exception error)
        {
            OnExceptionHandler(request, TextSystem.GetText("ask-server-developer-to-fix", error.ToString()),
                ExceptionAction.ConfirmRetry);
        }
        finally
        {
            if (body != null)
            {
                callback(body);
            }
        }
    }

    public void PostServiceRequest(string service, string command, JsonObject jsonParams, ExceptionAction exceptionAction = ExceptionAction.ConfirmRetry, Action<JsonObject> callback = null) {
        string url = GetServiceUrl(service);
        if (url == null)
        {
            throw new Exception(string.Format("Illegal service URL!!!service:{0}", service));
        }
        HTTPRequest request = PostWebRequest(url, command, jsonParams, exceptionAction, callback);
        request.SetServiceType(service);
    }

    /// <summary>
    /// 此方法主要是给Lua调用使用的（虽然它支持CS调用）。
    /// </summary>
    /// <param name="service"></param>
    /// <param name="command"></param>
    /// <param name="jsonParams"></param>
    /// <param name="exceptionAction"></param>
    /// <param name="callback"></param>
    public void PostServiceRequest(string service, string command, string jsonParams, ExceptionAction exceptionAction = ExceptionAction.ConfirmRetry, Action<string> callback = null)
    {
        try
        {
            JsonObject jsonObject = SimpleJson.SimpleJson.DeserializeObject<JsonObject>(jsonParams);
            PostServiceRequest(service, command, jsonObject, exceptionAction, (JsonObject responseObject)=> {
                callback?.Invoke(responseObject.ToString());
            });
        }
        catch (Exception e) {
            GameDebugger.sPushLog("Web post error!" + e.ToString());
        }
    }

    /// <summary>
    /// 这个接口是用于给Lua传输数据的。
    /// TODO: GL - 将来要做优化，不要用jsonobject转string，而是直接获得string！！！
    /// </summary>
    /// <param name="service"></param>
    /// <param name="command"></param>
    /// <param name="jsonParams"></param>
    /// <param name="exceptionAction"></param>
    /// <param name="callback"></param>
    public void PostServiceRequestX(string service, string command, string jsonParams, ExceptionAction exceptionAction = ExceptionAction.ConfirmRetry, LuaFunction callback = null)
    {
        Debug.Assert(callback != null, "callback will not be null!!!");
        PostServiceRequest(service, command, jsonParams, exceptionAction, (string response) => {
            callback.Call(response);
        });
    }

    public void GetServiceRequest(string service, string command, ExceptionAction exceptionAction = ExceptionAction.ConfirmRetry, Action<JsonObject> callback = null)
    {
        string url = GetServiceUrl(service);
        if (url == null) {
            throw new Exception(string.Format("Illegal service URL!!!service:{0}", service));
        }

        GetWebRequest(url, command, exceptionAction, callback);
    }

    public void GetServiceRequestX(string service, string command, ExceptionAction exceptionAction = ExceptionAction.ConfirmRetry, LuaFunction callback = null) {
        Debug.Assert(callback != null, "callback will not be null!!!");
        GetServiceRequest(service, command, exceptionAction, (JsonObject response)=> {
            callback.Call(response.ToString());
        });
    }

    /// <summary>
    /// 重复发送http请求(按照斐波那契数列)
    /// </summary>
    /// <param name="deltaTime"></param>
    public void LoopRequest(float deltaTime)
    {
        for (int i = 0; i < needRetryItems.Count; i++)
        {
            needRetryItems[i].retryTime -= deltaTime;
            if (needRetryItems[i].retryTime <= 0.0f)
            {
                //NetworkWaitingMask.ShowMask(false, "httpMask");
                needRetryItems[i].retryNum = (needRetryItems[i].retryNum + 1) % 5;
                //int tempIndex = (needRetryItems[i].retryNum % 5) + 1;// + 1是因为斐波那契数列没有0的选项
                int tempIndex = needRetryItems[i].retryNum;
                needRetryItems[i].retryTime = GetWaitTime(tempIndex);
                //needRetryItems[i].retryNum++;
                if (needRetryItems[i].retryNum % 5 == 0)
                {
                    windowRequest = true;
                }
                else
                {
                    //HttpThread.Instance.AddWebRequest(needRetryItems[i]);
                }
            }
        }
    }

    /// <summary>
    /// 根据调用次数获取等待时间。
    /// </summary>
    /// <param name="callTimes"></param>
    /// <returns></returns>
    float GetWaitTime(int callTimes) { 
        float[] waitTimes = new float[]{1.0f, 2.0f, 3.0f, 5.0f, 5.0f};
        int index = callTimes;
        if (index < 0) {
            index = 0;
        }
        else if (index >= waitTimes.Length) {
            index = waitTimes.Length - 1;
        }
        return waitTimes[index];
    }


	public void Update ()
	{
        //if (needRetryItems != null && needRetryItems.Count > 0)
        //{
        //    if (!windowRequest)
        //    {
        //        LoopRequest(Time.deltaTime);
        //    }
        //}
    }
}
