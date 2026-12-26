#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using GGFramework.Core.Audio;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GGFramework.Demo
{
    // No music or recorded material. Silent PCM allows playback cursors to be measured on the runner.
    public sealed class AudioProbePlayer : MonoBehaviour
    {
        const int Rate = 24000;

        [Serializable] sealed class Trial
        {
            public int round, capacity, aStart, bStart, cAfter, bAfter, active, before, paused, held, partial, unpaused, resumed;
            public string firstGate, pair, replaced;
            public bool pausedPlaying, heldPlaying, partialPlaying, resumedPlaying, blockedBoth, blockedPartial;
            public int pausedEffects, resumedEffects, duringSwitch, beforeUnload, afterUnload;
            public bool oldDisposed, staleRejected, oldLoaded, newLoaded, temporaryBefore, temporaryAfter;
            public int oldSources, newSources, sharedBefore, sharedAfter, remaining;
            public bool oldUnloaded, nextUnloaded, newPlaying;
            public double holdSeconds;
        }

        [Serializable] sealed class Trace
        {
            public string run, unity, graphics;
            public int frequency, outputRate, scenesBefore, scenesAfter;
            public List<Trial> trials = new List<Trial>();
        }

        readonly Trace trace = new Trace();
        static AudioClip Silent(string label)
        {
            var clip = AudioClip.Create(label, Rate * 20, 1, Rate, false);
            if (!clip.SetData(new float[clip.samples], 0)) throw new InvalidOperationException("Silent PCM");
            return clip;
        }

        static GameObject Enter(Scene scene)
        {
            if (!SceneManager.SetActiveScene(scene)) throw new InvalidOperationException("Activate scene");
            return new GameObject("Audio owner");
        }

        static int Alive(params UnityEngine.Object[] objects)
        {
            int count = 0;
            foreach (var obj in objects) if (obj) count++;
            return count;
        }

        static void Require(bool ok)
        {
            if (!ok) throw new InvalidOperationException("Audio probe setup or playback");
        }

        IEnumerator Exercise(int round)
        {
            var t = new Trial { round = round, firstGate = round == 1 ? "pause" : "focus" };
            trace.trials.Add(t);
            var original = SceneManager.GetActiveScene();
            var room = SceneManager.CreateScene("Audio A " + round);
            var owner = Enter(room);
            var a = Silent("A");
            var b = Silent("B");
            var c = Silent("C");
            var loop = Silent("loop");
            var temporary = Silent("owned");
            var bus = new AudioChannels(owner, 2);
            var music = bus.MusicSource;
            t.capacity = bus.EffectVoiceCount;
            bus.ReplaceMusicClip(loop);
            bus.SetEnabled(true, true);
            Require(bus.PlayEffect(a, .1f) && bus.PlayEffect(b, .1f));
            var sources = owner.GetComponents<AudioSource>();
            var left = Array.Find(sources, source => source.clip == a);
            var right = Array.Find(sources, source => source.clip == b);
            yield return new WaitForSecondsRealtime(.35f);
            t.pair = left.clip.name + right.clip.name;
            t.aStart = left.timeSamples;
            t.bStart = right.timeSamples;
            Require(bus.PlayEffect(c, .1f));
            yield return new WaitForSecondsRealtime(.25f);
            t.replaced = left.clip.name + right.clip.name;
            t.active = bus.ActiveEffectVoices;
            t.cAfter = left.timeSamples;
            t.bAfter = right.timeSamples;
            t.before = music.timeSamples;

            // Reverse the order to exercise both reasons for suppressing playback independently.
            if (round == 1) bus.SetApplicationPaused(true); else bus.SetFocused(false);
            yield return new WaitForSecondsRealtime(.15f);
            t.paused = music.timeSamples;
            t.pausedPlaying = music.isPlaying;
            t.pausedEffects = bus.ActiveEffectVoices;
            double start = Time.realtimeSinceStartupAsDouble;
            if (round == 1) bus.SetFocused(false); else bus.SetApplicationPaused(true);
            t.blockedBoth = !bus.PlayEffect(a, .1f);
            yield return new WaitForSecondsRealtime(.25f);
            t.held = music.timeSamples;
            t.heldPlaying = music.isPlaying;
            if (round == 1) bus.SetApplicationPaused(false); else bus.SetFocused(true);
            t.blockedPartial = !bus.PlayEffect(a, .1f);
            yield return new WaitForSecondsRealtime(.25f);
            t.partial = music.timeSamples;
            t.partialPlaying = music.isPlaying;
            t.holdSeconds = Time.realtimeSinceStartupAsDouble - start;
            if (round == 1) bus.SetFocused(true); else bus.SetApplicationPaused(false);
            t.unpaused = music.timeSamples;
            yield return new WaitForSecondsRealtime(.25f);
            t.resumed = music.timeSamples;
            Require(music.clip == loop);
            t.resumedPlaying = music.isPlaying;
            t.resumedEffects = bus.ActiveEffectVoices;

            var playback = new OwnedClipPlayback(owner);
            playback.Play(temporary);
            var other = SceneManager.CreateScene("Audio B " + round);
            var next = Enter(other);
            var nextBus = new AudioChannels(next, 1);
            Require(bus.PlayEffect(c, .1f) && nextBus.PlayEffect(c, .1f));
            var nextSource = Array.Find(next.GetComponents<AudioSource>(), s => s.clip == c);
            yield return new WaitForSecondsRealtime(.2f);
            t.oldLoaded = room.isLoaded;
            t.newLoaded = other.isLoaded;
            t.duringSwitch = bus.ActiveEffectVoices + nextBus.ActiveEffectVoices;
            t.temporaryBefore = playback.IsPlaying && playback.Clip == temporary;
            t.sharedBefore = Alive(a, b, c, loop);
            t.beforeUnload = nextSource.timeSamples;
            playback.Dispose();
            bus.Dispose();
            bus.Dispose();
            t.oldDisposed = bus.IsDisposed;
            try { bus.PlayEffect(a, .1f); }
            catch (ObjectDisposedException) { t.staleRejected = true; }
            yield return null;
            t.oldSources = owner.GetComponents<AudioSource>().Length;
            t.temporaryAfter = temporary != null;
            yield return SceneManager.UnloadSceneAsync(room);
            yield return new WaitForSecondsRealtime(.2f);
            t.oldUnloaded = !room.isLoaded && !owner;
            t.sharedAfter = Alive(a, b, c, loop);
            t.afterUnload = nextSource.timeSamples;
            t.newPlaying = other.isLoaded && nextSource.isPlaying && nextSource.clip == c;

            nextBus.Dispose();
            yield return null;
            t.newSources = next.GetComponents<AudioSource>().Length;
            Require(SceneManager.SetActiveScene(original));
            yield return SceneManager.UnloadSceneAsync(other);
            t.nextUnloaded = !other.isLoaded && !next;
            Destroy(a);
            Destroy(b);
            Destroy(c);
            Destroy(loop);
            yield return null;
            t.remaining = Alive(owner, next, left, right, music, nextSource, a, b, c, loop, temporary);
        }

        IEnumerator Start()
        {
            if (!Debug.isDebugBuild) { Application.Quit(1); yield break; }
            Application.runInBackground = true;
            trace.run = Environment.GetEnvironmentVariable("GG_AUDIO_RUN");
            trace.unity = Application.unityVersion;
            trace.graphics = SystemInfo.graphicsDeviceType.ToString();
            trace.frequency = Rate;
            trace.outputRate = AudioSettings.outputSampleRate;
            trace.scenesBefore = SceneManager.sceneCount;
            var listener = FindAnyObjectByType<AudioListener>() ? null : gameObject.AddComponent<AudioListener>();
            for (int round = 1; round <= 2; round++) yield return Exercise(round);
            if (listener) Destroy(listener);
            yield return null;
            trace.scenesAfter = SceneManager.sceneCount;
            File.WriteAllText(Environment.GetEnvironmentVariable("GG_AUDIO_PATH"), JsonUtility.ToJson(trace));
            Application.Quit(0);
        }
    }
}
#endif
