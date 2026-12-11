using System.Collections;
using System.Collections.Generic;
using GGFramework.GGRendering.Effects;
using UnityEngine;

namespace GGFramework.Demo
{
    public static partial class ShowcaseSmoke
    {
        private static IEnumerator ExerciseVisualEffects(FrameworkShowcase demo, List<string> passed)
        {
            var scope = demo.OpenHitScene();
            var ring = scope.PlayAsync(ShowcaseHitScope.Ring);
            var trail = scope.PlayAsync(ShowcaseHitScope.Trail);
            yield return Until(() => ring.IsCompleted && trail.IsCompleted, "2D Effects load");
            var wave = ring.GetAwaiter().GetResult();
            var sparks = trail.GetAwaiter().GetResult();
            var sprite = wave.Instance.GetComponentInChildren<SpriteRenderer>();
            var particles = sparks.Instance.GetComponent<ParticleSystem>();
            var baseScale = Vector3.one;
            yield return Until(() => sprite.transform.localScale != baseScale && particles.particleCount > 0, "2D Effects animate");
            Check(scope.Reads == 2 && scope.Leases == 2 && sprite.sprite && sprite.color.a < 1,
                "Effects loads two 2D prefabs in parallel and animates their sprite and particles", passed);

            var id = wave.Instance.GetInstanceID();
            wave.Stop();
            Check(sprite.transform.localScale == baseScale && Mathf.Approximately(sprite.color.a, 1),
                "Effects resets pooled sprite scale and opacity on stop", passed);
            var replay = scope.PlayAsync(ShowcaseHitScope.Ring);
            yield return Until(() => replay.IsCompleted, "Replaying shockwave");
            Check(replay.GetAwaiter().GetResult().Instance.GetInstanceID() == id && scope.Reads == 2,
                "Effects replays a 2D shockwave without reloading", passed);

            var motion = scope.CameraMotion;
            var camera = motion.GetComponent<Camera>();
            var home = camera.transform.localPosition;
            float size = camera.orthographicSize;
            float oldTimeScale = Time.timeScale;
            try
            {
                Time.timeScale = 0;
                motion.Shake(.24f, .4f);
                motion.PunchZoom(.28f, .4f);
                yield return Until(() => camera.transform.localPosition != home && camera.orthographicSize < size,
                    "Camera shake and zoom update in unscaled time");
                yield return Until(() => !motion.IsShaking && !motion.IsZooming, "Camera effects end");
                Check(camera.transform.localPosition == home && camera.orthographicSize == size,
                    "Effects camera shake and zoom restore the pose and lens at timeScale zero", passed);

                scope.Overlay.Flash(Color.white, .4f);
                Check(scope.Overlay.IsPlaying, "Effects starts a fullscreen flash", passed);
                scope.Overlay.VignettePulse(Color.red, .4f);
                yield return null;
                Check(scope.Overlay.IsPlaying, "Effects replaces the flash with a fullscreen vignette", passed);
                scope.Overlay.FadePulse(Color.black, .2f);
                yield return Until(() => !scope.Overlay.IsPlaying, "Fullscreen fade ends in unscaled time");
                Check(!scope.Overlay.IsPlaying, "Effects fullscreen fade ends at timeScale zero", passed);

                scope.Overlay.Flash(Color.white, 5);
                yield return demo.CloseHitScene();
                Check(!motion && !scope.Overlay && scope.Leases == 0,
                    "Effects scene unload destroys camera and overlay and releases all 2D assets", passed);
            }
            finally { Time.timeScale = oldTimeScale; }
        }
    }
}
