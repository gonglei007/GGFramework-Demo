#if GG_HYBRID
using System;
using UnityEditor;
using UnityEditor.Build;
using HybridCLR.Installer;
using HybridCLR.Settings;

public static class Bootstrap
{
    public static void Install()
    {
        var target = EditorUserBuildSettings.activeBuildTarget;
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.FromBuildTargetGroup(BuildPipeline.GetBuildTargetGroup(target)),
            ScriptingImplementation.IL2CPP);
        var config = HybridCLRSettings.instance;
        config.enable = true;
        config.hotUpdateAssemblies = new[] { "MatrixMath", "MatrixRules" };
        HybridCLRSettings.Save();
        var installer = new InstallerController();
        if (!installer.HasInstalledHybridCLR())
            installer.InstallFromLocal(Environment.GetEnvironmentVariable("GG_LIBIL2CPP"));
        if (!installer.HasInstalledHybridCLR()) throw new Exception("HybridCLR installation failed");
    }
}
#endif
