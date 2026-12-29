using System;
using GGFramework.Core.Memory;
using GGFramework.GGRendering.Effects;

namespace GGFramework.MemoryIntegration
{
    public static class GGRenderingMemory
    {
        public static MemoryAccount MeasuredEffects(long budget, Func<EffectPlayer> get, Func<bool> canUnload,
            Action unload, Func<long> exclusiveNative)
        {
            var probe = new NativeMemoryProbe();
            return MemoryAccount.Owned("GGRendering", budget, () => 0, () =>
            {
                var player = get();
                return player ? checked(probe.Tree(player.transform) + exclusiveNative()) : 0;
            }, () => Idle(get(), canUnload), unload, MemoryBasis.UnityObject);
        }

        static bool Idle(EffectPlayer player, Func<bool> canUnload) =>
            player && player.ActiveCount == 0 && canUnload();

        public static MemoryAccount Preview(long budget, Func<EffectPlayer> get,
            Func<UnityEngine.RenderTexture> preview, Func<bool> canUnload, Action unload)
            => MemoryAccount.Owned("GGRendering", budget, () => 0, () => TextureFootprint.Bytes(preview()),
                () => Idle(get(), canUnload), unload, MemoryBasis.GraphicsFormat);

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
