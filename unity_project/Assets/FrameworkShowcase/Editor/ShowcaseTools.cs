using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GGFramework.Demo.Editor
{
    [InitializeOnLoad]
    public static class ShowcaseTools
    {
        public const string ScenePath = "Assets/FrameworkShowcase/Scenes/FrameworkShowcase.unity";
        private const string SmokeKey = "GGFramework.ShowcaseSmoke";
        private const string StartupSmokeKey = "GGFramework.StartupSmoke";
        private const string ExitKey = "GGFramework.ShowcaseSmoke.Exit";
        private static double deadline;

        static ShowcaseTools()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            if (SessionState.GetBool(SmokeKey, false))
            {
                deadline = EditorApplication.timeSinceStartup + 100;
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
            deadline = EditorApplication.timeSinceStartup + 100;
            EditorApplication.update -= Watchdog;
            EditorApplication.update += Watchdog;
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
        public static void BuildWindowsShowcase()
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
            Directory.CreateDirectory("output/showcase");
            var previousHttpPolicy = PlayerSettings.insecureHttpOption;
            try
            {
                // The development showcase talks to its own loopback HTTP fixture.
                PlayerSettings.insecureHttpOption = InsecureHttpOption.DevelopmentOnly;
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = scenes,
                    locationPathName = "output/showcase/GGFrameworkDemo.exe",
                    target = BuildTarget.StandaloneWindows64,
                    options = BuildOptions.Development
                });
                if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                    throw new Exception("Showcase Player build failed: " + report.summary.result);
            }
            finally
            {
                PlayerSettings.insecureHttpOption = previousHttpPolicy;
            }
        }

        private static void Watchdog()
        {
            if (!SessionState.GetBool(SmokeKey, false)) { EditorApplication.update -= Watchdog; return; }
            EditorApplication.QueuePlayerLoopUpdate();
            if (EditorApplication.timeSinceStartup > deadline) Finish(false, "Smoke watchdog timeout (100s plus observed hot update progress).");
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(SmokeKey, false)) return;
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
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
                double ordinaryDeadline = deadline;
                demo.StartCoroutine(ShowcaseSmoke.Run(demo, Finish, elapsed =>
                    deadline = ordinaryDeadline + Math.Min(240, elapsed)));
            }
            if (state == PlayModeStateChange.EnteredEditMode)
            {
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
                Finish(true, await demo.VerifyAsync());
            }
            catch (Exception error)
            {
                Finish(false, error.ToString());
            }
        }

        private static void Finish(bool success, string report)
        {
            Directory.CreateDirectory("Logs");
            bool startup = SessionState.GetBool(StartupSmokeKey, false);
            string path = startup ? "Logs/startup-results.txt" : "Logs/showcase-smoke-results.txt";
            File.WriteAllText(path, startup && success ? report : (success ? "SUCCESS\n" : "FAILURE\n") + report);
            SessionState.SetInt(ExitKey, success ? 0 : 1);
            if (success) Debug.Log(report); else Debug.LogError(report);
            EditorApplication.isPlaying = false;

        }
    }
}
