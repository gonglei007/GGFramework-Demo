using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace GGFramework.Demo.Orchestration
{
    // The host owns the workflow lifetime. The optional assembly supplies the implementation.
    public interface IAsyncDemo
    {
        Task<string> PrepareAsync(MonoBehaviour owner, TextAsset source, CancellationToken token);
        Task RunStagesAsync(MonoBehaviour owner, Func<Task>[] stages, CancellationToken token);
        Task RunLimitedAsync(MonoBehaviour owner, int count, int limit,
            Action<int, Action<Exception>> start, CancellationToken token);
        Task LoadAsync(MonoBehaviour owner, Batch batch, CancellationToken token);
    }

    public sealed class Batch
    {
        public const int Limit = 2;
        public readonly string Page;
        public readonly TaskCompletionSource<bool> Release =
            new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Started, Finished, Peak, Late, Writes, UiThread;
        public string[] Results;
        public Func<Func<Task<string>>, Task<string>> Schedule;
        public Func<ResourceRequest, ResourceRequest> Track;
        public string Error;

        public Batch(string page, bool hold)
        {
            Page = page;
            if (!hold) Release.SetResult(true);
        }
    }

#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public static class AsyncDemo
    {
        public static IAsyncDemo Provider { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => Provider = null;
    }
}
