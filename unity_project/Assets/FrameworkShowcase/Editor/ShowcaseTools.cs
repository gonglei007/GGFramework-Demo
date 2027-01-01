using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GGFramework.Demo.Editor
{
    // A stage boundary with newly verified checks can renew the window. Frames, duplicate
    // notifications and late completions cannot buy time. Hot progress is cumulative, not a delta.
    internal sealed class SmokeDeadline
    {
        private const double Window = 100;
        private readonly double ordinaryLimit;
        private int verified;
        internal double Deadline { get; private set; }
        internal double HotSeconds { get; private set; }

        // Loading the domain and importing assets are not test progress. Bound the
        // transition separately and never renew it on a script reload or late event.
        internal const double EntryWindow = 600;
        internal static bool CanEnter(double requested, double now) =>
            requested >= 0 && now >= requested && now - requested < EntryWindow;

        internal SmokeDeadline(double start)
        {
            Deadline = start + Window;
            ordinaryLimit = start + 2 * Window;
        }

        internal void Advance(double now, int checks)
        {
            if (now >= Deadline || checks <= verified) return;
            verified = checks;
            Deadline = Math.Min(now + Window, ordinaryLimit + HotSeconds);
        }

        internal void ObserveHot(double now, double elapsed)
        {
            if (now >= Deadline || !(elapsed > HotSeconds)) return;
            double credit = Math.Min(ShowcaseSmoke.HotLimitSeconds, elapsed);
            Deadline += credit - HotSeconds;
            HotSeconds = credit;
        }
    }

    [InitializeOnLoad]
    public static class ShowcaseTools
    {
        public const string ScenePath = "Assets/FrameworkShowcase/Scenes/FrameworkShowcase.unity";
        private const string SmokeKey = "GGFramework.ShowcaseSmoke";
        private const string StartupSmokeKey = "GGFramework.StartupSmoke";
        private const string ExitKey = "GGFramework.ShowcaseSmoke.Exit";
        private const string RequestKey = SmokeKey + ".Requested";
        private static SmokeDeadline watchdog;
        private static bool finished;
        private static string phase;
        private static double started, phaseStarted, lastTick, maxGap;
        private static int phaseChecks;

        private static void AwaitPlayMode()
        {
            started = phaseStarted = lastTick = SessionState.GetFloat(RequestKey, -1);
            watchdog = null;
            finished = false;
            phase = "entering-play-mode";
            phaseChecks = 0;
            maxGap = 0;
        }

        private static void Tick(double now)
        {
            maxGap = Math.Max(maxGap, now - lastTick);
            lastTick = now;
        }

        private static void Stage(string next, int checks)
        {
            if (finished) return;
            double now = EditorApplication.timeSinceStartup;
            Tick(now);
            double remaining = (watchdog?.Deadline ?? started + SmokeDeadline.EntryWindow) - now;
            bool terminal = next == "success" || next == "failure";
            if (!terminal && remaining <= 0) throw new TimeoutException(TimeoutMessage(now));
            if (!terminal) watchdog.Advance(now, checks);
            Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null, "{0}", FormattableString.Invariant(
                $"[SmokeTiming] phase={phase} next={next} totalMs={(now - started) * 1000:F0} phaseMs={(now - phaseStarted) * 1000:F0} gapMs={maxGap * 1000:F0} checks={checks} delta={checks - phaseChecks} leftMs={remaining * 1000:F0} hotMs={(watchdog?.HotSeconds ?? 0) * 1000:F0}"));
            phase = next;
            phaseStarted = now;
            phaseChecks = checks;
            maxGap = 0;
        }

        static ShowcaseTools()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            if (SessionState.GetBool(SmokeKey, false))
            {
                AwaitPlayMode();
                EditorApplication.update += Watchdog;
            }
        }

        [MenuItem("GGFramework/Demo/Open Showcase")]
        public static void Open()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(StartupShowcase.ScenePath);
        }

        [MenuItem("GGFramework/Demo/Play Showcase")]
        public static void Play()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (!File.Exists(Path.Combine(Application.streamingAssetsPath, "ShowcaseBundles/manifest.json")) ||
                !File.Exists(Path.Combine(Application.streamingAssetsPath, "ShowcaseBundles/Releases/legacy.json")))
                BuildSampleBundles();
            EditorSceneManager.OpenScene(StartupShowcase.ScenePath);
            EditorApplication.isPlaying = true;
        }

        [MenuItem("GGFramework/Demo/Play Client Startup")]
        public static void PlayClientStartup() => Play();

        [MenuItem("GGFramework/Demo/Modules/Play Feature Lobby")]
        public static void PlayFeatureLobby() => PlayModule(ScenePath);

        [MenuItem("GGFramework/Demo/Modules/Play UGUI Sample")]
        public static void PlayUguiSample() => PlayModule(ShowcaseUguiNavigation.ScenePath);

        private static void PlayModule(string scene)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(scene);
            EditorApplication.isPlaying = true;
        }

        [MenuItem("GGFramework/Demo/Run Startup Smoke Tests")]
        public static void RunStartupSmokeTests() => BeginSmoke(StartupShowcase.ScenePath, true);

        [MenuItem("GGFramework/Demo/Run Smoke Tests")]
        public static void RunSmokeTests() => BeginSmoke(ScenePath, false);

        private static void BeginSmoke(string scene, bool startup)
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play Mode before running smoke tests.");
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (!File.Exists(Path.Combine(Application.streamingAssetsPath, "ShowcaseBundles/manifest.json")))
                throw new InvalidOperationException("Run GGFramework/Demo/Build Sample Bundles before smoke tests.");
            SessionState.SetBool(SmokeKey, true);
            SessionState.SetBool(StartupSmokeKey, startup);
            SessionState.SetInt(ExitKey, 1);
            SessionState.SetFloat(RequestKey, (float)EditorApplication.timeSinceStartup);
            AwaitPlayMode();
            EditorApplication.update -= Watchdog;
            EditorApplication.update += Watchdog;
            if (!Application.isBatchMode)
            {
                OpenSmokeScene(scene);
                return;
            }

            // Let the editor's startup menu and search callbacks run before the
            // Play Mode reload. This wait is part of the original entry budget.
            EditorApplication.delayCall += () =>
            {
                if (finished || !SessionState.GetBool(SmokeKey, false)) return;
                double now = EditorApplication.timeSinceStartup;
                if (!SmokeDeadline.CanEnter(started, now))
                {
                    Finish(false, TimeoutMessage(now));
                    return;
                }
                Debug.Log(FormattableString.Invariant($"[SmokeEditorReady] pendingMs={(now - started) * 1000:F0}"));
                try { OpenSmokeScene(scene); }
                catch (Exception error) { Finish(false, error.ToString()); }
            };
        }

        private static void OpenSmokeScene(string scene)
        {
            EditorSceneManager.OpenScene(scene);
            EditorApplication.isPaused = false;
            EditorApplication.isPlaying = true;
        }

        [MenuItem("GGFramework/Demo/Build Sample Bundles")]
        public static void BuildSampleBundles()
        {
            BuildSampleBundlesForTarget(EditorUserBuildSettings.activeBuildTarget);
        }

        private static void BuildSampleBundlesForTarget(BuildTarget target)
        {
            string directory = Path.Combine(Application.streamingAssetsPath, "ShowcaseBundles");
            Directory.CreateDirectory(directory);
            var builds = new[]
            {
                new AssetBundleBuild { assetBundleName = "showcaseconfig", assetNames = new[] { FrameworkShowcase.BundleAsset } },
                new AssetBundleBuild { assetBundleName = FrameworkShowcase.GroupBundle, assetNames = FrameworkShowcase.GroupBundleAssets },
                new AssetBundleBuild { assetBundleName = FrameworkShowcase.GroupDependency, assetNames = new[] { FrameworkShowcase.GroupDependencyAsset } },
                HotUpdateBuild("v1"),
                HotUpdateBuild("v2")
            };
            var options = BuildAssetBundleOptions.ChunkBasedCompression;
            if (Array.Exists(builds, build => !File.Exists(Path.Combine(directory, build.assetBundleName))))
                options |= BuildAssetBundleOptions.ForceRebuildAssetBundle;

            var unityManifest = BuildPipeline.BuildAssetBundles(directory, builds, options, target);
            if (unityManifest == null) throw new Exception("Sample AssetBundle build failed.");
            string bundleFile = Path.Combine(directory, "showcaseconfig");
            BuildPipeline.GetCRCForAssetBundle(bundleFile, out uint crc);
            var info = new Loxodon.Framework.Bundles.BundleInfo("showcaseconfig", "", unityManifest.GetAssetBundleHash("showcaseconfig"),
                crc, new FileInfo(bundleFile).Length, "showcaseconfig", true, new[] { FrameworkShowcase.BundleAsset }, new string[0]);
            var manifest = new Loxodon.Framework.Bundles.BundleManifest(new System.Collections.Generic.List<Loxodon.Framework.Bundles.BundleInfo> { info }, "1.0.0");
            File.WriteAllText(Path.Combine(directory, "manifest.json"), manifest.ToJson());
            string groupsFile = Path.Combine(directory, FrameworkShowcase.GroupBundle);
            BuildPipeline.GetCRCForAssetBundle(groupsFile, out uint groupsCrc);
            var groupsInfo = new Loxodon.Framework.Bundles.BundleInfo(FrameworkShowcase.GroupBundle, "",
                unityManifest.GetAssetBundleHash(FrameworkShowcase.GroupBundle), groupsCrc, new FileInfo(groupsFile).Length,
                FrameworkShowcase.GroupBundle, true, FrameworkShowcase.GroupBundleAssets, Array.Empty<string>());
            var groupsManifest = new Loxodon.Framework.Bundles.BundleManifest(
                new System.Collections.Generic.List<Loxodon.Framework.Bundles.BundleInfo> { groupsInfo }, "1.0.0");
            File.WriteAllText(Path.Combine(directory, FrameworkShowcase.GroupManifest), groupsManifest.ToJson());
            foreach (string version in new[] { "v1", "v2", "v3" })
                PublishHotUpdateFixture(directory, unityManifest, version);
            BuildHotReleases.Build(directory);
            Debug.Log("Sample bundles built for " + target + " at " + directory);
        }

        private static AssetBundleBuild HotUpdateBuild(string version) => new AssetBundleBuild
        {
            assetBundleName = ShowcaseHotUpdateFixture.BundleName(version),
            assetNames = new[] { ShowcaseHotUpdateFixture.AssetPath(version) }
        };

        private static void PublishHotUpdateFixture(string directory, AssetBundleManifest unityManifest, string version)
        {
            var build = HotUpdateBuild(version);
            string release = Path.Combine(directory, "HotUpdate", version);
            Directory.CreateDirectory(release);
            string bundle = Path.Combine(directory, build.assetBundleName);
            BuildPipeline.GetCRCForAssetBundle(bundle, out uint crc);
            var info = new Loxodon.Framework.Bundles.BundleInfo(build.assetBundleName, "",
                unityManifest.GetAssetBundleHash(build.assetBundleName), crc, new FileInfo(bundle).Length,
                build.assetBundleName, true, build.assetNames, Array.Empty<string>());
            var manifest = new Loxodon.Framework.Bundles.BundleManifest(
                new System.Collections.Generic.List<Loxodon.Framework.Bundles.BundleInfo> { info }, version);
            string manifestPath = Path.Combine(release, Loxodon.Framework.Bundles.BundleSetting.ManifestFilename);
            File.WriteAllText(manifestPath, manifest.ToJson());
            File.WriteAllText(Path.Combine(release, ShowcaseHotUpdateFixture.ChecksumsFile),
                JsonUtility.ToJson(new ShowcaseHotUpdateFixture.Checksums
                {
                    manifestSha256 = ShowcaseHotUpdateFixture.Sha256(manifestPath),
                    bundleSha256 = ShowcaseHotUpdateFixture.Sha256(bundle)
                }));
        }

        [MenuItem("GGFramework/Demo/Build Windows Showcase")]
        public static void BuildWindowsShowcase() => BuildWindows(BuildOptions.Development, "output/showcase");

        [MenuItem("GGFramework/Demo/Build Windows Release Showcase")]
        public static void BuildWindowsReleaseShowcase() => BuildWindows(BuildOptions.None, "output/showcase-release");

        public static void BuildStarFlightProbe()
        {
#if GG_DEMO_NO_DIAGNOSTICS
            BuildWindows(BuildOptions.Development, "output/star-no-diagnostics");
#else
            throw new InvalidOperationException("Expected GG_DEMO_NO_DIAGNOSTICS");
#endif
        }

        private static void BuildWindows(BuildOptions options, string output)
        {
            var enabled = Array.FindAll(EditorBuildSettings.scenes, scene => scene.enabled);
            var scenes = Array.ConvertAll(enabled, scene => scene.path);
            if (scenes.Length == 0 || scenes[0] != StartupShowcase.ScenePath ||
                !Array.Exists(scenes, scene => scene == ScenePath) ||
                !Array.Exists(scenes, scene => scene == ShowcaseUguiNavigation.ScenePath))
                throw new InvalidOperationException("Enable ClientStartup as the first build scene and keep the lobby and UGUI sample enabled.");

            BuildSampleBundlesForTarget(BuildTarget.StandaloneWindows64);
            const string room = "Assets/FrameworkShowcase/Scenes/PerformanceRoom.unity";
            if (!Array.Exists(scenes, scene => scene == room))
            {
                Array.Resize(ref scenes, scenes.Length + 1);
                scenes[scenes.Length - 1] = room;
            }
            Directory.CreateDirectory(output);
            var previousHttpPolicy = PlayerSettings.insecureHttpOption;
            try
            {
                // The development showcase talks to its own loopback HTTP fixture.
                PlayerSettings.insecureHttpOption = InsecureHttpOption.DevelopmentOnly;
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = scenes,
                    locationPathName = output + "/GGFrameworkDemo.exe",
                    target = BuildTarget.StandaloneWindows64,
                    options = options
                });
                if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                    throw new Exception("Showcase Player build failed: " + report.summary.result);
            }
            finally
            {
                PlayerSettings.insecureHttpOption = previousHttpPolicy;
            }
        }

        private static string TimeoutMessage(double now) => FormattableString.Invariant(
            $"Smoke watchdog timeout phase={phase} totalMs={(now - started) * 1000:F0} phaseMs={(now - phaseStarted) * 1000:F0} boundaryChecks={phaseChecks} gapMs={maxGap * 1000:F0}");

        private static void Watchdog()
        {
            if (!SessionState.GetBool(SmokeKey, false)) { EditorApplication.update -= Watchdog; return; }
            double now = EditorApplication.timeSinceStartup;
            Tick(now);
            if (watchdog == null ? !SmokeDeadline.CanEnter(started, now) : now >= watchdog.Deadline)
                Finish(false, TimeoutMessage(now));
            else EditorApplication.QueuePlayerLoopUpdate();
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(SmokeKey, false)) return;
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                if (finished || watchdog != null) return;
                double now = EditorApplication.timeSinceStartup;
                if (!SmokeDeadline.CanEnter(started, now))
                {
                    Finish(false, TimeoutMessage(now));
                    return;
                }
                Debug.Log($"[SmokeInitialization] playModeMs={(now - started) * 1000:F0}");
                SessionState.EraseFloat(RequestKey);
                started = phaseStarted = lastTick = now;
                maxGap = 0;
                phase = "play-mode";
                watchdog = new SmokeDeadline(now);
                EditorApplication.isPaused = false;
                Application.runInBackground = true;
                if (SessionState.GetBool(StartupSmokeKey, false))
                {
                    RunStartup();
                    return;
                }
                var demo = UnityEngine.Object.FindFirstObjectByType<FrameworkShowcase>();
                if (demo == null) { Finish(false, "Showcase scene failed to initialize."); return; }
                // The hot-update suite has its own 240s hard limit and 40s stall check.
                // Credit elapsed time only when new assertions arrive, never on idle frames.
                demo.StartCoroutine(ShowcaseSmoke.RunEditor(demo, Finish, elapsed =>
                    watchdog.ObserveHot(EditorApplication.timeSinceStartup, elapsed), Stage));
            }
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                SessionState.EraseFloat(RequestKey);
                SessionState.SetBool(SmokeKey, false);
                SessionState.SetBool(StartupSmokeKey, false);
                EditorApplication.update -= Watchdog;
                if (Application.isBatchMode) EditorApplication.Exit(SessionState.GetInt(ExitKey, 1));
            }
        }

        private static async void RunStartup()
        {
            try
            {
                var demo = UnityEngine.Object.FindFirstObjectByType<StartupShowcase>();
                if (!demo) throw new InvalidOperationException("Startup scene failed to initialize.");
                Finish(true, await demo.VerifyStagesAsync(Stage));
            }
            catch (Exception error)
            {
                Finish(false, error.ToString());
            }
        }

        private static void Finish(bool success, string report)
        {
            if (finished) return;
            double now = EditorApplication.timeSinceStartup;
            if (success && now >= watchdog.Deadline)
            {
                success = false;
                report = TimeoutMessage(now);
            }
            Stage(success ? "success" : "failure", phaseChecks);
            finished = true;
            EditorApplication.update -= Watchdog;
            Directory.CreateDirectory("Logs");
            bool startup = SessionState.GetBool(StartupSmokeKey, false);
            string path = startup ? "Logs/startup-results.txt" : "Logs/showcase-smoke-results.txt";
            var args = Environment.GetCommandLineArgs();
            int output = Array.IndexOf(args, "--showcase-output");
            if (startup && Array.IndexOf(args, "--showcase-star-phase") >= 0 && output >= 0 && output + 1 < args.Length)
                path = Path.Combine(args[output + 1], "startup-results.txt");
            File.WriteAllText(path, startup && success ? report : (success ? "SUCCESS\n" : "FAILURE\n") + report);
            SessionState.SetInt(ExitKey, success ? 0 : 1);
            if (success) Debug.Log(report); else Debug.LogError(report);
            // A failed deferred launch never emits EnteredEditMode.
            if (!success && Application.isBatchMode && !EditorApplication.isPlayingOrWillChangePlaymode)
            {
                SessionState.EraseFloat(RequestKey);
                SessionState.SetBool(SmokeKey, false);
                SessionState.SetBool(StartupSmokeKey, false);
                EditorApplication.Exit(1);
                return;
            }
            EditorApplication.isPlaying = false;

        }
    }
}
