#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using GGFramework.GGClient.Startup;
using UnityEngine;

namespace GGFramework.Demo
{
    // The observer survives both client hosts and checks Unity objects after deferred destruction.
    public sealed class ClientBootRecoveryPlayer : MonoBehaviour
    {
        [Serializable] sealed class Trace
        {
            public string run, unity, graphics;
            public List<Sample> samples = new List<Sample>();
        }

        [Serializable] sealed class Sample
        {
            public string point, state, stage, error, entered, released, responses;
            public int completed, objects, listeners, ownersDestroyed, transfers, staleRejected, cancellations;
        }

        sealed class Audit
        {
            public readonly List<GameObject> Objects = new List<GameObject>();
            public readonly List<string> Released = new List<string>();
            public readonly List<string> Responses = new List<string>();
            public Action Ping;
            public int Destroyed, Transfers, StaleRejected, Cancellations;
        }

        sealed class Lease : IDisposable
        {
            readonly Audit audit;
            readonly GameObject handle;
            readonly string key;

            public Lease(Audit audit, string key, bool subscribe)
            {
                this.audit = audit;
                this.key = key;
                handle = new GameObject(key);
                audit.Objects.Add(handle);
                if (subscribe) audit.Ping += OnPing;
            }

            void OnPing() => audit.Responses.Add(key);

            public void Dispose()
            {
                audit.Ping -= OnPing;
                audit.Released.Add(key);
                UnityEngine.Object.Destroy(handle);
            }
        }

        sealed class Attempt
        {
            public string Id;
            public bool FailLobby;
            public TaskCompletionSource<bool> Gate;
            public readonly List<string> Entered = new List<string>();
        }

        StartupFlow flow;
        StartupHandoff retained;
        Audit audit;
        Attempt current;
        string config;

        ClientBootRecoveryPlayer CreateHost(Audit observer, string path)
        {
            var host = new GameObject("Boot owner").AddComponent<ClientBootRecoveryPlayer>();
            host.audit = observer;
            host.config = path;
            host.flow = new StartupFlow(new[] {
                new StartupStage("config", host.ReadConfig),
                new StartupStage("session", host.Connect),
                new StartupStage("lobby", host.EnterLobby)
            });
            return host;
        }

        Task ReadConfig(StartupContext context)
        {
            current.Entered.Add("config");
            if (File.ReadAllText(config) != "v1") throw new InvalidDataException("Unsupported fixture");
            context.TryOwn(new Lease(audit, current.Id + ".config", false));
            return Task.CompletedTask;
        }

        async Task Connect(StartupContext context)
        {
            // Capture this attempt before suspension. A retry can replace current.
            var attempt = current;
            attempt.Entered.Add("session");
            if (attempt.Gate != null)
            {
                await attempt.Gate.Task;
                if (context.CancellationToken.IsCancellationRequested) audit.Cancellations++;
            }
            if (!context.TryOwn(new Lease(audit, attempt.Id + ".session", true), true))
                audit.StaleRejected++;
        }

        Task EnterLobby(StartupContext context)
        {
            current.Entered.Add("lobby");
            var page = new Lease(audit, current.Id + ".lobby", true);
            if (current.FailLobby)
            {
                // This instance has not yet been registered with StartupFlow.
                page.Dispose();
                throw new InvalidOperationException("Injected lobby failure");
            }
            context.TryOwn(page, true);
            return Task.CompletedTask;
        }

        void OnDestroy()
        {
            if (flow == null) return;
            audit.Destroyed++;
            flow.Dispose();
            retained?.Dispose();
        }

        static void Observe(Trace trace, Audit log, string point, Attempt attempt, StartupStatus status)
        {
            log.Responses.Clear();
            log.Ping?.Invoke();
            trace.samples.Add(new Sample {
                point = point, state = status.State.ToString(), stage = status.Stage ?? "",
                error = status.Error?.GetType().Name ?? "", completed = status.CompletedStages,
                entered = string.Join(",", attempt.Entered), released = string.Join(",", log.Released),
                objects = log.Objects.FindAll(o => o != null).Count,
                listeners = log.Ping?.GetInvocationList().Length ?? 0,
                responses = string.Join(",", log.Responses), ownersDestroyed = log.Destroyed,
                transfers = log.Transfers, staleRejected = log.StaleRejected, cancellations = log.Cancellations
            });
            log.Released.Clear();
        }

        static Task<StartupStatus> Begin(ClientBootRecoveryPlayer host, Attempt attempt)
        {
            host.current = attempt;
            return host.flow.RunAsync();
        }

        IEnumerator Start()
        {
            if (flow != null) yield break; // Host instance. Only the original component drives the test.
            var path = Environment.GetEnvironmentVariable("GG_BOOT_PATH");
            if (!Debug.isDebugBuild || string.IsNullOrEmpty(path)) { Application.Quit(1); yield break; }
            Application.runInBackground = true;
            var trace = new Trace { run = Environment.GetEnvironmentVariable("GG_BOOT_RUN"),
                unity = Application.unityVersion, graphics = SystemInfo.graphicsDeviceType.ToString() };
            var log = new Audit();
            var file = path + ".config";
            File.WriteAllText(file, "unsupported");
            var host = CreateHost(log, file);
            var bad = new Attempt { Id = "1" };
            var result = Begin(host, bad);
            yield return new WaitUntil(() => result.IsCompleted);
            Observe(trace, log, "invalid", bad, result.Result);

            File.WriteAllText(file, "v1");
            var fault = new Attempt { Id = "2", FailLobby = true };
            result = Begin(host, fault);
            yield return new WaitUntil(() => result.IsCompleted);
            yield return null;
            Observe(trace, log, "rollback", fault, result.Result);

            var old = new Attempt { Id = "3", Gate = new TaskCompletionSource<bool>() };
            var suspended = Begin(host, old);
            yield return null;
            Observe(trace, log, "waiting", old, host.flow.Current);
            host.flow.Cancel();
            yield return null;
            Observe(trace, log, "cancel", old, host.flow.Current);

            var retry = new Attempt { Id = "4" };
            result = Begin(host, retry);
            yield return new WaitUntil(() => result.IsCompleted);
            if (host.flow.TryTakeHandoff(result.Result, out host.retained)) log.Transfers++;
            if (host.flow.TryTakeHandoff(result.Result, out _)) log.Transfers++;
            yield return null;
            Observe(trace, log, "ready", retry, result.Result);
            old.Gate.SetResult(true);
            yield return new WaitUntil(() => suspended.IsCompleted);
            yield return null;
            Observe(trace, log, "late", old, suspended.Result);
            var live = host.flow;
            Destroy(host.gameObject);
            yield return null;
            yield return null;
            Observe(trace, log, "exit", retry, live.Current);

            host = CreateHost(log, file);
            var last = new Attempt { Id = "5", Gate = new TaskCompletionSource<bool>() };
            suspended = Begin(host, last);
            yield return null;
            Observe(trace, log, "closing", last, host.flow.Current);
            Destroy(host.gameObject);
            yield return null;
            yield return null;
            last.Gate.SetResult(true);
            yield return new WaitUntil(() => suspended.IsCompleted);
            yield return null;
            Observe(trace, log, "closed", last, suspended.Result);

            File.Delete(file);
            File.WriteAllText(path, JsonUtility.ToJson(trace));
            Application.Quit(0);
        }
    }
}
#endif
