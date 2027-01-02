using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using GGFramework.GGUser.Channels;
using GGFramework.GGResource.Groups;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        internal IEnumerator VerifyInventoryReopen(List<string> passed)
        {
            var badge = SharedBadge;
            int holds = badge.HoldCount, applied = PageResultsApplied, ignored = PageResultsIgnored;
            OpenInventory();
            var oldCard = VisiblePageCard;
            var oldToken = pageGeneration.Capture();
            var oldLoad = StartPageLoad("Inventory");
            Back();
            bool returned = oldCard.HoldCount == 0 && badge.HoldCount == holds;
            OpenInventory();
            var current = VisiblePageCard;
            var token = pageGeneration.Capture();
            var load = StartPageLoad("Inventory");
            yield return load;
            ApplyPageLoad("Inventory", token, load.asset as TextAsset);
            string content = PageLoadedContent;
            // Both requests have the same path and page name. Only the generation differs.
            yield return oldLoad;
            ApplyPageLoad("Inventory", oldToken, oldLoad.asset as TextAsset);
            yield return null;
            ShowcaseSmoke.Check(returned && !oldCard.Asset && current.HoldCount == 1 &&
                ReferenceEquals(current, VisiblePageCard) && CurrentPage.Name == "Inventory" &&
                content.StartsWith("Inventory", StringComparison.Ordinal) && PageLoadedContent == content &&
                PageResultsApplied == applied + 1 && PageResultsIgnored == ignored + 1 &&
                ReferenceEquals(badge, SharedBadge) && badge.Asset && badge.HoldCount == holds,
                "Scope reopening Inventory rejects its own stale load and restores holds", passed);
            Back();
        }
    }

    /// <summary>Runs against the real scene and APIs in Play Mode, without clicking GUI controls.</summary>
    public static partial class ShowcaseSmoke
    {
        internal static void Check(bool value, string name, List<string> passed)
        {
            if (!value) throw new Exception("FAIL: " + name);
            passed.Add("PASS: " + name);
            Debug.Log("[Showcase smoke] PASS: " + name);
        }

        private static void CheckLegacyGroups(List<string> passed)
        {
            const ResourceTag tag = ResourceTag.Other;
            using var groups = new ResourceGroups((_, _, _, done) => done(null));
            int cancelled = 0, legacy = 0;
            var wait = groups.AcquireAsset("old", tag, "icon", _ => cancelled++);
            // Compatibility probe only. Production callers use AcquireAsset and ListenAsset.
#pragma warning disable CS0618
            using var listener = groups.Listen("old", tag, "icon", _ => legacy++, retain: true);
#pragma warning restore CS0618
            wait.Dispose();
            wait.Dispose();
            var entry = groups.RegisterAsset("old", tag, "ui", "icon", new TextAsset("owned"));
            Check(cancelled == 0 && legacy == 1 && entry.HoldCount == 1,
                "Groups cancelling a waiter preserves a legacy listener", passed);
            using var handle = groups.AcquireAsset("old", tag, "icon", _ => { });
            groups.Retain("old", tag, "icon");
            int total = entry.HoldCount;
            groups.Release("old", tag, "icon");
            groups.Release("old", tag, "icon");
            listener.Dispose();
            Check(total == 3 && entry.HoldCount == 1 && groups.FindAsset("old", tag, "icon") == entry.Asset,
                "Groups named releases cannot consume a handle", passed);
            handle.Dispose();
            Check(entry.HoldCount == 0 && groups.Inspect("old", tag, "icon") == null,
                "Groups last handle evicts a mixed legacy entry", passed);
        }

        internal static IEnumerator RunPlayer(FrameworkShowcase demo, Action<bool, string> finished)
        {
            double start = Time.realtimeSinceStartupAsDouble;
            return RunSuite(demo, finished, null, (phase, checks) =>
                Debug.Log(FormattableString.Invariant(
                    $"[PlayerSmoke] phase={phase} checks={checks} elapsedMs={(Time.realtimeSinceStartupAsDouble - start) * 1000:F0}")));
        }

        public static IEnumerator Run(FrameworkShowcase demo, Action<bool, string> finished) =>
            Run(demo, finished, null);

        public static IEnumerator Run(FrameworkShowcase demo, Action<bool, string> finished, Action<float> hotProgress) =>
            RunSuite(demo, finished, hotProgress, null);

#if UNITY_EDITOR
        public static IEnumerator RunEditor(FrameworkShowcase demo, Action<bool, string> finished,
            Action<float> hotProgress, Action<string, int> stage) =>
            RunSuite(demo, finished, hotProgress, stage);
#endif

        private static IEnumerator RunSuite(FrameworkShowcase demo, Action<bool, string> finished,
            Action<float> hotProgress, Action<string, int> stage)
        {
            var passed = new List<string>();
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--showcase-http-probe") >= 0)
                return RunExercise(ProbeRetries(demo, passed), passed, finished);
            return RunExercise(Exercise(demo, passed, hotProgress, stage), passed, finished);
        }

        private static IEnumerator ExpectUnavailable(FrameworkShowcase demo, int expected, string step)
        {
            // A completed connection error cannot turn into a 503 on a later frame.
            yield return Until(() => !demo.NetworkBusy, step);
            if (!demo.HasUnavailableResponse || demo.UnavailableRequests != expected)
                throw new InvalidOperationException($"{step}: expected HTTP/JSON 503 with retry and {expected} requests; {demo.HttpDiagnostic}");
        }

        private static IEnumerator ProbeRetries(FrameworkShowcase demo, List<string> passed)
        {
            const int rounds = 100;
            for (int i = 0; i < rounds; i++)
            {
                int before = demo.UnavailableRequests;
                demo.SendRequest("unavailable");
                yield return ExpectUnavailable(demo, before + 1, $"First 503 round {i}");
                demo.ResolveNetworkDialog(true);
                yield return ExpectUnavailable(demo, before + 2, $"Retried HTTP 503 round {i}");
                demo.ResolveNetworkDialog(false);
            }
            Check(!demo.HasNetworkDialog && !demo.NetworkBusy, "100 manual HTTP 503 retries completed", passed);
        }

        internal static IEnumerator RunExercise(IEnumerator exercise, List<string> passed, Action<bool, string> finished)
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(exercise);
            Exception failure = null;
            try
            {
                while (stack.Count > 0)
                {
                    object current = null;
                    bool next;
                    try { next = stack.Peek().MoveNext(); if (next) current = stack.Peek().Current; }
                    catch (Exception e) { failure = e; break; }
                    if (!next) { (stack.Pop() as IDisposable)?.Dispose(); continue; }
                    if (current is IEnumerator child) stack.Push(child);
                    else yield return current;
                }
            }
            finally
            {
                while (stack.Count > 0) (stack.Pop() as IDisposable)?.Dispose();
            }
            finished(failure == null, string.Join("\n", passed) + (failure == null ? "" : "\n" + failure));
        }

        // A stalled Editor or Player frame cannot pump the dispatcher or resume the timed coroutine.
        // Allow only the largest observed gap, never more than 15 extra seconds.
        private static bool CanWaitForAsync(double elapsed, double maxGap)
        {
            double allowance = maxGap >= 2 ? Math.Min(15, maxGap) : 0;
            return elapsed < 15 + allowance;
        }

        // Inject the clock to replay a blocked dispatcher without sleeping in EditMode.
        private static IEnumerator WaitForAsync(FrameworkShowcase demo) =>
            AwaitCallbacks(() => Time.realtimeSinceStartupAsDouble,
                () => demo.BackgroundCompletions, () => demo.CoroutineCompletions);

        private static IEnumerator AwaitCallbacks(Func<double> clock, Func<int> background, Func<int> coroutine)
        {
            double start = clock(), last = start, maxGap = 0;
            while (true)
            {
                double now = clock();
                maxGap = Math.Max(maxGap, now - last);
                last = now;
                int jobs = background(), routines = coroutine();
                if (jobs > 1 || routines > 1)
                    throw new InvalidOperationException("Duplicate async completion");
                bool done = jobs == 1 && routines == 1;
                if (!CanWaitForAsync(now - start, maxGap))
                    throw new TimeoutException($"Async completion elapsed={now - start:F3}s gap={maxGap:F3}s " +
                        $"background={jobs} coroutine={routines}");
                if (done)
                {
                    Debug.Log($"[AsyncTiming] elapsed={now - start:F3}s gap={maxGap:F3}s " +
                        $"background={jobs} coroutine={routines}");
                    yield break;
                }
                yield return null;
            }
        }

        internal static IEnumerator Until(Func<bool> condition, string description, int timeoutSeconds = 15)
        {
            float deadline = Time.realtimeSinceStartup + timeoutSeconds;
            while (!condition())
            {
                if (Time.realtimeSinceStartup > deadline) throw new TimeoutException(description);
                yield return null;
            }
        }

        public const int HotLimitSeconds = 600;

        // Completed fixture work resets inactivity. Only passed checks increase the total budget.
        private static IEnumerator WaitForHotUpdate(FrameworkShowcase demo, Action<float> hotProgress)
        {
            float started = Time.realtimeSinceStartup;
            float deadline = started + 100;
            float stalled = Time.realtimeSinceStartup + 40;
            int completed = 0;
            long received = 0;
            int steps = demo.ProtectionSteps;
            float previous = started;
            while (demo.HotUpdateBusy)
            {
                var checks = demo.HotUpdateChecks;
                float now = Time.realtimeSinceStartup;
                if (now - previous >= 1f)
                    Debug.Log(FormattableString.Invariant($"[HotFrame] gapMs={(now - previous) * 1000:F0} before={completed} after={checks.Count}"));
                previous = now;
                if (now > deadline || now > stalled)
                {
                    string last = completed == 0 ? "none" : checks[completed - 1];
                    string reason = now > stalled ? "stalled" : "budget exhausted";
                    throw new TimeoutException($"Hot update {reason} after {now - started:F1}s and {completed} checks ({received} batch bytes, {steps} protection steps). Last passed: {last}");
                }
                long bytes = demo.BatchBytes;
                int nextSteps = demo.ProtectionSteps;
                if (checks.Count > completed || bytes > received || nextSteps > steps)
                {
                    steps = nextSteps;
                    received = bytes;
                    completed = checks.Count;
                    deadline = started + Math.Min(HotLimitSeconds, 100 + completed * 5);
                    stalled = now + 40;
                    hotProgress?.Invoke(now - started);
                }
                yield return null;
            }
        }

        private static IEnumerator Exercise(FrameworkShowcase demo, List<string> passed,
            Action<float> hotProgress, Action<string, int> stage)
        {
            stage?.Invoke("core", passed.Count);
            // EnteredPlayMode starts this iterator before the first rendered frame.
            // Keep both cold ticks in the core deadline and its gap measurement.
            if (Application.isEditor)
            {
                double entered = Time.realtimeSinceStartupAsDouble;
                yield return null;
                double first = Time.realtimeSinceStartupAsDouble;
                yield return null;
                double second = Time.realtimeSinceStartupAsDouble;
                Debug.Log(FormattableString.Invariant($"[CoreFrame] firstMs={(first - entered) * 1000:F0} secondMs={(second - first) * 1000:F0}"));
            }
            Check(!demo.ChangeFlow(FrameworkShowcase.Flow.Running), "FSM guard rejects without coins", passed);
            demo.PublishCoin();
            Check(demo.Coins == 1, "Typed event delivers payload", passed);
            demo.SubscribeCoins(false);
            demo.PublishCoin();
            Check(demo.Coins == 1, "Unsubscribe stops delivery", passed);
            demo.SubscribeCoins(true);
            Check(demo.ChangeFlow(FrameworkShowcase.Flow.Running), "FSM guard permits after event", passed);
            var token = demo.SpawnToken();
            demo.ReleaseToken();
            Check(demo.SpawnToken() == token, "Pool reuses same instance", passed);
            demo.SelectShowcaseTab(FrameworkShowcase.MemoryTab);
            demo.LoadBudgetAsset("A");
            var pinnedTexture = demo.BudgetTexture("A");
            demo.RunMemoryStress();
            yield return null;
            Check(token && demo.ActiveCount == 1 && demo.InactiveCount == 0 &&
                pinnedTexture && demo.BudgetTexture("A") == pinnedTexture,
                "Memory pressure trims idle bytes and preserves pins", passed);
            double gpuStart = Time.realtimeSinceStartupAsDouble;
            if (demo.RunGpuStress())
            {
                Check(pinnedTexture && demo.BudgetTexture("A") == pinnedTexture,
                    "GPU pressure releases idle render targets and verifies protected pixels", passed);
                Check(demo.RunUnifiedStress(),
                    "Unified memory pressure trims CPU and GPU caches and restores limits", passed);
            }
            demo.ResetBudgetExperience();
            demo.SelectShowcaseTab(0);
            demo.ReleaseToken();
            if (Application.isEditor)
            {
                // Do not mix pending render-target release with dispatcher latency.
                double submitted = Time.realtimeSinceStartupAsDouble;
                yield return null;
                double resumed = Time.realtimeSinceStartupAsDouble;
                Debug.Log(FormattableString.Invariant($"[CoreFrame] stressMs={(submitted - gpuStart) * 1000:F0} nextMs={(resumed - submitted) * 1000:F0}"));
            }
            demo.RunBackground();
            demo.RunCoroutine();
            yield return WaitForAsync(demo);
            Check(GGFramework.Core.MainThreadDispatcher.IsMainThread, "Async completion observed on main thread", passed);

            stage?.Invoke("optional-core", passed.Count);
            yield return ExerciseOptionalCore(demo, passed);
            CheckLegacyGroups(passed);
            stage?.Invoke("shop", passed.Count);
            yield return ExerciseShop(demo, passed);
            stage?.Invoke("effects", passed.Count);
            yield return ExerciseHitEffects(demo, passed);
            yield return ExerciseVisualEffects(demo, passed);

            stage?.Invoke("resources", passed.Count);
            demo.LoadResource();
            yield return Until(() => !demo.ResourceBusy, "Unity Resources load");
            var source = Resources.Load<TextAsset>("FrameworkShowcase/Config");
            var cached = demo.CachedResource;
            var owned = cached?.Asset as TextAsset;
            Check(source && owned && source != owned && source.text == owned.text && cached.HoldCount == 1,
                "GGResource Groups loads a runtime copy from Unity Resources", passed);
            Check(demo.BorrowConfig() == owned && demo.BorrowConfig() == owned &&
                cached.HoldCount == 1 && demo.LocalHolds == 1,
                "Groups repeated config borrows add no holds", passed);
            demo.LoadResource();
            Check(demo.LocalHolds == 2 && ReferenceEquals(cached, demo.CachedResource) && cached.HoldCount == 2 &&
                demo.ResourceStatus.Contains("缓存命中"), "Resource cache preserves identity and retains", passed);
#if !GG_DEMO_NO_DIAGNOSTICS
            bool scalar = true;
            foreach (var field in typeof(RuntimeSnapshot).GetFields(System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public))
                scalar &= field.FieldType == typeof(string) || field.FieldType == typeof(int) || field.FieldType == typeof(bool);
            var panel = demo.Diagnostics;
            panel.Show();
            panel.Publish(demo.CaptureDiagnostics(), 1);
            for (int i = 0; i < 32; ++i) scalar &= demo.CaptureDiagnostics().Local == 2;
            Check(scalar && panel.Sample.Local == 2 && !panel.Due(1.24) && panel.Due(1.25) &&
                cached.HoldCount == 2 && demo.LocalHolds == 2, "Diagnostics repeated snapshots contain only scalar values and never retain config", passed);
            panel.ToggleFreeze();
#endif
            demo.LoadResource(true);
            yield return Until(() => !demo.ResourceBusy, "Missing Resources read alongside a live entry");
            Check(ReferenceEquals(cached, demo.CachedResource) && cached.HoldCount == 2 && owned &&
                demo.ResourceStatus.Contains("不存在"), "Missing Resources read preserves the retained cache entry", passed);
            demo.ReleaseResource();
            Check(ReferenceEquals(cached, demo.CachedResource) && cached.HoldCount == 1 && owned,
                "Shared resource survives first release", passed);
            demo.ReleaseResource();
            demo.ReleaseResource();
            Check(demo.LocalHolds == 0 && !demo.BorrowConfig() && cached.HoldCount == 0,
                "Groups extra config release is harmless", passed);
            yield return null;
#if !GG_DEMO_NO_DIAGNOSTICS
            panel.Publish(demo.CaptureDiagnostics(), 2);
            Check(panel.Frozen && panel.Sample.Local == 2 && !owned && demo.CaptureDiagnostics().Local == 0,
                "Diagnostics frozen snapshot survives final release without keeping its asset", passed);
            panel.Close();
#endif
            Check(demo.CachedResource == null && owned == null && source && source.text.Length > 0,
                "Final Groups release destroys the runtime copy and preserves its source", passed);
            demo.LoadResource(true);
            yield return Until(() => !demo.ResourceBusy, "Missing Resources read with an empty cache");
            Check(demo.LocalHolds == 0 && demo.CachedResource == null && demo.ResourceStatus.Contains("不存在"),
                "Missing Resources read finishes with an empty cache", passed);
            demo.LoadResource();
            yield return Until(() => !demo.ResourceBusy, "Successful Resources read after a miss");
            Check(demo.CachedResource != null && !ReferenceEquals(cached, demo.CachedResource) &&
                demo.CachedResource.HoldCount == 1 && demo.CachedResource.Asset is TextAsset reloaded &&
                reloaded && reloaded != source && reloaded.text == source.text,
                "Successful Resources reload recovers after a miss", passed);
            stage?.Invoke("bundles", passed.Count);
            demo.ReleaseResource();
#if UNITY_EDITOR
            demo.LoadSimulation();
            yield return Until(() => !demo.BundleBusy, "Simulation resources");
            Check(demo.BundleResult.StartsWith("Simulation 加载成功"), "Simulation loads source asset: " + demo.BundleResult, passed);
#endif
            demo.LoadSampleBundle();
            yield return Until(() => !demo.BundleBusy, "Real AssetBundle");
            Check(demo.BundleResult.StartsWith("AssetBundle 加载成功"), "Manifest and real AssetBundle: " + demo.BundleResult, passed);

            stage?.Invoke("groups", passed.Count);
            demo.StartGroupExperience();
            yield return Until(() => !demo.GroupsBusy, "Parallel group loads");
            Check(demo.GroupsLoaded && demo.BothGroupBatchesPending,
                "Both group batches complete in parallel", passed);
            Check(demo.LobbyHolds == 1 && demo.RoomHolds == 1,
                "Groups shared copy has one handle per group", passed);
#if !GG_DEMO_NO_DIAGNOSTICS
            var both = demo.CaptureDiagnostics();
#endif
            demo.ReleaseLobbyGroup();
            yield return Until(() => !demo.GroupsBusy, "First group release");
#if !GG_DEMO_NO_DIAGNOSTICS
            var roomOnly = demo.CaptureDiagnostics();
            Check(both.LobbyShared == 1 && both.LobbyExclusive == 1 && both.RoomShared == 1 &&
                roomOnly.LobbyShared == 0 && roomOnly.LobbyExclusive == 0 && roomOnly.RoomShared == 1,
                "Diagnostics distinguish both bundle groups and their independent owners", passed);
#endif
            Check(demo.LobbyReleaseVerified && demo.LobbyHolds == 0 && demo.RoomHolds == 1, "First group release preserves the shared asset and its bundles", passed);
            demo.ReleaseRoomGroup();
            yield return Until(() => !demo.GroupsBusy, "Final group release");
            Check(demo.RoomReleaseVerified && demo.RoomHolds == 0, "Final group release destroys the shared asset and unloads both bundles", passed);

            stage?.Invoke("files", passed.Count);
            yield return ExerciseFileDownloads(System.IO.Path.Combine(ShowcaseFiles.Root, "ShowcaseBundles"), passed);

            stage?.Invoke("dns", passed.Count);
            yield return ExerciseHttpDns(System.IO.Path.Combine(ShowcaseFiles.Root, "ShowcaseBundles"), passed);
            stage?.Invoke("legacy-http", passed.Count);
            yield return ExerciseLegacyHttp(System.IO.Path.Combine(ShowcaseFiles.Root, "ShowcaseBundles"), passed);
            stage?.Invoke("legacy-download", passed.Count);
            yield return ExerciseLegacyDownloadSystem(System.IO.Path.Combine(ShowcaseFiles.Root, "ShowcaseBundles"), passed);
            stage?.Invoke("legacy-package", passed.Count);
            yield return ExerciseLegacyPackageDownloads(System.IO.Path.Combine(ShowcaseFiles.Root, "ShowcaseBundles"), passed);

            stage?.Invoke("hot-update", passed.Count);
            demo.RunHotUpdate();
            yield return WaitForHotUpdate(demo, hotProgress);
            if (!demo.HotUpdateSucceeded) throw new Exception(demo.HotUpdateReport);
            passed.AddRange(demo.HotUpdateChecks);

            stage?.Invoke("budget", passed.Count);
            yield return ExerciseBudget(demo, passed);

            stage?.Invoke("navigation", passed.Count);
            var homeCard = demo.VisiblePageCard;
            var badge = demo.SharedBadge;
            demo.OpenInventory();
            var inventoryCard = demo.VisiblePageCard;
            demo.OpenInventory();
            Check(homeCard.HoldCount == 0 && inventoryCard.HoldCount == 1 &&
                ReferenceEquals(inventoryCard, demo.VisiblePageCard) && badge.HoldCount == 3,
                "Scope page change retires Home and ignores duplicate Inventory", passed);
            demo.ShowDetails();
            Check(demo.CurrentPage.Name == "Inventory" && demo.WindowShowing &&
                ReferenceEquals(demo.Ui.GetWindow("Details").Parent, demo.CurrentPage),
                "Packaged GGUI opens a window owned by the current page", passed);
#if !GG_DEMO_NO_DIAGNOSTICS
            var stack = demo.CaptureDiagnostics();
            Check(stack.Pages == "Home → Inventory" && stack.Top == "Inventory" && stack.WindowOwner == "Inventory" &&
                stack.Page == 1 && stack.Badge == 3, "Diagnostics report the real GGUI stack and Details owner", passed);
#endif
            demo.HideDetails();
            Check(!demo.WindowShowing, "HideAllWindows tolerates dictionary removal", passed);
            demo.ShowDetails();
            demo.Back();
            Check(demo.CurrentPage.Name == "Home" && !demo.WindowShowing && !demo.Ui.IsPageInStack("Inventory"),
                "Back restores page and hides owned window without dialog", passed);

            yield return null;
#if !GG_DEMO_NO_DIAGNOSTICS
            var home = demo.CaptureDiagnostics();
            Check(!inventoryCard.Asset && home.Pages == "Home" && home.Top == "Home" && home.WindowOwner == null &&
                home.Badge == 3 && home.Page == 1, "Diagnostics back removes the window and released page without adding a badge hold", passed);
#endif
            Check(!homeCard.Asset && !inventoryCard.Asset && inventoryCard.HoldCount == 0 &&
                demo.VisiblePageCard.HoldCount == 1 && demo.VisiblePageCard.Asset &&
                ReferenceEquals(badge, demo.SharedBadge) && badge.Asset && badge.HoldCount == 3,
                "Scope back destroys old page cards and preserves the shared badge", passed);

            int applied = demo.PageResultsApplied;
            int ignored = demo.PageResultsIgnored;
            string[] destinations = { "Inventory", "Home" };
            foreach (string destination in destinations)
            {
                demo.RunPageLoadRace();
                yield return Until(() => !demo.PageLoadBusy, "Packaged GGUI async navigation to " + destination);
                applied++;
                ignored++;
                Check(demo.CurrentPage.Name == destination &&
                    demo.PageLoadedContent.StartsWith(destination, StringComparison.Ordinal) &&
                    demo.PageResultsApplied == applied && demo.PageResultsIgnored == ignored,
                    "Packaged GGUI ignores the previous page result when opening " + destination, passed);
            }

            yield return demo.VerifyInventoryReopen(passed);

            stage?.Invoke("channel", passed.Count);
            int beforeLogin = demo.UserEventCount;
            demo.Login(true);
            yield return Until(() => demo.LastUserEvent == ChannelSdkEventKind.LoginFailed, "Injected channel login failure");
            Check(!demo.LoggedIn && demo.UserEventCount == beforeLogin + 1, "Channel SDK emits one login failure", passed);
            demo.Login();
            yield return Until(() => demo.LoggedIn, "Channel login retry");
            Check(demo.LastUserEvent == ChannelSdkEventKind.LoginSucceeded && demo.UserEventCount == beforeLogin + 2,
                "Channel SDK retries login successfully", passed);

            var outcomes = new[]
            {
                (ChannelPaymentStatus.Succeeded, ChannelSdkEventKind.PaymentSucceeded, "Channel SDK emits one payment success"),
                (ChannelPaymentStatus.Failed, ChannelSdkEventKind.PaymentFailed, "Channel SDK emits one payment failure"),
                (ChannelPaymentStatus.Canceled, ChannelSdkEventKind.PaymentCanceled, "Channel SDK emits one payment cancellation")
            };
            foreach (var (status, evt, description) in outcomes)
            {
                int before = demo.UserEventCount;
                demo.Pay(status);
                yield return Until(() => demo.UserEventCount > before, description);
                yield return null;
                Check(demo.LastUserEvent == evt && demo.UserEventCount == before + 1, description, passed);
            }

            string uid = demo.SimulatedSDK.UID;
            int beforeLogout = demo.UserEventCount;
            demo.Logout();
            yield return Until(() => !demo.LoggedIn && !demo.ChannelBusy, "Channel logout");
            Check(demo.LastUserEvent == ChannelSdkEventKind.LogoutSucceeded && demo.UserEventCount == beforeLogout + 1,
                "Channel SDK emits one logout and clears the session", passed);
            demo.Login();
            yield return Until(() => demo.LoggedIn, "Channel relogin");
            Check(demo.SimulatedSDK.UID == uid && demo.LastUserEvent == ChannelSdkEventKind.LoginSucceeded &&
                demo.UserEventCount == beforeLogout + 2, "Channel SDK can relogin with the saved UID", passed);

            stage?.Invoke("auth", passed.Count);
            yield return demo.VerifyGameServerAuth(passed);
            stage?.Invoke("ownership", passed.Count);
            yield return demo.VerifyOwnershipBoundaries(passed);
            stage?.Invoke("websocket", passed.Count);
            yield return demo.VerifyWebSocket(passed);

            stage?.Invoke("http", passed.Count);
            demo.SendRequest("success");
            yield return Until(() => demo.NetworkCode == 200, "HTTP success");
            Check(!demo.NetworkBusy && demo.NetworkHttpStatus == 200, "Real loopback HTTP 200", passed);
            demo.SendRequest("business-error");
            yield return Until(() => demo.NetworkCode == 409, "HTTP business failure");
            Check(demo.HasNetworkDialog && demo.NetworkHttpStatus == 200, "Business error feedback", passed);
            demo.ResolveNetworkDialog(false);
            int beforeUnavailable = demo.UnavailableRequests;
            demo.SendRequest("unavailable");
            yield return ExpectUnavailable(demo, beforeUnavailable + 1, "HTTP 503");
            Check(demo.HasUnavailableResponse, "HTTP 503 validates status payload and manual retry", passed);
#if !GG_DEMO_NO_DIAGNOSTICS
            var failedRequest = demo.CaptureDiagnostics();
#endif
            int attempts = demo.UnavailableRequests;
            demo.ResolveNetworkDialog(true);
            yield return ExpectUnavailable(demo, attempts + 1, "Retried HTTP 503");
#if !GG_DEMO_NO_DIAGNOSTICS
            var retry = demo.CaptureDiagnostics();
            Check(failedRequest.ManualRetries == 0 && retry.HttpId == failedRequest.HttpId + 1 &&
                retry.HttpStatus == 503 && retry.BusinessCode == 503 && retry.ManualRetries == 1 &&
                retry.Route == "unavailable" && retry.RetryAvailable && !retry.Busy,
                "Diagnostics count one manual retry and expose only the loopback route and codes", passed);
#endif
            Check(demo.NetworkHttpStatus == 503 && demo.UnavailableRequests == attempts + 1,
                "Manual HTTP retry sends exactly one request", passed);
            demo.ResolveNetworkDialog(false);
            yield return new WaitForSecondsRealtime(0.3f);
            Check(!demo.NetworkBusy && !demo.HasNetworkDialog && demo.UnavailableRequests == attempts + 1,
                "Cancel retry leaves HTTP idle", passed);
            demo.SendRequest("success");
            demo.CancelRequest();
            Check(!demo.NetworkBusy && !demo.HasNetworkDialog && demo.NetworkCode == 0,
                "Cancel in-flight HTTP request clears the active attempt", passed);
            demo.SendRequest("success");
            yield return Until(() => demo.NetworkCode == 200, "HTTP recovery");
#if !GG_DEMO_NO_DIAGNOSTICS
            var fresh = demo.CaptureDiagnostics();
            Check(fresh.Route == "success" && fresh.ManualRetries == 0 && !fresh.Dialog &&
                !fresh.RetryAvailable && fresh.HttpStatus == 200 && !fresh.Busy,
                "Diagnostics clear retry state on the next independent request", passed);
#endif
            Check(!demo.HasNetworkDialog, "HTTP recovers after failure", passed);
            stage?.Invoke("lua", passed.Count);
            demo.RunLua();
            Check(demo.LuaResult == "Lua reward: 256", "ToLua executes editable rule and returns result", passed);
            stage?.Invoke("complete", passed.Count);
        }

        private static IEnumerator ExerciseOptionalCore(FrameworkShowcase demo, List<string> passed)
        {
            ExerciseOutbox(passed);
            demo.PlayDemoEffects();
            Check(demo.DemoEffectReused, "Audio reuses two voices for three effect plays", passed);

            demo.SetDemoMusicEnabled(true);
            AudioSource music = demo.DemoMusicSource;
            yield return Until(() => music.isPlaying && music.time >= 0.6f, "Music reaches a nonzero position");
            demo.SetDemoMusicEnabled(false);
            int pausedSample = music.timeSamples;
            yield return new WaitForSecondsRealtime(0.2f);
            Check(!music.isPlaying && pausedSample > 0 && music.timeSamples == pausedSample,
                "Audio pauses music and holds its position", passed);
            demo.SetDemoMusicEnabled(true);
            Check(music.isPlaying && music.timeSamples >= pausedSample,
                "Audio resumes music from the paused position", passed);
            yield return Until(() => music.timeSamples > pausedSample, "Music advances after resuming");
            demo.SetDemoMusicEnabled(false);

            for (int run = 0; run < 2; run++)
            {
                demo.RunDemoSaveConflict();
                Check(demo.DemoSaveRejectedStaleWrite && demo.DemoSaveCurrent == "金币=20" &&
                    demo.DemoSaveBackup == "金币=10", $"Persistence rejects stale write and retains backup (run {run + 1})", passed);
            }
        }

        private static IEnumerator ExerciseBudget(FrameworkShowcase demo, List<string> passed)
        {
            demo.ResetBudgetExperience();
            demo.LoadBudgetAsset("A"); demo.LoadBudgetAsset("B");
            var a = demo.BudgetTexture("A"); var b = demo.BudgetTexture("B");
            demo.TrimBudgetCache();
            Check(demo.BudgetCache.Count == 2 && demo.BudgetCache.TotalBytes == 2 * FrameworkShowcase.BudgetAssetBytes
                && demo.BudgetCache.PinnedBytes == demo.BudgetCache.TotalBytes && a != null && b != null,
                "Budget cache protects active textures above budget", passed);
            demo.EndBudgetScope("A");
            yield return null;
            Check(demo.BudgetCache.Count == 1 && demo.BudgetCache.PinnedBytes == FrameworkShowcase.BudgetAssetBytes
                && ReferenceEquals(a, demo.BudgetTexture("A")) && b == null,
                "Budget scope retains A and destroys idle B", passed);
            demo.LoadBudgetAsset("B"); b = demo.BudgetTexture("B"); demo.SetBudget(0);
            Check(demo.BudgetCache.BudgetBytes == 0 && demo.BudgetCache.Count == 2 && a != null && b != null,
                "Zero budget still preserves protected textures", passed);
            demo.EndBudgetScope();
            yield return null;
            Check(demo.BudgetCache.Count == 0 && demo.BudgetCache.TotalBytes == 0 && a == null && b == null,
                "Ending budget scope releases all idle textures", passed);
            demo.ResetBudgetExperience();
            demo.LoadBudgetAsset("A"); demo.LoadBudgetAsset("B"); demo.LoadBudgetAsset("A");
            b = demo.BudgetTexture("B"); demo.EndBudgetScope();
            yield return null;
            Check(demo.BudgetCache.Count == 1 && demo.BudgetCache.PinnedBytes == 0 && demo.BudgetTexture("A") != null && b == null,
                "Budget LRU touch keeps newest idle A", passed);

            demo.ResetBudgetExperience();
            var first = demo.EnqueueBudgetRequest("A");
            var duplicate = demo.EnqueueBudgetRequest("A");
            var second = demo.EnqueueBudgetRequest("B");
            demo.EnqueueBudgetRequest("C");
            Check(ReferenceEquals(first, duplicate) && demo.BudgetRequestCreations == 3 && demo.BudgetRequests.ActiveCount == 2
                && demo.BudgetRequests.PendingCount == 3 && demo.BudgetStartOrder == "A → B",
                "Budget queue deduplicates and bounds admission", passed);
            demo.CompleteNextBudgetRequest();
            Check(demo.BudgetRequests.PendingCount == 2 && demo.BudgetRequests.ActiveCount == 2 && demo.BudgetStartOrder == "A → B → C",
                "Budget queue completion pumps FIFO C", passed);
            Check(!demo.CompleteBudgetRequest(first) && demo.BudgetRequests.ActiveCount == 2,
                "Budget queue ignores duplicate completion", passed);
            demo.CancelBudgetRequests();
            var replacement = demo.EnqueueBudgetRequest("B");
            Check(!ReferenceEquals(second, replacement) && !demo.ReplayCancelledBudgetResult() && demo.BudgetRequests.IsCurrent(replacement)
                && demo.BudgetRequests.ActiveCount == 1 && demo.BudgetRequests.PendingCount == 1 && demo.BudgetRequests.CancelledCount == 2,
                "Budget queue rejects cancelled same-key callback", passed);
            demo.CompleteNextBudgetRequest();
            demo.SetBudgetConcurrency(1);
            demo.EnqueueBudgetRequest("D"); demo.EnqueueBudgetRequest("E");
            bool limited = demo.BudgetRequests.ActiveCount == 1 && demo.BudgetRequests.PendingCount == 2;
            demo.SetBudgetConcurrency(2);
            Check(limited && demo.BudgetRequests.ActiveCount == 2 && demo.BudgetRequests.PeakActiveCount == 2,
                "Budget queue applies concurrency changes", passed);
            demo.CompleteNextBudgetRequest(); demo.CompleteNextBudgetRequest();
            Check(demo.BudgetRequests.ActiveCount == 0 && demo.BudgetRequests.PendingCount == 0,
                "Budget queue reaches empty terminal state", passed);
            // Keep a useful state for a later interactive visit or Player screenshot.
            demo.ResetBudgetExperience();
            demo.LoadBudgetAsset("A"); demo.LoadBudgetAsset("B");
            demo.EnqueueBudgetRequest("A"); demo.EnqueueBudgetRequest("B"); demo.EnqueueBudgetRequest("C");
        }
    }
}
