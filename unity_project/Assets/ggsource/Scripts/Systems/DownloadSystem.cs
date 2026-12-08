using System;
using System.Collections.Generic;
using System.IO;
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

    private readonly Dictionary<DemoHttpRequest, FileDownloadClient.DownloadTask> activeRequests =
        new Dictionary<DemoHttpRequest, FileDownloadClient.DownloadTask>();
    private FileDownloadClient downloads;

    public void Awake()
    {
        int timeoutSeconds = (int)Math.Ceiling(Math.Max(0, DOWNLOAD_TIMEOUT) / 1000d);
        downloads ??= new FileDownloadClient(timeoutSeconds: timeoutSeconds);
    }

    public DemoHttpRequest RequestDownload(string url, string downloadPath, Action<float> progress, Action<int> total, Action<string> complete)
    {
        // Keep the legacy handle for state, callback and Abort(). The scoped
        // download client owns the actual request and the destination file.
        var request = new DemoHttpRequest(new Uri(url), DemoHttpMethod.Get);
        if (!isActiveAndEnabled)
        {
            request.Discard();
            return request;
        }

        request.Callback = (originalRequest, response) => OnRequestFinished(originalRequest, response, downloadPath, complete);
        var task = downloads.Download(request.Uri.AbsoluteUri, downloadPath, progress, total, committedUrl =>
        {
            FinishRequest(request, committedUrl != null ? DemoHttpRequestState.Finished : DemoHttpRequestState.Error);
        });
        activeRequests.Add(request, task);
        request.Begin(() => task.Cancel());
        if (task.IsDone && !task.IsCancellationRequested)
            FinishRequest(request, DemoHttpRequestState.Error);
        return request;
    }

    public void Update()
    {
        // Transport suppresses completion for cancellation. Notify legacy
        // handle listeners once cleanup has released the destination.
        List<DemoHttpRequest> cancelled = null;
        foreach (var pair in activeRequests)
        {
            if (pair.Value.IsDone && pair.Value.IsCancellationRequested)
            {
                cancelled ??= new List<DemoHttpRequest>();
                cancelled.Add(pair.Key);
            }
        }

        if (cancelled == null)
            return;

        foreach (var request in cancelled)
            FinishRequest(request, DemoHttpRequestState.Aborted);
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

    public void OnRequestFinished(DemoHttpRequest originalRequest, DemoHttpResponse response, string downloadPath, Action<string> callback)
    {
        if (originalRequest.State == DemoHttpRequestState.Finished && (response == null || response.IsSuccess))
            callback?.Invoke(originalRequest.Uri.ToString());
    }

    private void FinishRequest(DemoHttpRequest request, DemoHttpRequestState state)
    {
        if (!activeRequests.Remove(request))
            return;

        request.Publish(state, error: state == DemoHttpRequestState.Error
            ? new IOException("The download did not commit to its destination.") : null);
    }
}
