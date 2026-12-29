using System;
using GGFramework.Core.Memory;
using PackagedUi = GGFramework.GGUI.UISystem;

namespace GGFramework.MemoryIntegration
{
    public static class GGUIMemory
    {
        public static MemoryAccount Hierarchy(long budget, Func<PackagedUi> get, Func<UnityEngine.Transform> root,
            Func<long> cachedViewBytes, Func<bool> idle, Action clearViews)
            => MemoryAccount.Owned("GGUI", budget, () =>
            {
                var ui = get();
                return ui ? TreeBytes(root()) : 0;
            }, cachedViewBytes, idle, clearViews, MemoryBasis.Mixed);

        // Only native nodes owned by the UI. Do not traverse referenced sprites, fonts or materials.
        static long TreeBytes(UnityEngine.Transform node)
        {
            long bytes = UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(node)
                + UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(node.gameObject);
            for (int i = 0; i < node.childCount; i++) bytes += TreeBytes(node.GetChild(i));
            return bytes;
        }
    }
}
