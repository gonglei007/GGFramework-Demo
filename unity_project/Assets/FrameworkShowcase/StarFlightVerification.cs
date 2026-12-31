#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using Choice = GGFramework.Demo.StarResultWindow.Choice;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        internal async Task VerifyStarFlightAsync(Action<string> passed, Func<string, Task> capture = null)
        {
            void Check(bool ok, string label) => CheckIsolation(ok, "Star flight " + label, passed);
            string folder = Path.Combine(Application.temporaryCachePath, $"star-{Guid.NewGuid():N}");
            string path = Path.Combine(folder, "offline.json");
            var area = new Rect(38, 149, 544, 466);
            void Finish()
            {
                for (int i = round.Hits; i < round.Level.Goal; ++i) TapStar(area, round.Target(area));
                TickFlight(.5f);
            }

            try
            {
                OpenStarMap(folder);
                await PrepareFlightAsync(1);
                Check(flight == FlightState.Map && routes.Items.Count == 3 && progress != null &&
                    progress.Unlocked(routes.Items, 0) && !progress.Unlocked(routes.Items, 1) && TargetHolds == 0,
                    "Default lobby opens three stages and locks unearned routes");
                if (capture != null) await capture("star-map");
                bool rejected = false;
                try
                {
                    string json = Resources.Load<TextAsset>(ResourceFolder + "/StarLevels").text;
                    var invalid = Newtonsoft.Json.Linq.JObject.Parse(json);
                    invalid["items"][0]["goal"] = 0;
                    StarLevel.Parse(invalid.ToString());
                }
                catch (InvalidDataException) { rejected = true; }
                Check(rejected, "Invalid goals cannot start a round");

                var stale = PrepareFlightAsync(0);
                var old = flightScope;
                ReturnToMap();
                await Task.WhenAll(stale, PrepareFlightAsync(0));
                Check(!old.IsCurrent && flightScope.IsCurrent && targetArt && TargetHolds == 1 &&
                    flight == FlightState.Ready && round.Level.Id == "dawn",
                    "Cancelled load cannot replace the new target or retain a second handle");
                LaunchFlight();
#if !GG_DEMO_NO_DIAGNOSTICS
                Diagnostics.Show();
                TickFlight(3);
                TapStar(area, round.Target(area));
                Diagnostics.Close();
                Check(round.Elapsed == 0 && round.Hits == 0 && TargetHolds == 1,
                    "Diagnostics pauses the timer and blocks taps without acquiring assets");
#endif
                TapStar(area, area.min + Vector2.one);
                Check(round.Misses == 1 && round.Score == 0 && round.Remaining == round.Level.Seconds-1,
                    "A miss removes one second without scoring");
                TickFlight(100);
                TickFlight(.5f);
                Check(flight == FlightState.Result && settlement.IsShowing() && settlement.Parent == CurrentPage &&
                    !round.Won && !File.Exists(path) && TargetHolds == 0,
                    "Timeout opens an owned GGUI result without saving or holding the target");
                await ChooseResultAsync(Choice.Retry);
                Check(!settlement.IsShowing() && flight == FlightState.Ready && round.Misses == 0 && TargetHolds == 1,
                    "Retry closes the result and starts with fresh state");
                LaunchFlight();
                var audio = signals;
                var art = targetArt;
                TapStar(area, round.Target(area));
                Check(round.Hits == 1 && round.Score == 150 && pulse.IsPlaying && soundAccepted,
                    "Center hit triggers GGRendering and GGAudio once");
                if (capture != null) await capture("star-play");
                Finish();
                int best = round.Score;
                TapStar(area, round.Target(area));
                TickFlight(3);
                await Awaitable.NextFrameAsync();
                Check(round.Won && round.Hits == 5 && round.Score == best && settlement.IsShowing() &&
                    settlement.Parent?.Name == "Home" && TargetHolds == 0 && audio.IsDisposed && !art,
                    "Victory settles once and releases stage art and sound");
                if (capture != null) await capture("star-result");
                var restored = new StarProgress(path);
                Check(restored.Best(round.Level) == best && restored.Unlocked(routes.Items, 1) &&
                    !restored.Unlocked(routes.Items, 2), "Persistence reload unlocks exactly the next stage");
                await ChooseResultAsync(Choice.Next);
                Check(flight == FlightState.Ready && round.Level.Id == "reef" && round.Level.Goal == 8 &&
                    targetArt && TargetHolds == 1, "Next loads the configured second target");
                LaunchFlight();
                Finish();
                await ChooseResultAsync(Choice.Next);
                LaunchFlight();
                Finish();
                Check(round.Level.Id == "gate" && round.Won && progress.Best(round.Level) > 0 &&
                    settlement.IsShowing(), "The final stage completes the campaign");
                await ChooseResultAsync(Choice.Home);
                Check(!Flying && !settlement.IsShowing() && CurrentPage.Name == "Home" && TargetHolds == 0,
                    "Return to harbor closes the GGUI window and all stage holds");

                OpenStarMap(folder);
                await PrepareFlightAsync(0);
                LaunchFlight();
                TickFlight(6);
                Finish();
                var scores = new StarProgress(path);
                Check(round.Score < best && scores.Best(round.Level) == best && scores.Best(routes.Items[2]) > 0,
                    "A slower replay preserves the high score and later victories");
                await ChooseResultAsync(Choice.Map);
                await PrepareFlightAsync(2);
                LaunchFlight();
                var owned = flightScope;
                LeaveFlight();
                Check(!owned.IsCurrent && !Flying && TargetHolds == 0 && !settlement.IsShowing(),
                    "Leaving mid-round releases the scope without settlement");
                File.WriteAllText(path, "null");
                OpenStarMap(folder);
                await PrepareFlightAsync(0);
                Check(progress == null && flight == FlightState.Map && File.ReadAllText(path) == "null",
                    "Unreadable progress is preserved and cannot be overwritten");
            }
            finally
            {
#if !GG_DEMO_NO_DIAGNOSTICS
                Diagnostics.Close();
#endif
                LeaveFlight();
                foreach (string suffix in new[] { "", ".tmp", ".backup", ".writer" })
                    File.Delete(path + suffix);
                if (Directory.Exists(folder)) Directory.Delete(folder);
            }
        }
    }
}
#endif
