using System;
using System.Collections.Generic;
using System.IO;
using BestHTTP;
using GGFramework.GGNetwork.Transport;

public class DownloadSystem : Singleton<DownloadSystem>
{
    public class RequestItem
    {
        public string Url;
        public string SavePath;
        public Action<float> Progress;
        public Action<int> Total;
        public Action<string> Complete;

        public RequestItem(string url, string savepath, Action<float> progress, Action<int> total, Action<string> complete)
        {
            Url = url;
            SavePath = savepath;
            Progress = progress;
            Total = total;
            Complete = complete;
        }
    }

    public Action<string, string, bool, Action<bool>> onDialog = null;
    public static int FragmentSize = 1024 * 1024;
    public static int DOWNLOAD_SERVER_DATA_COUNT = 0;
    public static int DOWNLOAD_TIMEOUT = 25000;

    private readonly Dictionary<HTTPRequest, FileDownloadClient.DownloadTask> activeRequests =
        new Dictionary<HTTPRequest, FileDownloadClient.DownloadTask>();
    private FileDownloadClient downloads;

    public void Awake()
    {
        int timeoutSeconds = (int)Math.Ceiling(Math.Max(0, DOWNLOAD_TIMEOUT) / 1000d);
        downloads ??= new FileDownloadClient(timeoutSeconds: timeoutSeconds);
    }

    public HTTPRequest RequestDownload(string url, string downloadPath, Action<float> progress, Action<int> total, Action<string> complete)
    {
        // Keep the legacy handle for state, callback and Abort(). The scoped
        // download client owns the actual request and the destination file.
        var request = new HTTPRequest(new Uri(url), HTTPMethods.Get);
        if (!isActiveAndEnabled)
        {
            request.State = HTTPRequestStates.Aborted;
            return request;
        }

        request.State = HTTPRequestStates.Processing;
        request.Callback = (originalRequest, response) => OnRequestFinished(originalRequest, response, downloadPath, complete);
        var task = downloads.Download(request.Uri.AbsoluteUri, downloadPath, progress, total, committedUrl =>
        {
            if (committedUrl == null)
                request.Exception = new IOException("The download did not commit to its destination.");
            FinishRequest(request, committedUrl != null ? HTTPRequestStates.Finished : HTTPRequestStates.Error);
        });
        activeRequests.Add(request, task);
        request.AbortExternalTransport = () => task.Cancel();
        return request;
    }

    public void Update()
    {
        // Transport suppresses completion for cancellation. Notify legacy
        // handle listeners once cleanup has released the destination.
        List<HTTPRequest> cancelled = null;
        foreach (var pair in activeRequests)
        {
            if (pair.Value.IsDone && pair.Value.IsCancellationRequested)
            {
                cancelled ??= new List<HTTPRequest>();
                cancelled.Add(pair.Key);
            }
        }

        if (cancelled == null)
            return;

        foreach (var request in cancelled)
            FinishRequest(request, HTTPRequestStates.Aborted);
    }

    public void ClearDownLoad()
    {
        DownlaodFile.ClearIfCreated();
        CancelDownloads();
    }

    private void OnDisable()
    {
        CancelDownloads();
    }

    public new void OnDestroy()
    {
        downloads?.Dispose();
        base.OnDestroy();
    }

    private void CancelDownloads()
    {
        downloads?.CancelAll();
        Update();
    }

    public void OnRequestFinished(HTTPRequest originalRequest, HTTPResponse response, string downloadPath, Action<string> callback)
    {
        if (originalRequest.State == HTTPRequestStates.Finished && (response == null || response.IsSuccess))
            callback?.Invoke(originalRequest.Uri.ToString());
    }

    private void FinishRequest(HTTPRequest request, HTTPRequestStates state)
    {
        if (!activeRequests.Remove(request))
            return;

        request.AbortExternalTransport = null;
        request.State = state;
        request.CallCallback();
    }
}
