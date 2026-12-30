using System;
using System.IO;
using System.Linq;
using GGFramework.GGHotUpdate.Editor;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Player;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class MatrixBuild
{
    public static void Run()
    {
        var target = EditorUserBuildSettings.activeBuildTarget;
        bool apk = target == BuildTarget.Android;
        var platform = apk ? NamedBuildTarget.Android : NamedBuildTarget.Standalone;
        PlayerSettings.SetScriptingBackend(platform, ScriptingImplementation.IL2CPP);
        PlayerSettings.insecureHttpOption = InsecureHttpOption.DevelopmentOnly;
        PlayerSettings.SetApplicationIdentifier(platform, "com.gonglei.ggframework.matrix");
        if (apk) PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        if (!EditorSceneManager.SaveScene(scene, "Assets/Matrix.unity")) throw new IOException("Scene");
        var output = "Output/" + target;
        Directory.CreateDirectory(output);
        var build = new BuildPlayerOptions { scenes = new[] { "Assets/Matrix.unity" },
            target = target, options = BuildOptions.Development,
            locationPathName = output + (apk ? "/Matrix.apk" : "/Player/Matrix.exe") };
        EditorUserBuildSettings.development = true;
#if GG_HYBRID
        Bootstrap.Install();
        HybridCLR.Commands.PrebuildCommand.GenerateAll();
        var stripped = HybridCLR.SettingsUtil.GetAssembliesPostIl2CppStripDir(target);
        Directory.CreateDirectory("Assets/Resources");
        File.Copy(Path.Combine(stripped, "mscorlib.dll"), "Assets/Resources/MatrixMetadata.bytes", true);
        AssetDatabase.Refresh();
#endif
        var source = output + "/Input";
        var dest = output + "/Origin-" + Guid.NewGuid().ToString("N");
        File.WriteAllText(output + "/origin-path.txt", Path.GetFileName(dest));
        for (int n = 1; n <= 2; ++n)
        {
            string v = "v" + n;
            Directory.CreateDirectory(source + "/table");
            Directory.CreateDirectory(source + "/bundle");
            File.WriteAllText(source + "/table/items.csv", "id,coins\n1," + (10*n));
            string asset = "Assets/Payload" + v + ".txt";
            File.WriteAllText(asset, "Bundle " + v);
            AssetDatabase.ImportAsset(asset);
            var bundle = new AssetBundleBuild { assetBundleName = "payload" + v, assetNames = new[] { asset } };
            if (!BuildPipeline.BuildAssetBundles(source + "/bundle", new[] { bundle },
                BuildAssetBundleOptions.ForceRebuildAssetBundle, target)) throw new Exception("Bundle failed");
            ReleaseGroupRule Rule(string group, string include) => new ReleaseGroupRule {
                group = group, version = v, source = source + "/" + group, include = new[] { include } };
            var profile = new ReleaseProfile { output = dest, version = v, runtime = "None",
                activation = "Immediate", host = "matrix-" + target,
                groups = new[] { Rule("table","items.csv"), Rule("bundle",bundle.assetBundleName) } };
#if GG_HYBRID
            string dir = "Library/MatrixDll/" + target + "/" + v;
            Directory.CreateDirectory(dir);
            var settings = new ScriptCompilationSettings { target = target,
                group = BuildPipeline.GetBuildTargetGroup(target), options = ScriptCompilationOptions.DevelopmentBuild,
                extraScriptingDefines = n == 2 ? new[] { "DOUBLE_REWARD" } : Array.Empty<string>() };
            PlayerBuildInterface.CompilePlayerScripts(settings,dir);
            Directory.CreateDirectory(source + "/code");
            File.Copy(dir + "/MatrixRules.dll",source + "/code/MatrixRules.dll.bytes",true);
            profile.runtime = "HybridCLR";
            profile.activation = "NextLaunch";
            profile.groups = profile.groups.Append(Rule("code","MatrixRules.dll.bytes")).ToArray();
#endif
            ReleasePublisher.PublishProfile(profile, ReleasePublisher.Preview(profile));
        }
        if (BuildPipeline.BuildPlayer(build).summary.result != BuildResult.Succeeded)
            throw new Exception("Matrix build failed");
        Debug.Log("MATRIX BUILD PASS " + target);
    }
}
