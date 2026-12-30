using System;
using System.Threading;
using System.Threading.Tasks;
using CsAsync;
using CsAsync.Unity;
using UnityEngine;
using BatchRunner = CsAsync.Parallel;

namespace GGFramework.Demo.Orchestration
{
    internal sealed class CsAsyncDemo : IAsyncDemo
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install() => AsyncDemo.Provider = new CsAsyncDemo();

        [Serializable]
        private sealed class Config
        {
            public string title = "";
            public int startingCoins = 0;
        }

        public async Task<string> PrepareAsync(MonoBehaviour owner, TextAsset source, CancellationToken token)
        {
            using var flow = UnityFlow.For(owner, token);
            string json = null, summary = null;
            Config config = null;
            var steps = new Waterfall();
            steps.AddTask(flow.Step(() =>
            {
                json = source.text;
                summary = "读取 Config";
            }));
            steps.AddTask((Action<Exception> done) =>
            {
                // JsonUtility can parse a plain string on a worker. Never touch a Unity object here.
                config = JsonUtility.FromJson<Config>(json);
                if (config == null || string.IsNullOrEmpty(config.title) || config.startingCoins < 0)
                    throw new FormatException("Invalid showcase config");
                summary += " → 校验初始金币";
                done(null);
            });
            steps.AddTask(flow.Step(() => summary += $" → 准备大厅 · {config.title} / {config.startingCoins}"));
            await steps.RunAsync(flow.Token);
            flow.Token.ThrowIfCancellationRequested();
            return summary;
        }

        public async Task RunStagesAsync(MonoBehaviour owner, Func<Task>[] stages, CancellationToken token)
        {
            using var flow = UnityFlow.For(owner, token);
            var sequence = new Waterfall();
            foreach (var stage in stages)
                sequence.AddTask((Action<Exception> done) => _ = DispatchAsync(stage, done));

            // A cancelled caller must still drain the active writer before the host
            // releases its directory lease. Do not race the callback with RunAsync(ct).
            await sequence.RunAsync();
            flow.Token.ThrowIfCancellationRequested();

            async Task DispatchAsync(Func<Task> stage, Action<Exception> done)
            {
                try
                {
                    var pending = await flow.InvokeAsync<Task>(stage).ConfigureAwait(false);
                    await pending.ConfigureAwait(false);
                }
                catch (Exception error) { done(error); return; }
                done(null);
            }
        }

        public async Task RunLimitedAsync(MonoBehaviour owner, int count, int limit,
            Action<int, Action<Exception>> start, CancellationToken token)
        {
            using var flow = UnityFlow.For(owner, token);
            var runner = new BatchRunner(new CsAsync.ParallelOptions { MaxConcurrency = limit });
            for (int i = 0; i < count; i++)
            {
                int index = i;
                runner.AddTask(done => _ = DispatchAsync(index, done));
            }
            await runner.RunAsync(flow.Token);

            // Keep the worker slot until the main-thread loader calls done, not just until dispatch.
            async Task DispatchAsync(int index, Action<Exception> done)
            {
                try { await flow.InvokeAsync(() => start(index, done)).ConfigureAwait(false); }
                catch (Exception error) { done(error); }
            }
        }

        public async Task LoadAsync(MonoBehaviour owner, Batch batch, CancellationToken token)
        {
            using var flow = UnityFlow.For(owner, token);
            var names = new[] { "Navigation" + batch.Page, "Config", "StartupSettings", "EffectRecipes" };
            var jobs = new Action<Action<Exception, string>>[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                string key = names[i];
                jobs[i] = done => _ = LoadOneAsync(key, batch, flow, done);
            }
            var results = await BatchRunner.CollectAsync<string>(jobs,
                new CsAsync.ParallelOptions { MaxConcurrency = Batch.Limit }, flow.Token).ConfigureAwait(false);

            // Only this main-thread dispatch publishes the batch to the visible panel.
            await flow.InvokeAsync(() =>
            {
                batch.UiThread = Thread.CurrentThread.ManagedThreadId;
                batch.Results = results;
                batch.Writes++;
            });
        }

        private static async Task LoadOneAsync(string key, Batch batch, UnityFlow flow, Action<Exception, string> done)
        {
            try
            {
                var token = flow.Token;
                var pending = await flow.InvokeAsync(() => batch.Schedule(async () =>
                {
                    string text = await ReadAsync(key, batch);
                    await batch.Release.Task;
                    await Task.Delay(350);
                    if (token.IsCancellationRequested) Interlocked.Increment(ref batch.Late);
                    else batch.Finished++;
                    return text;
                })).ConfigureAwait(false);
                done(null, await pending.ConfigureAwait(false));
            }
            catch (Exception error) { done(error, null); }
        }

        private static Task<string> ReadAsync(string key, Batch batch)
        {
            var result = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            var request = batch.Track(Resources.LoadAsync<TextAsset>("FrameworkShowcase/" + key));
            batch.Started++;
            batch.Peak = Math.Max(batch.Peak, batch.Started - batch.Finished);
            request.completed += _ =>
            {
                try
                {
                    var asset = request.asset as TextAsset;
                    if (!asset) throw new InvalidOperationException("Missing text resource: " + key);
                    result.TrySetResult(key.StartsWith("Navigation", StringComparison.Ordinal)
                        ? asset.text.Trim() : $"{key} · {asset.text.Length} 字符");
                }
                catch (Exception error) { result.TrySetException(error); }
            };
            return result.Task;
        }
    }
}
