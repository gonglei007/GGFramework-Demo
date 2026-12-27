using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using GGFramework.GGRendering.Effects;
using UnityEngine;

namespace GGFramework.Demo
{
    public static partial class ShowcaseSmoke
    {
        // The prefab emits once at t=0. A later polling frame can miss the whole burst.
        // Sample the live system at activation, before yielding control to the smoke runner.
        private static async Task<(EffectPlayback handle, GameObject instance)> ProbeHit(ShowcaseHitScope scope,
            Task<EffectPlayback> load, List<string> passed)
        {
            var first = await load;
            var instance = first.Instance;
            var particles = instance ? instance.GetComponent<ParticleSystem>() : null;
            if (!first.IsPlaying || !particles || !particles.isPlaying)
                throw new System.InvalidOperationException($"Hit did not start on frame {Time.frameCount}");

            // Step only the smoke instance if Unity has not yet simulated the first frame.
            // Never restart the system or inject particles. A disabled emitter must fail.
            if (particles.time == 0 && particles.particleCount == 0)
                particles.Simulate(1f / 60f, withChildren: false, restart: false, fixedTimeStep: false);
            Debug.Log($"[Hit probe] frame={Time.frameCount} time={particles.time} count={particles.particleCount}");
            Check(first.IsPlaying && particles.particleCount > 0 && scope.Leases == 1,
                "Effects plays real hit particles with a resource lease", passed);
            first.Stop();
            Check(!first.IsPlaying && !instance.activeSelf && particles.particleCount == 0 &&
                scope.Player.CountIdle(ShowcaseHitScope.Hit) == 1, "Effects early stop clears and pools the instance", passed);
            return (first, instance);
        }

        private static IEnumerator ExerciseHitEffects(FrameworkShowcase demo, List<string> passed)
        {
            var scope = demo.OpenHitScene();
            var load = scope.PlayAsync();
            Check(!load.IsCompleted && scope.Reads == 1, "Effects starts an asynchronous GGResource read", passed);
            var probe = ProbeHit(scope, load, passed);
            yield return Until(() => probe.IsCompleted, "GGResource effect load and hit emission");
            var (first, instance) = probe.GetAwaiter().GetResult();

            // Leave a normal playback untouched. Delay observation past the burst and lease.
            var delayed = scope.PlayAsync();
            yield return Until(() => delayed.IsCompleted, "Delayed hit playback");
            var natural = delayed.GetAwaiter().GetResult();

            var particles = instance.GetComponent<ParticleSystem>();
            Check(natural.Instance == instance && natural.IsPlaying && particles.isPlaying && instance.activeSelf,
                "Effects starts the pooled burst without manual simulation", passed);
            yield return Until(() => !natural.IsPlaying, "Default hit duration elapses");
            Check(!instance.activeSelf && particles.particleCount == 0 && scope.Leases == 1 &&
                scope.Player.CountIdle(ShowcaseHitScope.Hit) == 1,
                "Effects late observer sees the expired burst cleared and pooled", passed);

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
