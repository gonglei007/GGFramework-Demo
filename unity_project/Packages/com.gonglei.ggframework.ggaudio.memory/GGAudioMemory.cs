using System;
using GGFramework.Core.Memory;
using GGFramework.Core.Audio;

namespace GGFramework.MemoryIntegration
{
    public static class GGAudioMemory
    {
        public static long Pcm(UnityEngine.AudioClip clip) => clip ? 4L * clip.samples * clip.channels : 0;

        public static MemoryAccount MeasuredChannels(long budget, Func<AudioChannels> channels,
            Func<UnityEngine.GameObject> host, Func<bool> idle, Action release, params Func<UnityEngine.AudioClip>[] clips)
        {
            var probe = new NativeMemoryProbe();
            var unique = new System.Collections.Generic.HashSet<UnityEngine.AudioClip>();
            return MemoryAccount.Owned("GGAudio", budget, () => 0, () =>
            {
                var root = host();
                long total = root ? probe.Tree(root.transform) : 0;
                try
                {
                    foreach (var resolve in clips)
                    {
                        var clip = resolve();
                        if (clip && unique.Add(clip)) total += NativeMemoryProbe.Bytes(clip);
                    }
                }
                finally { unique.Clear(); }
                return total;
            }, () => CanRelease(channels(), idle), release, MemoryBasis.UnityObject);
        }

        static bool CanRelease(AudioChannels a, Func<bool> idle) =>
            a != null && !a.IsDisposed && !a.MusicPlaying && a.ActiveEffectVoices == 0 &&
            (!a.AuxiliarySource || !a.AuxiliarySource.isPlaying) && idle();

        public static MemoryAccount Channels(long budget, Func<AudioChannels> channels, Func<long> exclusivePcm,
            Func<bool> idle, Action release)
            => MemoryAccount.Owned("GGAudio", budget, () => 0, () =>
            {
                return exclusivePcm();
            }, () => CanRelease(channels(), idle), release, MemoryBasis.Payload);
    }
}
