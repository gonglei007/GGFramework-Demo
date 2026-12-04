using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Loxodon.Framework.Bundles;
using UnityEngine;
using Path = System.IO.Path;
using SafeDownloadSystem = GGFramework.GGNetwork.DownloadSystem;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        public const string BundleAsset = "Assets/FrameworkShowcase/Resources/FrameworkShowcase/Config.json";
        public string BundleResult { get; private set; } = "先用菜单 GGFramework/Demo/Build Sample Bundles 生成当前平台示例包。";
        private bool bundleBusy;
        public bool BundleBusy { get { return bundleBusy; } }
        public bool HotUpdateBusy { get; private set; }
        public bool HotUpdateSucceeded { get; private set; }
        public string HotUpdateReport { get; private set; } = "构建示例包后，可以验证热更切换和回退。";
        internal IReadOnlyList<string> HotUpdateChecks => hotUpdateChecks;
        private readonly List<string> hotUpdateChecks = new List<string>();
        private ShowcaseHotUpdate hotUpdate;
        private SafeDownloadSystem hotUpdateDownloads;

        public void RunHotUpdate()
        {
            if (HotUpdateBusy) return;
            HotUpdateSucceeded = false;
            string checksums = Path.Combine(Application.streamingAssetsPath, "ShowcaseBundles", "HotUpdate",
                "v3", ShowcaseHotUpdateFixture.ChecksumsFile);
            if (server == null || !File.Exists(checksums))
            {
                HotUpdateReport = "热更示例需要本机回环服务和 Build Sample Bundles 生成的示例包。";
                return;
            }

            DisposeHotUpdate();
            if (hotUpdateDownloads == null) hotUpdateDownloads = gameObject.AddComponent<ShowcaseDownloadOwner>();
            hotUpdate = new ShowcaseHotUpdate(hotUpdateDownloads, server.Address);
            hotUpdateChecks.Clear();
            HotUpdateBusy = true;
            HotUpdateReport = "正在通过 HTTP 下载并验证版本…";
            StartCoroutine(ShowcaseSmoke.RunExercise(hotUpdate.Exercise(hotUpdateChecks), hotUpdateChecks, (success, report) =>
            {
                HotUpdateBusy = false;
                HotUpdateSucceeded = success;
                HotUpdateReport = (success ? "已完成下载、校验、切换和回退。" : "热更验证失败。") + "\n" + report;
                Log(success ? "热更验证通过，已从 v2 回退并读取 v1。" : "热更验证失败：" + report);
            }));
        }

        private void DisposeHotUpdate()
        {
            try { hotUpdate?.Dispose(); }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                Debug.LogWarning("Could not remove the showcase update fixture: " + error.Message);
            }
            hotUpdate = null;
        }

        public void LoadSampleBundle()
        {
            if (bundleBusy) return;
            string directory = Path.Combine(Application.streamingAssetsPath, "ShowcaseBundles");
            string manifestFile = Path.Combine(directory, "manifest.json");
            if (!File.Exists(manifestFile)) { BundleResult = "示例 Bundle 尚未构建，请先运行 Build Sample Bundles。"; Log(BundleResult); return; }
            StartCoroutine(LoadBundleConfig(directory, manifestFile));
        }
        private IEnumerator LoadBundleConfig(string directory, string manifestFile)
        {
            bundleBusy = true;
            BundleManifest manifest;
            try { manifest = new BundleManifestLoader().Load(manifestFile); }
            catch (Exception e) { bundleBusy = false; BundleResult = "清单读取失败：" + e.Message; yield break; }
            using (var loader = new BundleResources(new SimplePathInfoParser("@"),
                new BundleManager(manifest, new FileAsyncBundleLoaderBuilder(new Uri(Path.GetFullPath(directory) + Path.DirectorySeparatorChar)))))
            {
                var result = loader.LoadAssetAsync<TextAsset>("showcaseconfig@" + BundleAsset);
                while (!result.IsDone) yield return null;
                BundleResult = result.Exception != null ? "Bundle 加载失败：" + result.Exception.Message
                    : result.Result == null ? "Bundle 内未找到配置" : "AssetBundle 加载成功：" + result.Result.text;
            }
            bundleBusy = false;
            Log(BundleResult);
        }

#if UNITY_EDITOR
        public void LoadSimulation()
        {
            if (!bundleBusy) StartCoroutine(LoadSimulationConfig());
        }
        private IEnumerator LoadSimulationConfig()
        {
            bundleBusy = true;
            using (var loader = new SimulationResources(new SimplePathInfoParser("@")))
            {
                var result = loader.LoadAssetAsync<TextAsset>("showcaseconfig@" + BundleAsset);
                while (!result.IsDone) yield return null;
                BundleResult = result.Exception != null ? "Simulation 失败：" + result.Exception.Message
                    : result.Result == null ? "Simulation 未找到配置" : "Simulation 加载成功：" + result.Result.text;
            }
            bundleBusy = false;
            Log(BundleResult);
        }
#endif
    }
}
