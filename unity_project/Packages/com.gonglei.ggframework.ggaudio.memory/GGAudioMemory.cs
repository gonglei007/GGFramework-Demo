using System;
using GGFramework.Core.Memory;
using GGFramework.Core.Audio;

namespace GGFramework.MemoryIntegration
{
    public static class GGAudioMemory
    {
        public static long Pcm(UnityEngine.AudioClip clip) => clip ? 4L * clip.samples * clip.channels : 0;

        public static MemoryAccount Channels(long budget, Func<AudioChannels> channels, Func<long> exclusivePcm,
            Func<bool> idle, Action release)
            => MemoryAccount.Owned("GGAudio", budget, () => 0, () =>
            {
                var a = channels();
                long voices = a == null ? 0 : a.EffectVoiceCount + (a.MusicSource ? 1 : 0) + (a.AuxiliarySource ? 1 : 0);
                return checked(exclusivePcm() + 256 * voices);
            }, () =>
            {
                var a = channels();
                return a != null && !a.IsDisposed && !a.MusicPlaying && a.ActiveEffectVoices == 0 &&
                    (!a.AuxiliarySource || !a.AuxiliarySource.isPlaying) && idle();
            }, release);
    }
}
