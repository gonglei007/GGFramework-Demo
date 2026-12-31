#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;
using Choice = GGFramework.Demo.StarResultWindow.Choice;

namespace GGFramework.Demo
{
    public sealed partial class StartupShowcase
    {
        // One phase per OS process, through the same first scene and handoff as Play Showcase.
        private async Task<string> RunStarPhaseAsync(string[] args, List<string> rows)
        {
            string Required(string key)
            {
                int i = Array.IndexOf(args, key);
                if (i < 0 || i + 1 >= args.Length) throw new ArgumentException(key);
                return args[i + 1];
            }

            string phase = Required("--showcase-star-phase");
            string variant = Required("--showcase-star-diagnostics");
            if (phase is not ("write" or "read" or "online") || variant is not ("on" or "off"))
                throw new ArgumentException("Invalid Star Flight phase or variant");
            string folder = Path.Combine(Required("--showcase-output"), "progress");
            if (phase != "online" && Directory.Exists(folder) != (phase == "read"))
                throw new IOException("Expected a clean write followed by a restart");

            var assembly = typeof(FrameworkShowcase).Assembly;
            foreach (string type in new[] { "RuntimePanel", "RuntimeSnapshot", "RuntimeFault" })
                if ((assembly.GetType("GGFramework.Demo." + type) != null) != (variant == "on"))
                    throw new InvalidOperationException("Unexpected diagnostic type " + type);
            rows.Add("PASS: Star diagnostics " + variant);

            var request = new Request(phase == "online" ? Mode.Online : Mode.Normal);
            var lobby = await EnterLobbyAsync(request, await Begin(request));
            Require(lobby && lobby.CurrentPage.Name == "Home" &&
                SceneManager.GetActiveScene() == lobby.gameObject.scene && !SceneManager.GetSceneByPath(ScenePath).isLoaded,
                "Star phase entered the active lobby", rows);
            if (phase == "online")
                await lobby.VerifyStarContinuityAsync(label => rows.Add("PASS: " + label));
            else
                await lobby.VerifyOfflineStarPhaseAsync(phase, folder, label => rows.Add("PASS: " + label));
            rows.Add("PASS: Star phase " + phase);
            return "SUCCESS\n" + string.Join("\n", rows) + "\n";
        }
    }

    public partial class FrameworkShowcase
    {
        private static readonly Rect ProbeArena = new Rect(38, 149, 544, 466);

        private void WinStarRound()
        {
            for (int i = round.Hits; i < round.Level.Goal; ++i)
                TapStar(ProbeArena, round.Target(ProbeArena));
            TickFlight(.5f);
            if (flight != FlightState.Result || !round.Won || !settlement.IsShowing() ||
                settlement.Parent != CurrentPage || progress.Best(round.Level) < round.Score)
                throw new InvalidOperationException("Expected a saved GGUI victory");
        }

        private bool StarHarborReady => !Flying && CurrentPage?.Name == "Home" && !WindowShowing &&
            !settlement.IsShowing() && flightScope == null && !targetArt && !chime && !pulse && signals == null &&
            TargetHolds == 0 && SharedBadge.HoldCount == 3 && accountCard.HoldCount == 1 && pageCard.HoldCount == 1 &&
            Events.SubscriberCount<CoinEvent>() == 1;

        internal async Task VerifyOfflineStarPhaseAsync(string phase, string folder, Action<string> passed)
        {
            if (OnlineEnabled || !StarHarborReady) throw new InvalidOperationException("Expected offline harbor");
            OpenStarMap(folder);
            var levels = routes.Items;
            int previous = progress.Best(levels[0]);
            bool read = phase == "read";
            CheckIsolation((previous > 0) == read && progress.Unlocked(levels, 1) == read &&
                !progress.Unlocked(levels, 2), "Star offline unlocks " + phase, passed);
            await PrepareFlightAsync(read ? 1 : 0);
            LaunchFlight();
            if (read)
            {
                TickFlight(100);
                TickFlight(1);
                CheckIsolation(settlement.IsShowing() && !round.Won && TargetHolds == 0 &&
                    progress.Best(levels[1]) == 0, "Star restart timeout releases the second target", passed);
                await ChooseResultAsync(Choice.Retry);
                LaunchFlight();
            }
            WinStarRound();
            int first = progress.Best(levels[0]);
            CheckIsolation(first > 0 && (!read || first == previous && progress.Unlocked(levels, 2)),
                "Star first score " + first, passed);
            await ChooseResultAsync(Choice.Home);
            CheckIsolation(StarHarborReady && !socketWanted && online == null && authSession == null,
                "Star offline returns to clean harbor", passed);
        }

        private bool OneStarSubscription => OnlineEnabled && StarConnected && socketServer.ActiveSubscriptions == 1 &&
            socketServer.PeakSubscriptions == 1 && socketServer.IsSubscribed(SocketConnectionId);

        internal async Task VerifyStarContinuityAsync(Action<string> passed)
        {
            void Check(bool condition, string label) => CheckIsolation(condition, "Star continuity " + label, passed);
            string folder = Path.Combine(Application.temporaryCachePath, $"pilots-{Guid.NewGuid():N}");
            try
            {
                Check(OnlineEnabled && StarSlot == "pilot-a" && StarHarborReady && OneStarSubscription &&
                    StartupData.Preload.Holds == 5, "Online harbor starts with one live subscription and five preloads");
                OpenStarMap(folder);
                await PrepareFlightAsync(0);
                LaunchFlight();
                var attempt = flightScope;
                var game = round;
                var target = targetArt;
                TapStar(ProbeArena, game.Target(ProbeArena));
                int checks = online.Checks, pulls = online.Pulls, connection = SocketConnectionId;
                await EnterReconnectWaitAsync();
                float remaining = game.Remaining;
                TickFlight(100);
                TapStar(ProbeArena, game.Target(ProbeArena));
                Check(!StarConnected && remaining == game.Remaining && game.Hits == 1 && game.Combo == 1 &&
                    game.Score == 150 && TargetHolds == 1 && socketServer.ActiveSubscriptions == 0,
                    "Disconnect and 503 freeze time and input while retaining one target");
                await WaitUntil(() => !Restoring, "star subscription");
                Check(OneStarSubscription && online.Checks == checks + 2 && online.Pulls == pulls + 1 &&
                    online.Recovery.Attempts == 2 && SocketConnectionId != connection &&
                    attempt.IsCurrent && game == round && target == targetArt && game.Hits == 1,
                    "Revalidation subscription and catch-up resume the same round");
                int pushes = online.Pushes;
                RequestScore();
                await WaitUntil(() => online.Pushes > pushes, "star live score");
                Check(online.Pushes == pushes + 1 && game.Hits == 1 && OneStarSubscription,
                    "One live push reaches the new socket without changing local hits");
                WinStarRound();
                int saved = game.Score;
                Check(!attempt.IsCurrent && game.Combo == game.Level.Goal && TargetHolds == 0 &&
                    File.Exists(Path.Combine(folder, "pilot-a.json")), "Resumed victory saves only pilot A and releases the target");
                await ChooseResultAsync(Choice.Home);

                int subscriptions = socketServer.SubscriptionRequests;
                for (int i = 0; i < 8; ++i)
                {
                    OpenStarMap(folder);
                    await PrepareFlightAsync(1);
                    LaunchFlight();
                    var retired = flightScope;
                    var audio = signals;
                    var icon = targetArt;
                    var feedback = pulse;
                    var sound = chime;
                    TickFlight(100);
                    TickFlight(.5f);
                    if (round.Won || !settlement.IsShowing() || TargetHolds != 0 || !audio.IsDisposed)
                        throw new InvalidOperationException("Failed stage retained resources");
                    await ChooseResultAsync(Choice.Retry);
                    LaunchFlight();
                    var retryArt = targetArt;
                    var retryAudio = signals;
                    var retryHost = pulse;
                    var retrySound = chime;
                    if (retired.IsCurrent || icon || feedback || sound || round.Hits != 0 || TargetHolds != 1)
                        throw new InvalidOperationException("Retry retained the failed round");
                    WinStarRound();
                    await ChooseResultAsync(Choice.Home);
                    await Awaitable.NextFrameAsync();
                    if (retryArt || !retryAudio.IsDisposed || retryHost || retrySound || !StarHarborReady ||
                        !OneStarSubscription || socketServer.SubscriptionRequests != subscriptions ||
                        StartupData.Preload.Holds != 5 || StartupData.IsDisposed)
                        throw new InvalidOperationException("Baseline drift on harbor return " + i);
                }
                Check(StarHarborReady && OneStarSubscription,
                    "Eight timeout retry victory and home cycles restore resource and subscriber baselines");

                OpenStarMap(folder);
                await PrepareFlightAsync(2);
                LaunchFlight();
                var old = online;
                var oldSocket = socketServer;
                var retiring = flightScope;
                var oldArt = targetArt;
                var late = await CaptureRetryAsync("Star continuity Switch starts during a real retry with a held push", passed);
                await SwitchOnlineAccountAsync();
                await late();
                Check(StarHarborReady && StarSlot == "pilot-b" && !retiring.IsCurrent && !oldArt &&
                    !old.Scope.IsCurrent && oldSocket.ActiveSubscriptions == 0 && online.Cursor == 0 &&
                    OneStarSubscription, "Pilot B ignores retired callbacks and inherits no targets or subscriptions");
                OpenStarMap(folder);
                Check(progress.Best(routes.Items[0]) == 0 && !progress.Unlocked(routes.Items, 1),
                    "Pilot B starts with no unlocks from pilot A");
                await PrepareFlightAsync(0);
                LaunchFlight();
                TickFlight(4);
                WinStarRound();
                Check(new StarProgress(Path.Combine(folder, "pilot-b.json")).Best(round.Level) == round.Score &&
                    !progress.Unlocked(routes.Items, 2) &&
                    !File.Exists(Path.Combine(folder, "offline.json")), "Pilot B has an independent save");
                await SwitchOnlineAccountAsync();
                Check(StarHarborReady && OneStarSubscription && StarSlot == "pilot-a",
                    "Switching at settlement closes the old GGUI window");
                OpenStarMap(folder);
                Check(progress.Best(routes.Items[0]) == saved && progress.Unlocked(routes.Items, 2) &&
                    progress.Best(routes.Items[2]) == 0, "Pilot A retains the original score without completing the abandoned stage");
                LeaveFlight();
                var lastSocket = socketServer;
                Shutdown();
                await WaitUntil(() => lastSocket.ActiveSubscriptions == 0, "star shutdown");
                Check(!socketWanted && online == null && Events.SubscriberCount<CoinEvent>() == 0 &&
                    SharedBadge == null && TargetHolds == 0, "Shutdown leaves no subscriptions or resource groups");
            }
            finally
            {
                LeaveFlight();
                foreach (var pilot in new[] { "pilot-a", "pilot-b" })
                    foreach (string suffix in new[] { "", ".tmp", ".backup", ".writer" })
                        File.Delete(Path.Combine(folder, pilot + ".json" + suffix));
                if (Directory.Exists(folder)) Directory.Delete(folder);
            }
        }
    }
}
#endif
