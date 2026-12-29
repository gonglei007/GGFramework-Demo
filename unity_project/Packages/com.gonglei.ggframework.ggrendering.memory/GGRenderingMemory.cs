using System;
using GGFramework.Core.Memory;
using GGFramework.GGRendering.Effects;

namespace GGFramework.MemoryIntegration
{
    public static class GGRenderingMemory
    {
        public static MemoryAccount Effects(long budget, Func<EffectPlayer> get, long instanceBytes,
            string[] uniqueKeys, Func<bool> canUnload, Action unload)
            => MemoryAccount.Owned("GGRendering", budget, () => 0, () =>
            {
                var player = get();
                if (!player) return 0;
                long instances = player.ActiveCount;
                foreach (var key in uniqueKeys) instances += player.CountIdle(key);
                return checked(instances * instanceBytes);
            }, () =>
            {
                var player = get();
                return player && player.ActiveCount == 0 && canUnload();
            }, unload);
    }
}
