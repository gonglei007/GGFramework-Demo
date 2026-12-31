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
        var contract = new HybridContract {
            target = target.ToString(), hybridVersion = "10.0.0", strippedDirectory = stripped,
            bridgeFile = Path.Combine(HybridCLR.SettingsUtil.GeneratedCppDir, "MethodBridge.inc"),
            genericFile = "Assets/" + HybridCLR.Settings.HybridCLRSettings.instance.outputAOTGenericReferenceFile,
            assemblies = new[] { "MatrixMath", "MatrixRules" }, metadata = new[] { "mscorlib" },
            entryType = "MatrixEntry", entryMethod = "Grant", returnType = "System.Int32",
            parameters = new[] { "System.Int32" }
        };
        string host = contract.Fingerprint();
        File.WriteAllText(output + "/host.txt", host);
        File.WriteAllText("Assets/Resources/MatrixHost.txt", host);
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
            foreach (var name in contract.assemblies)
                File.Copy(dir + "/" + name + ".dll", source + "/code/" + name + ".dll.bytes", true);
            profile.hybrid = contract;
            profile.host = host;
            profile.runtime = "HybridCLR";
            profile.activation = "NextLaunch";
            profile.groups = profile.groups.Append(Rule("code","*.dll.bytes")).ToArray();
            if (n == 1)
            {
                void Reject(string reason, Action<HybridContract> mutate, bool rebind = false)
                {
                    var copy = JsonUtility.FromJson<ReleaseProfile>(JsonUtility.ToJson(profile));
                    mutate(copy.hybrid);
                    try
                    {
                        if (rebind) copy.host = copy.hybrid.Fingerprint();
                        ReleasePublisher.Preview(copy);
                    }
                    catch (InvalidDataException e) when (e.Message.Contains(reason)) { return; }
                    throw new Exception("Missing publisher gate: " + reason);
                }
                Reject("target", c => c.target = "Wrong");
                Reject("missing AOT", c => c.metadata = new[] { "Missing" });
                Reject("missing or empty", c => c.bridgeFile += ".missing");
                Reject("missing or empty", c => c.genericFile += ".missing");
                Reject("Player contract", c => c.hybridVersion += "-other");
                Reject("out-of-order", c => Array.Reverse(c.assemblies), true);
                Reject("entry signature", c => c.parameters[0] = "System.String", true);
                string first = source + "/code/MatrixMath.dll.bytes";
                File.Copy(dir + "/MatrixRules.dll", first, true);
                try { Reject("DLL identity", _ => { }); }
                finally { File.Copy(dir + "/MatrixMath.dll", first, true); }
                Debug.Log("MATRIX CONTRACT PASS " + target);
            }
#endif
            ReleasePublisher.PublishProfile(profile, ReleasePublisher.Preview(profile));
        }
        if (apk)
        {
            // GenerateAll can leave export mode enabled if a previous build was interrupted.
            EditorUserBuildSettings.exportAsGoogleAndroidProject = false;
            EditorUserBuildSettings.buildAppBundle = false;
            if (Directory.Exists(build.locationPathName))
                throw new IOException("Move the previous Gradle export out of " + build.locationPathName);
        }
        if (BuildPipeline.BuildPlayer(build).summary.result != BuildResult.Succeeded ||
            (apk && !File.Exists(build.locationPathName)))
            throw new Exception("Matrix build failed");
        Debug.Log("MATRIX BUILD PASS " + target);
    }
}
