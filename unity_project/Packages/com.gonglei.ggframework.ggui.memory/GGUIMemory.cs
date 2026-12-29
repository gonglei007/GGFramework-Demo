using System;
using GGFramework.Core.Memory;
using PackagedUi = GGFramework.GGUI.UISystem;

namespace GGFramework.MemoryIntegration
{
    public static class GGUIMemory
    {
        public static MemoryAccount Hierarchy(long budget, Func<PackagedUi> get, Func<UnityEngine.Transform> root,
            Func<long> cachedViewBytes, Func<bool> idle, Action clearViews)
        {
            var probe = new NativeMemoryProbe();
            return MemoryAccount.Owned("GGUI", budget, () => get() ? probe.Tree(root()) : 0,
                cachedViewBytes, idle, clearViews, MemoryBasis.Mixed);
        }

        // Supply only UI-owned textures. Borrowed sprites stay in the resource account.
        public static MemoryAccount Atlas(long budget, Func<UnityEngine.Texture2D> atlas)
            => new MemoryAccount("GGUI", budget, () => new MemoryUsage(TextureFootprint.Bytes(atlas())),
                basis: MemoryBasis.GraphicsFormat);
    }
}
