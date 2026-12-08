using System;
using System.Collections;
using System.Collections.Generic;
using GGFramework.GGNetwork.Transport;
using UnityEngine;

public enum DemoHttpMethod { Get, Head, Post, Put, Delete, Patch, Merge, Options, Connect, Trace }
public enum DemoHttpRequestState { Initial, Queued, Processing, Finished, Error, Aborted, ConnectionTimedOut, TimedOut }

/// <summary>A request owned by the Demo HTTP or download system.</summary>
public sealed class DemoHttpRequest : IEnumerator
{
    private readonly Dictionary<string, List<string>> headers =
        new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
    private Action abort;

    internal DemoHttpRequest(Uri uri, DemoHttpMethod method)
    {
        Uri = uri;
        MethodType = method;
    }

    public Uri Uri { get; }
    public string Url => Uri.AbsoluteUri;
    public DemoHttpMethod MethodType { get; }
    public DemoHttpRequestState State { get; internal set; }
    public DemoHttpResponse Response { get; internal set; }
    public Exception Exception { get; internal set; }
    public object Tag { get; set; }
    public Action<DemoHttpRequest, DemoHttpResponse> Callback { get; set; }
    public TimeSpan ConnectTimeout { get; set; }
    public TimeSpan Timeout { get; set; }
    public byte[] RawData { get; set; }

    internal string ServiceType { get; set; }

    public void Abort() => abort?.Invoke();

    public void AddHeader(string name, string value)
    {
        if (!headers.TryGetValue(name, out var values))
        {
            values = new List<string>();
            headers.Add(name, values);
        }
        values.Add(value);
    }

    public void SetHeader(string name, string value) => headers[name] = new List<string> { value };

    public string GetFirstHeaderValue(string name) =>
        headers.TryGetValue(name, out var values) ? values[0] : null;

    internal void EnumerateStoredHeaders(Action<string, List<string>> visit)
    {
        foreach (var header in headers)
            visit(header.Key, header.Value);
    }

    internal void Begin(Action abortRequest)
    {
        Response = null;
        Exception = null;
        State = DemoHttpRequestState.Processing;
        abort = abortRequest;
    }

    internal void Publish(DemoHttpRequestState state, DemoHttpResponse response = null, Exception error = null)
    {
        abort = null;
        Response = response;
        Exception = error;
        State = state;
        try
        {
            Callback?.Invoke(this, response);
        }
        catch (Exception callbackError)
        {
            Debug.LogException(callbackError);
        }
    }

    internal void Discard()
    {
        abort = null;
        State = DemoHttpRequestState.Aborted;
    }

    object IEnumerator.Current => null;
    bool IEnumerator.MoveNext() => State < DemoHttpRequestState.Finished;
    void IEnumerator.Reset() => throw new NotSupportedException();
}

/// <summary>HTTP response data retained after the transport releases its native request.</summary>
public sealed class DemoHttpResponse
{
    private readonly RawHttpResponse result;

    internal DemoHttpResponse(RawHttpResponse response) => result = response;

    public int StatusCode => (int)result.StatusCode;
    public string Message => result.Error ?? string.Empty;
    public byte[] Data => result.Bytes;
    public string DataAsText => result.Text;
    public bool IsSuccess => (StatusCode >= 200 && StatusCode < 300) || StatusCode == 304;

    public string GetFirstHeaderValue(string name) => result.Header(name);

    public List<string> GetHeaderValues(string name) =>
        result.Headers.TryGetValue(name, out var value) ? new List<string> { value } : null;

    public bool HasHeader(string name) => result.Headers.ContainsKey(name);
}
