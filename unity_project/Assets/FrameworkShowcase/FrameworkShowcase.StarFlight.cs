using System;
using System.IO;
using System.Threading.Tasks;
using GGFramework.Core.Audio;
using GGFramework.GGClient.Runtime;
using GGFramework.GGData.Config;
using GGFramework.GGRendering.Effects;
using GGFramework.GGResource.Groups;
using UnityEngine;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        private const string StarGroup = "star-flight";
        private enum FlightState { Closed, Map, Loading, Ready, Playing, Landing, Result }
        private FlightState flight;
        private ConfigSnapshot<StarLevel> routes;
        private StarProgress progress;
        private int routeIndex;
        private StarRound round;
        private StarResultWindow settlement;
        private ClientScope flightScope;
        private Texture2D targetArt;
        private AudioChannels signals;
        private AudioClip chime;
        private ScreenEffects pulse;
        private bool soundAccepted;
        private float landing, burstAge;
        private Vector2 burstPoint;
        private string flightNotice;
        private bool flightPaused;
        private bool Flying => flight != FlightState.Closed;
        private int TargetHolds => localResourceGroups?.Inspect(StarGroup, ResourceTag.Other, "target")?.HoldCount ?? 0;

        // A transport connection alone is insufficient: wait for auth, subscription and catch-up.
        private bool StarConnected => !OnlineEnabled || (AuthSignedIn && LiveReady && online.Auth == authSession);
        private bool StarCanPlay => !OverlayOpen && !flightPaused && CanTravel && StarConnected;

        private string StarSlot => !OnlineEnabled ? "offline" :
            !AuthSignedIn ? throw new InvalidOperationException("Sign in before selecting a stage.") :
            authSession.UserId == ShowcaseAuthFixture.ChannelUid ? "pilot-a" :
            authSession.UserId == ShowcaseAuthFixture.OtherUid ? "pilot-b" :
            throw new InvalidOperationException("Unknown pilot.");

        private void OpenStarMap(string directoryOverride = null)
        {
            if (disposed || Flying || !CanTravel || selected != 0 || packOpen) return;
            if (WindowShowing) HideDetails();
            if (CurrentPage?.Name != "Home") Back();
            directory = false;
            flight = FlightState.Map;
            flightNotice = null;
            try
            {
                routes = StarLevel.Parse(Resources.Load<TextAsset>(ResourceFolder + "/StarLevels")?.text);
                // Only local fixture identities are supported. Never use a server ID as a path.
                string folder = directoryOverride ?? Path.Combine(Application.persistentDataPath,
                    "GGFrameworkDemo", "StarFlight");
                progress = new StarProgress(Path.Combine(folder, StarSlot + ".json"));
            }
            catch (Exception error)
            {
                flightNotice = routes == null ? "关卡配置不可用" : OnlineEnabled && !AuthSignedIn
                    ? "请先登录游戏服，或从离线入口进入" : "无法读取进度，已保留原存档";
                Log(flightNotice + " · " + error.GetType().Name);
            }
        }

        private async Task PrepareFlightAsync(int index)
        {
            if (flight != FlightState.Map || progress == null || !CanTravel || !StarConnected ||
                !progress.Unlocked(routes.Items, index)) return;
            routeIndex = index;
            flightNotice = null;
            flight = FlightState.Loading;
            var scope = flightScope = runtime.SessionContext.CreateChild("Star flight");
            try
            {
                var level = routes.Items[index];
                string path = ShopPath + level.Icon;
                var request = Resources.LoadAsync<Texture2D>(path);
                // Keep cancellation observable even on a warm Resources cache.
                await Awaitable.NextFrameAsync();
                if (!request.isDone) await request;
                if (flightScope != scope || !scope.IsCurrent) return;
                if (request.asset is not Texture2D art) throw new FileNotFoundException(path);

                // Groups owns a disposable copy, never the imported shop texture.
                targetArt = Instantiate(art);
                localResourceGroups.RegisterAsset(StarGroup, ResourceTag.Other, ResourceFolder,
                    "target", targetArt, ownsAsset: true);
                scope.Own(HoldCached(localResourceGroups, StarGroup, "target") ??
                    throw new InvalidOperationException("Target not retained"));

                var host = new GameObject("Star flight feedback");
                host.transform.SetParent(transform, false);
                scope.Defer("Feedback host", () => { if (host) Destroy(host); });
                if (!FindAnyObjectByType<AudioListener>()) host.AddComponent<AudioListener>();
                pulse = host.AddComponent<ScreenEffects>();
                var clip = chime = CreateDemoTone("Star hit", 620 + index * 100, .16f, fadeOut: true);
                scope.Defer("Chime", () => Destroy(clip));
                signals = new AudioChannels(host, effectVoiceCount: 3);
                scope.Own(signals);
                round = new StarRound(level);
                flightPaused = soundAccepted = false;
                burstAge = 1;
                flight = FlightState.Ready;
            }
            catch (Exception error)
            {
                if (flightScope != scope) return;
                ReturnToMap();
                flightNotice = "加载失败，点击关卡重试";
                Log(flightNotice + " · " + error.GetType().Name);
            }
        }

        private void LaunchFlight()
        {
            if (flight == FlightState.Ready && StarCanPlay) flight = FlightState.Playing;
        }

        private void TickFlight(float seconds)
        {
            if (!Flying || !StarCanPlay) return;
            burstAge += seconds;
            if (flight == FlightState.Playing)
            {
                round.Advance(seconds);
                if (round.Finished) Land();
            }
            else if (flight == FlightState.Landing && (landing -= seconds) <= 0)
                SettleFlight();
        }

        private void TapStar(Rect arena, Vector2 point)
        {
            if (flight != FlightState.Playing || !StarCanPlay ||
                !arena.Contains(point)) return;
            bool hit = round.Tap(arena, point);
            burstPoint = Rect.PointToNormalized(arena, point);
            burstAge = 0;
            flightNotice = hit ? $"连击  × {round.Combo}" : "偏离航线  −1 秒";
            if (hit)
            {
                pulse.VignettePulse(new Color(.24f, .94f, .85f, .38f), .23f);
                soundAccepted = signals.PlayEffect(chime, .7f);
            }
            if (round.Finished) Land();
        }

        private void Land()
        {
            flight = FlightState.Landing;
            landing = .36f;
        }

        private void SettleFlight()
        {
            if (flight != FlightState.Landing) return;
            flight = FlightState.Result;
            ReleaseFlight();
            bool saved = false;
            if (round.Won)
            {
                try { progress.Record(round); saved = true; }
                catch (Exception error) { Log("进度未保存 · " + error.GetType().Name); }
            }
            settlement.Bind(round, progress.Best(round.Level), saved, routeIndex + 1 < routes.Items.Count);
            Ui.ShowWindow(StarResultWindow.Key);
        }

        private void ReleaseFlight()
        {
            var retired = flightScope;
            flightScope = null;
            if (pulse) pulse.Stop();
            pulse = null;
            signals = null;
            chime = null;
            targetArt = null;
            retired?.Dispose();
        }

        private void ReturnToMap()
        {
            if (Ui && settlement && settlement.IsShowing()) Ui.HideWindow(StarResultWindow.Key);
            ReleaseFlight();
            round = null;
            flightNotice = null;
            flightPaused = false;
            flight = FlightState.Map;
        }

        private void LeaveFlight()
        {
            if (!Flying) return;
            ReturnToMap();
            flight = FlightState.Closed;
            progress = null;
            routes = null;
        }
    }
}
