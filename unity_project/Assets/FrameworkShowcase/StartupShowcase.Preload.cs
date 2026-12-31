using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using GGFramework.Demo.Orchestration;
using GGFramework.GGClient.Startup;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GGFramework.Demo
{
    public sealed partial class StartupShowcase
    {
        private int preloadLimit = 2;
        private string missingNext;
        private bool pauseNext;

        private async Task PreloadAsync(Request request, StartupContext context)
        {
            var batch = request.Batch = new LobbyPreload(request.Limit, request.Missing, request.PauseAfter, request.Update?.Shop);
            if (!context.TryOwn(batch, transferOnSuccess: true)) throw new OperationCanceledException();
            await batch.RunAsync(this, context);
            if (!context.IsCurrent || request != current) throw new OperationCanceledException();
            request.Published.Preload = batch;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private void DrawPreload()
        {
            if (current?.Batch is LobbyPreload batch)
            {
                GUILayout.Label($"{batch.Summary} · running {batch.Running}");
                var bar = GUILayoutUtility.GetRect(1, 8, GUILayout.ExpandWidth(true));
                GUI.Box(bar, GUIContent.none);
                bar.width *= batch.Progress;
                GUI.DrawTexture(bar, Texture2D.whiteTexture, ScaleMode.StretchToFill, false, 0,
                    new Color(.23f, .8f, .71f), 0, 0);
                GUILayout.Label(batch.Details);
                if (batch.Paused && GUILayout.Button("Resume preload")) batch.Resume();
            }
            GUILayout.BeginHorizontal();
            GUILayout.Label("Next start · limit");
            foreach (int limit in new[] { 1, 2, 4 })
                if (GUILayout.Toggle(preloadLimit == limit, limit.ToString(), GUI.skin.button)) preloadLimit = limit;
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            int injection = GUILayout.Toolbar(missingNext == null ? 0 : missingNext == LobbyPreload.Home ? 1 : 2,
                new[] { "Normal", "Fail home once", "Skip shop once" });
            missingNext = injection == 1 ? LobbyPreload.Home : injection == 2 ? LobbyPreload.Shop : null;
            pauseNext = GUILayout.Toggle(pauseNext, "Hold after 2");
            GUILayout.EndHorizontal();
        }

#endif
        private static void VerifyPreloadHandoff(Request request, FrameworkShowcase lobby, List<string> rows)
        {
            var batch = request.Batch;
            Require(batch.Completed == 5 && batch.Started == 5 && batch.Holds == 5 && batch.Peak <= 2 &&
                batch.Progress == 1 && batch.Running == 0,
                AsyncDemo.Provider == null ? "Preload Coroutine delivers all five lobby resources" :
                    "Preload CsAsync delivers all five lobby resources", rows);
            Require(ReferenceEquals(lobby.StartupData.Preload, batch) &&
                lobby.PageLoadedContent == batch.Borrow(LobbyPreload.Home).text.Trim() &&
                ReferenceEquals(lobby.Catalog, batch.Products.Current) && lobby.UsesRecipes(batch.Recipes),
                "Preload Lobby reuses home shop and effect data without a second read", rows);
            lobby.OpenInventory();
            Require(lobby.PageLoadedContent == batch.Borrow(LobbyPreload.Inventory).text.Trim(),
                "Preload Inventory borrows the handed off page", rows);
            lobby.Back();
        }

        private async Task VerifyPreloadsAsync(List<string> rows)
        {
            var failed = new Request(Mode.Normal) { Limit = 1, Missing = LobbyPreload.Home };
            var failure = await Begin(failed);
            Require(failure.State == StartupState.Failed && failure.Stage == "Preload lobby resources" &&
                failed.Batch.Peak == 1 && failed.Batch.Started == 2 && failed.Batch.IsDisposed &&
                failed.Batch.Holds == 0 && failed.Prepared.IsDisposed && !flow.TryTakeHandoff(failure, out _),
                "Preload Required failure stops serial startup and releases partial data", rows);

            var degraded = new Request(Mode.Normal) { Limit = 4, Missing = LobbyPreload.Shop, PauseAfter = 0 };
            var running = Begin(degraded);
            await WaitForPreloadAsync(degraded, running);
            degraded.Batch.Resume();
            var result = await running;
            var (scene, lobby) = await LoadLobbyAsync(degraded, result);
            try
            {
                Require(degraded.Batch.Peak == 4 && degraded.Batch.Completed == 5 && degraded.Batch.Holds == 4 &&
                    degraded.Batch.Borrow(LobbyPreload.Shop) == null && lobby.Catalog == null &&
                    lobby.StartupData.Preload == degraded.Batch && lobby.CurrentPage.Name == "Home",
                    "Preload Retry reaches lobby with four slots and optional failure", rows);
                lobby.SelectShowcaseTab(FrameworkShowcase.ShopTab);
                Require(lobby.Catalog?.Version == (degraded.Update == null ? "V1" : "V2") &&
                    degraded.Batch.Holds == 4,
                    "Preload Deferred shop recovers on demand", rows);
            }
            finally { await SceneManager.UnloadSceneAsync(scene); }

            var old = new Request(Mode.Normal) { PauseAfter = 2 };
            var pending = Begin(old);
            await WaitForPreloadAsync(old, pending);
            var batch = old.Batch;
#if !GG_DEMO_NO_DIAGNOSTICS
            var snapshot = CaptureDiagnostics();
            Require(snapshot.Startup && snapshot.Phase == "Preload lobby resources" &&
                snapshot.Preloaded == 2 && batch.Holds == 2 && snapshot.Started < snapshot.Total,
                "Diagnostics startup reads the active preload stage without extra holds", rows);
#endif
            Require(batch.Completed == 2 && batch.Holds == 2 && batch.Peak == 2 && batch.Started == 4 &&
                batch.Running == 2 && Mathf.Approximately(batch.Progress, .4f),
                "Preload Progress counts delivery and reserves two pending slots", rows);
            var copy = batch.Borrow(LobbyPreload.Config) ?? batch.Borrow(LobbyPreload.Home);
            if (!copy) throw new InvalidOperationException("Missing partial preload copy.");
            batch.HoldLateForTest = true;
            CancelCurrent();
            var cancelled = await pending;
            Require(cancelled.State == StartupState.Cancelled && batch.IsDisposed && batch.Holds == 0 &&
                old.Prepared.IsDisposed && old.Prepared.Preload == null && !flow.TryTakeHandoff(cancelled, out _),
                "Preload Cancel drops all holds and leaves queued work unstarted", rows);

            var fresh = new Request(Mode.Normal) { PauseAfter = 2 };
            var retry = Begin(fresh);
            await WaitForPreloadAsync(fresh, retry);
            batch.Resume();
            float until = Time.realtimeSinceStartup + 10;
            while (batch.Ignored < 2 && Time.realtimeSinceStartup < until) await Awaitable.NextFrameAsync();
            Require(!copy && batch.Ignored == 2 && batch.Started == 4 && batch.Completed == 2 &&
                fresh.Batch.Completed == 2 && fresh.Batch.Holds == 2 && !retry.IsCompleted &&
                fresh.Published.Preload == null && flow.Current.State == StartupState.Running,
                "Preload Two late callbacks cannot publish or advance the retry", rows);
            fresh.Batch.Resume();
            var success = await retry;
            (scene, lobby) = await LoadLobbyAsync(fresh, success);
            var home = fresh.Batch.Borrow(LobbyPreload.Home);
            Require(home && lobby.StartupData.Preload == fresh.Batch && fresh.Batch.Holds == 5 &&
                !flow.TryTakeHandoff(success, out _), "Preload Only the fresh attempt transfers once", rows);
            await SceneManager.UnloadSceneAsync(scene);
            await Awaitable.NextFrameAsync();
            Require(fresh.Batch.IsDisposed && fresh.Batch.Holds == 0 && !home,
                "Preload Lobby unload releases all transferred copies", rows);
        }

        private static async Task WaitForPreloadAsync(Request request, Task<StartupStatus> attempt)
        {
            float until = Time.realtimeSinceStartup + 30;
            while (request.Batch?.Started != 4 && !attempt.IsCompleted && Time.realtimeSinceStartup < until)
                await Awaitable.NextFrameAsync();
            if (request.Batch?.Started != 4) throw new InvalidOperationException("Preload did not reach the delivery gate.");
        }
    }
}
