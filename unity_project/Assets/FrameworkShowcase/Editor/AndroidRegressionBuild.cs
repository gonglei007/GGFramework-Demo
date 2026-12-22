#if UNITY_ANDROID
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace GGFramework.Demo.Editor
{
    // Batch entry point for a disposable checkout. Never sign with the project's release key.
    public static class AndroidRegressionBuild
    {
        public static void Build()
        {
            if (!Application.isBatchMode || EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                throw new InvalidOperationException("Use -batchmode -buildTarget Android in a fresh checkout.");
            string[] scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (scenes.FirstOrDefault() != StartupShowcase.ScenePath || !scenes.Contains(ShowcaseTools.ScenePath)
                || !scenes.Contains(ShowcaseUguiNavigation.ScenePath))
                throw new InvalidOperationException("Missing Android showcase scenes.");

            string revision = Environment.GetEnvironmentVariable("GGF_ANDROID_COMMIT");
            if (revision == null || !System.Text.RegularExpressions.Regex.IsMatch(revision, "^[0-9a-f]{40}$"))
                throw new InvalidOperationException("Run Invoke-AndroidRegression.ps1 on a committed revision.");
            var target = NamedBuildTarget.Android;
            PlayerSettings.SetScriptingBackend(target, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.SetApplicationIdentifier(target, "com.gonglei.ggframework.demo.regression");
            PlayerSettings.Android.useCustomKeystore = false;
            PlayerSettings.Android.splitApplicationBinary = false;
            PlayerSettings.Android.buildApkPerCpuArchitecture = false;
            PlayerSettings.insecureHttpOption = InsecureHttpOption.DevelopmentOnly;
            EditorUserBuildSettings.buildAppBundle = false;
            EditorUserBuildSettings.exportAsGoogleAndroidProject = false;
            ShowcaseTools.BuildSampleBundles();
            var root = Path.Combine(Application.streamingAssetsPath, "ShowcaseBundles");
            var files = Directory.GetFiles(root, "*", SearchOption.AllDirectories)
                .Where(f => !f.EndsWith(".meta") && !f.EndsWith(".manifest") && !f.EndsWith("android-index.txt"))
                // Publishing artifacts are never requested by the runtime. removed.txt can be empty.
                .Where(f => Path.GetFileName(f) != "removed.txt" && Path.GetFileName(f) != "delta.zip")
                .Select(f => Path.GetRelativePath(root, f).Replace('\\', '/')).OrderBy(f => f, StringComparer.Ordinal);
            File.WriteAllLines(Path.Combine(root, "android-index.txt"), files);
            File.WriteAllText(Path.Combine(Application.streamingAssetsPath, "ggf-revision.txt"), revision);
            AssetDatabase.Refresh();
            Directory.CreateDirectory("output/android");
            var build = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = "output/android/Showcase.apk",
                target = BuildTarget.Android,
                extraScriptingDefines = new[] { "GGF_ANDROID_REGRESSION" },
                options = BuildOptions.Development
            });
            if (build.summary.result != BuildResult.Succeeded || build.summary.totalErrors != 0)
                throw new InvalidOperationException("Android build failed: " + build.summary.result);
        }
    }
}
#endif
