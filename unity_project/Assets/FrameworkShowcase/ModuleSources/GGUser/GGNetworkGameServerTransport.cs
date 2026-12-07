using System;
using System.Collections;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine.Networking;

namespace GGFramework.GGUser.Auth
{
    /// <summary>Optional adapter using GGNetwork's HTTP driver and its UnityWebRequest backend.</summary>
    public sealed class GGNetworkGameServerTransport : IGameServerTransport
    {
        private readonly HttpRequestDriver driver;
        private readonly SynchronizationContext mainThread;
        private readonly int timeoutSeconds;

        // Call on the Unity main thread while in Play Mode.
        public GGNetworkGameServerTransport(int timeoutSeconds = 10)
        {
            if (timeoutSeconds <= 0) throw new ArgumentOutOfRangeException(nameof(timeoutSeconds));
            mainThread = SynchronizationContext.Current ??
                throw new InvalidOperationException("Construct the adapter on Unity's main thread.");
            driver = HttpRequestDriver.Instance;
            this.timeoutSeconds = timeoutSeconds;
        }

        public async Task<GameServerHttpResponse> PostAsync(Uri uri, string json, string bearerToken, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = new TaskCompletionSource<GameServerHttpResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (cancellationToken.Register(() => result.TrySetCanceled()))
            {
                mainThread.Post(_ =>
                {
                    if (result.Task.IsCompleted) return;
                    if (!driver)
                    {
                        result.TrySetException(new ObjectDisposedException(nameof(HttpRequestDriver)));
                        return;
                    }
                    try { driver.StartCoroutineSafe(Send(uri, json, bearerToken, cancellationToken, result)); }
                    catch (Exception error) { result.TrySetException(error); }
                }, null);
                return await result.Task.ConfigureAwait(false);
            }
        }

        private IEnumerator Send(Uri uri, string json, string bearer, CancellationToken token,
            TaskCompletionSource<GameServerHttpResponse> result)
        {
            using (var request = new UnityWebRequest(uri, UnityWebRequest.kHttpVerbPOST))
            {
                UnityWebRequestAsyncOperation pending;
                try
                {
                    request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                    request.downloadHandler = new DownloadHandlerBuffer();
                    request.SetRequestHeader("Content-Type", "application/json; charset=utf-8");
                    if (bearer != null) request.SetRequestHeader("Authorization", "Bearer " + bearer);
                    request.timeout = timeoutSeconds;
                    request.redirectLimit = 0;
                    pending = request.SendWebRequest();
                }
                catch (Exception error)
                {
                    result.TrySetException(error);
                    yield break;
                }
                while (!pending.isDone)
                {
                    if (token.IsCancellationRequested)
                    {
                        request.Abort();
                        yield break;
                    }
                    yield return null;
                }
                if (token.IsCancellationRequested) yield break;
                if (request.responseCode <= 0)
                    result.TrySetException(new IOException("No HTTP response was received from the game server."));
                else
                    result.TrySetResult(new GameServerHttpResponse((int)request.responseCode, request.downloadHandler.text));
            }
        }
    }
}
