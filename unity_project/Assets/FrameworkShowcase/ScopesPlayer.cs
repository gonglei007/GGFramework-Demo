#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using GGFramework.GGClient.Runtime;
using UnityEngine;

namespace GGFramework.Demo
{
    public sealed class ScopesPlayer : MonoBehaviour
    {
        [Serializable] sealed class Trace
        {
            public string run, unity, graphics;
            public List<Trial> trials = new List<Trial>();
        }

        [Serializable] sealed class Trial
        {
            public string first, second, firstResult, secondResult, order = "";
            public int memoryReads, fileReads, rejected, ignored, errors, releases;
            public bool isolated, replaced, invalidated, stopped;
            public List<Sample> samples = new List<Sample>();
        }

        [Serializable] sealed class Sample
        {
            public string stage, displayed;
            public int listeners, objects, left, right, next;
        }

        // Only opening the stream varies. Parsing, ownership and error semantics are shared.
        interface ISource
        {
            string Name { get; }
            Stream Open();
        }

        sealed class MemorySource : ISource
        {
            readonly byte[] bytes;
            readonly Trial trial;
            public MemorySource(byte[] bytes, Trial trial) { this.bytes = bytes; this.trial = trial; }
            public string Name => "memory";
            public Stream Open() { trial.memoryReads++; return new MemoryStream(bytes, false); }
        }

        sealed class FileSource : ISource
        {
            readonly string path;
            readonly Trial trial;
            public FileSource(string path, Trial trial) { this.path = path; this.trial = trial; }
            public string Name => "file";
            public Stream Open() { trial.fileReads++; return File.OpenRead(path); }
        }

        static string Load(ISource source, string version)
        {
            using var reader = new StreamReader(source.Open(), Encoding.UTF8);
            if (reader.ReadLine() != version) throw new InvalidDataException("Version mismatch");
            var id = reader.ReadLine();
            var icon = reader.ReadLine();
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(icon) || reader.ReadLine() != null)
                throw new InvalidDataException("Invalid skill");
            return id + "/" + icon;
        }

        static string ExerciseLoader(ISource source, Trial trial)
        {
            var skill = Load(source, "v2");
            try { Load(source, "v1"); }
            catch (InvalidDataException e) when (e.Message == "Version mismatch") { trial.rejected++; }
            return skill;
        }

        sealed class Bus
        {
            public Action Signal;
            public void Publish() => Signal?.Invoke();
        }

        sealed class Page : IDisposable
        {
            readonly Bus bus;
            readonly Trial trial;
            public readonly GameObject View;
            public readonly ClientScope Scope;
            public int Hits;
            public Page(IClientContext owner, string name, Bus bus, Trial trial)
            {
                this.trial = trial;
                this.bus = bus;
                Scope = owner.CreateChild(name);
                View = new GameObject(name);
                Scope.Own(this);
                bus.Signal += Deliver;
            }

            public void Deliver()
            {
                if (!Scope.Token.IsCurrent) { trial.ignored++; return; }
                Hits++;
            }

            public void Dispose()
            {
                trial.order += Scope.Name + ",";
                trial.releases++;
                bus.Signal -= Deliver;
                UnityEngine.Object.Destroy(View);
            }
        }

        sealed class CleanupFault : Exception { }

        static void Observe(Trial trial, string stage, Bus bus, Page left, Page right, Page next)
        {
            bus.Publish();
            trial.samples.Add(new Sample {
                stage = stage, displayed = left.View ? left.View.name : next != null && next.View ? next.View.name : "",
                listeners = bus.Signal?.GetInvocationList().Length ?? 0,
                objects = (left.View ? 1 : 0) + (right.View ? 1 : 0) + (next != null && next.View ? 1 : 0),
                left = left.Hits, right = right.Hits, next = next?.Hits ?? 0
            });
        }

        static IEnumerator Exercise(string path, bool fault, Trace trace)
        {
            var trial = new Trial();
            var bytes = Encoding.UTF8.GetBytes("v2\nfire\nflame");
            File.WriteAllBytes(path, bytes);
            ISource memory = new MemorySource(bytes, trial);
            ISource file = new FileSource(path, trial);
            ISource first = fault ? file : memory, second = fault ? memory : file;
            trial.first = first.Name;
            trial.second = second.Name;
            var bus = new Bus();
            IClientContext module = null;
            using var client = new GameClient().Use("Skills", owner =>
            {
                module = owner;
                owner.Defer("module", () => trial.order += "module");
                return Task.CompletedTask;
            });
            var start = client.StartAsync();
            while (!start.IsCompleted) yield return null;
            start.GetAwaiter().GetResult();
            var old = client.SessionContext;
            trial.firstResult = ExerciseLoader(first, trial);
            var left = new Page(old, "left", bus, trial);
            left.View.name = trial.firstResult;
            var right = new Page(old, "right", bus, trial);
            Action late = left.Deliver;
            Observe(trial, "open", bus, left, right, null);

            left.Scope.Dispose();
            left.Scope.Dispose();
            yield return null;
            late();
            trial.isolated = left.Scope.Cancellation.IsCancellationRequested && !left.Scope.IsCurrent &&
                             right.Scope.IsCurrent && old.IsCurrent && module.IsCurrent;
            Observe(trial, "close", bus, left, right, null);

            client.ReplaceSession();
            var current = client.SessionContext;
            trial.secondResult = ExerciseLoader(second, trial);
            var next = new Page(current, "left", bus, trial);
            next.View.name = trial.secondResult;
            yield return null;
            right.Deliver();
            trial.replaced = !old.IsCurrent && old.Cancellation.IsCancellationRequested &&
                             !right.Scope.IsCurrent && current.IsCurrent && module.IsCurrent;
            Observe(trial, "replace", bus, left, right, next);

            next.Scope.Defer("guard", () =>
            {
                trial.invalidated = !module.IsCurrent && !current.IsCurrent && !next.Scope.IsCurrent;
                trial.order += "guard,";
                if (fault) throw new CleanupFault();
            });
            try { client.Stop(); }
            catch (AggregateException e) when (e.InnerExceptions.Count == 1 &&
                                              e.InnerExceptions[0].InnerException is CleanupFault)
            {
                trial.errors = e.InnerExceptions.Count;
            }
            client.Stop();
            yield return null;
            next.Deliver();
            trial.stopped = client.State == ClientState.Stopped && client.StartedCount == 0 &&
                            client.SessionContext == null && client.RootContext == null &&
                            (fault ? client.LastError is AggregateException : client.LastError == null);
            Observe(trial, "stop", bus, left, right, next);
            // A leaked stream would prevent exclusive reopening on Windows.
            using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
            File.Delete(path);
            trace.trials.Add(trial);
        }

        IEnumerator Start()
        {
            if (!Debug.isDebugBuild) { Application.Quit(1); yield break; }
            Application.runInBackground = true;
            var path = Environment.GetEnvironmentVariable("GG_SCOPES_PATH");
            if (string.IsNullOrEmpty(path)) { Application.Quit(1); yield break; }
            var trace = new Trace { run = Environment.GetEnvironmentVariable("GG_SCOPES_RUN"),
                unity = Application.unityVersion, graphics = SystemInfo.graphicsDeviceType.ToString() };
            yield return Exercise(path + ".skill", false, trace);
            yield return Exercise(path + ".skill", true, trace);
            File.WriteAllText(path, JsonUtility.ToJson(trace));
            Application.Quit(0);
        }
    }
}
#endif
