using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace GGFramework.Demo
{
    public static partial class ShowcaseSmoke
    {
        private static IEnumerator ExerciseHitEffects(FrameworkShowcase demo, List<string> passed)
        {
            var scope = demo.OpenHitScene();
            var load = scope.PlayAsync();
            Check(!load.IsCompleted && scope.Reads == 1, "Effects starts an asynchronous GGResource read", passed);
            yield return Until(() => load.IsCompleted, "GGResource effect load");
            var first = load.GetAwaiter().GetResult();
            var instance = first.Instance;
            var particles = instance.GetComponent<ParticleSystem>();
            yield return Until(() => particles.particleCount > 0, "Hit particles emit");
            Check(first.IsPlaying && scope.Leases == 1, "Effects plays real hit particles with a resource lease", passed);
            first.Stop();
            Check(!first.IsPlaying && !instance.activeSelf && particles.particleCount == 0 &&
                scope.Player.CountIdle(ShowcaseHitScope.Hit) == 1, "Effects early stop clears and pools the instance", passed);

            var replay = scope.PlayAsync();
            yield return Until(() => replay.IsCompleted, "Pooled effect playback");
            var active = replay.GetAwaiter().GetResult();
            first.Stop();
            Check(active.Instance == instance && active.IsPlaying && scope.Reads == 1,
                "Effects reuses the same instance and ignores stale stops", passed);
            var second = scope.PlayAsync();
            yield return Until(() => second.IsCompleted, "Concurrent effect playback");
            var idle = second.GetAwaiter().GetResult();
            var idleInstance = idle.Instance;
            Check(scope.PrefabHolds(ShowcaseHitScope.Hit) == 1 && scope.Reads == 1 && scope.Leases == 1,
                "Groups concurrent effects share one prefab handle", passed);
            idle.Stop();
            yield return demo.CloseHitScene();
            Check(!scope.Scene.isLoaded && !instance && !idleInstance && !active.IsPlaying && scope.Leases == 0 &&
                scope.PrefabHolds(ShowcaseHitScope.Hit) == 0,
                "Effects scene unload clears active and idle instances and releases the prefab", passed);

            var pendingScope = demo.OpenHitScene();
            var pending = pendingScope.PlayAsync();
            yield return demo.CloseHitScene();
            yield return Until(() => pending.IsCompleted, "Effect cancelled on scene unload");
            Check(pending.IsCanceled && pendingScope.Leases == 0 && pendingScope.PrefabHolds(ShowcaseHitScope.Hit) == 0,
                "Effects cancels a pending load when the owner scene unloads", passed);

            var reopened = demo.OpenHitScene();
            var shortHit = reopened.PlayAsync(.2f);
            yield return Until(() => shortHit.IsCompleted, "Effect can load in a new scene");
            var shortPlayback = shortHit.GetAwaiter().GetResult();
            yield return Until(() => !shortPlayback.IsPlaying, "Effect duration elapses");
            Check(reopened.Reads == 1 && reopened.Player.CountIdle(ShowcaseHitScope.Hit) == 1,
                "Effects reopens after unload and automatically pools at the end of playback", passed);
            yield return demo.CloseHitScene();
        }
    }
}
