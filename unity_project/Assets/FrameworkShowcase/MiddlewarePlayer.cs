#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using GGFramework.GGUser.Channels;
using UnityEngine;

namespace GGFramework.Demo
{
    public sealed class MiddlewarePlayer : MonoBehaviour
    {
        [Serializable]
        sealed class Trial
        {
            public string exitAt, previousEvents, events, identity;
            public int starts, logins, previousStarts, previousLogins, disposed, destroyed, posted, pumped, queued;
            public bool busyRejected, failedCleanly, retryIsolated, lateIsolated, duplicateIsolated;
            public bool workers = true, ownerOnly, closed, detached;
        }

        [Serializable]
        sealed class Trace
        {
            public string run, unity, graphics;
            public List<Trial> trials = new List<Trial>();
        }

        readonly ConcurrentQueue<Action> pending = new ConcurrentQueue<Action>();
        readonly Trace trace = new Trace();
        Trial trial;
        int owner;

        // The worker never calls Unity or the channel session. Use explicit drain points
        // to make delivery after destruction deterministic without using a timing race.
        IEnumerator Post(Action result)
        {
            var worker = Task.Run(() =>
            {
                pending.Enqueue(result);
                return Thread.CurrentThread.ManagedThreadId;
            });
            while (!worker.IsCompleted) yield return null;
            trial.workers &= worker.Result != owner;
            trial.posted++;
        }

        void Pump()
        {
            if (Thread.CurrentThread.ManagedThreadId != owner || !pending.TryDequeue(out var result))
                throw new InvalidOperationException("Missing callback or wrong owner");
            trial.pumped++;
            result();
        }

        MiddlewareHost Open()
        {
            var host = new GameObject("Channel host").AddComponent<MiddlewareHost>();
            host.OnClosed = () => trial.destroyed++;
            return host;
        }

        static bool Closed(ChannelSdkSession session) =>
            session.State == ChannelSdkState.Closed && !session.IsBusy && session.Identity == null;

        static bool Detached(DeferredChannel sdk) => sdk.InitResult == null && sdk.LoginResult == null;

        IEnumerator Exercise(bool exitDuringLogin)
        {
            trial = new Trial();
            trace.trials.Add(trial);
            var old = Open();
            var previous = old.Session;
            var retired = old.Adapter;
            previous.Login(); // Cold login initializes first.
            var oldInit = retired.InitResult;
            if (exitDuringLogin)
            {
                yield return Post(() => oldInit(true, null));
                Pump();
                var oldLogin = retired.LoginResult;
                yield return Post(() => oldLogin(new ChannelIdentity("retired"), null));
            }
            else yield return Post(() => oldInit(true, null));
            trial.exitAt = previous.State.ToString();
            trial.previousEvents = old.Events;
            trial.ownerOnly = old.OwnerOnly;
            Destroy(old.gameObject);
            yield return null;
            trial.closed = !old && Closed(previous) && retired.Disposals == 1;

            var host = Open();
            var session = host.Session;
            var sdk = host.Adapter;
            session.Initialize();
            trial.busyRejected = !session.Initialize() && !session.Login();
            var failed = sdk.InitResult;
            if (!exitDuringLogin)
            {
                Pump(); // Old initialization arrives during the replacement's initialization.
                trial.lateIsolated = Closed(previous) && session.State == ChannelSdkState.Initializing
                    && session.IsBusy && host.Events == "";
            }

            // In the second trial a login from the retired host is waiting. Deliver the
            // current initialization directly on the owner thread before draining it.
            failed(false, "offline");
            trial.failedCleanly = !session.IsBusy && session.State == ChannelSdkState.Uninitialized
                && session.Identity == null && sdk.Logins == 0;
            session.Login();
            var retried = sdk.InitResult;
            failed(true, null);
            trial.retryIsolated = session.State == ChannelSdkState.Initializing && session.IsBusy
                && host.Events == "InitializationFailed" && sdk.Logins == 0;
            retried(true, null);
            if (exitDuringLogin)
            {
                Pump();
                trial.lateIsolated = Closed(previous) && session.State == ChannelSdkState.LoggingIn
                    && session.IsBusy && session.Identity == null && host.Events == "InitializationFailed,Initialized";
            }

            var login = sdk.LoginResult;
            yield return Post(() => login(new ChannelIdentity("current"), null));
            Pump();
            var accepted = session.Identity;
            yield return Post(() => login(new ChannelIdentity("duplicate"), null));
            Pump();
            trial.identity = session.Identity?.UserId;
            trial.duplicateIsolated = session.State == ChannelSdkState.LoggedIn && !session.IsBusy
                && trial.identity == "current" && ReferenceEquals(session.Identity, accepted);
            trial.events = host.Events;
            trial.ownerOnly &= host.OwnerOnly;

            // Keep an already queued notification across final teardown as well.
            yield return Post(() => login(new ChannelIdentity("after-close"), null));
            Destroy(host.gameObject);
            yield return null;
            trial.closed &= !host && Closed(session) && sdk.Disposals == 1;
            Pump();
            previous.Dispose();
            session.Dispose();
            trial.closed &= Closed(previous) && Closed(session);
            trial.detached = Detached(sdk) && Detached(retired);
            trial.queued = pending.Count;
            trial.previousStarts = retired.Starts;
            trial.previousLogins = retired.Logins;
            trial.starts = sdk.Starts;
            trial.logins = sdk.Logins;
            trial.disposed = retired.Disposals + sdk.Disposals;
        }

        IEnumerator Start()
        {
            if (!Debug.isDebugBuild) { Application.Quit(1); yield break; }
            owner = Thread.CurrentThread.ManagedThreadId;
            Application.runInBackground = true;
            trace.run = Environment.GetEnvironmentVariable("GG_MIDDLEWARE_RUN");
            trace.unity = Application.unityVersion;
            trace.graphics = SystemInfo.graphicsDeviceType.ToString();
            yield return Exercise(false);
            yield return Exercise(true);
            File.WriteAllText(Environment.GetEnvironmentVariable("GG_MIDDLEWARE_PATH"), JsonUtility.ToJson(trace));
            Application.Quit(0);
        }
    }
}
#endif
