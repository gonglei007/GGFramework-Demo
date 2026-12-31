using System;
using System.IO;
using System.Linq;
using GGFramework.Core.Audio;
using GGFramework.Core.Persistence;
using UnityEngine;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        private AudioChannels optionalAudio;
        private GameObject optionalAudioHost;
        private AudioClip softEffect, brightEffect, demoMusic;
        private bool musicEnabled;

        internal AudioSource DemoMusicSource => optionalAudio?.MusicSource;
        internal bool DemoEffectReused { get; private set; }
        internal string DemoSavePath { get; private set; }
        internal string DemoSaveCurrent { get; private set; }
        internal string DemoSaveBackup { get; private set; }
        internal bool DemoSaveRejectedStaleWrite { get; private set; }

        private void OpenOptionalAudio()
        {
            if (optionalAudio != null) return;

            optionalAudioHost = new GameObject("Core Audio showcase");
            optionalAudioHost.transform.SetParent(transform, false);
            if (!FindFirstObjectByType<AudioListener>())
                optionalAudioHost.AddComponent<AudioListener>();

            optionalAudio = new AudioChannels(optionalAudioHost, effectVoiceCount: 2);
            softEffect = CreateDemoTone("Soft effect", 440, 0.22f, fadeOut: true);
            brightEffect = CreateDemoTone("Bright effect", 660, 0.28f, fadeOut: true);
            demoMusic = CreateDemoTone("Looping music", 220, 8f, fadeOut: false);
            optionalAudio.ReplaceMusicClip(demoMusic);
        }

        private static AudioClip CreateDemoTone(string name, float pitch, float seconds, bool fadeOut)
        {
            const int sampleRate = 22050;
            var samples = new float[Mathf.RoundToInt(sampleRate * seconds)];
            for (int i = 0; i < samples.Length; i++)
            {
                float phase = 2f * Mathf.PI * i / sampleRate;
                float amplitude = fadeOut ? 0.18f * (1f - (float)i / samples.Length) : 0.08f;
                samples[i] = amplitude * Mathf.Sin(phase * pitch);
            }
            var clip = AudioClip.Create(name, samples.Length, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        internal void PlayDemoEffects()
        {
            OpenOptionalAudio();
            optionalAudio.PlayEffect(softEffect, 0.7f);
            optionalAudio.PlayEffect(softEffect, 0.7f);
            var voices = optionalAudioHost.GetComponents<AudioSource>()
                .Where(source => source != optionalAudio.MusicSource).ToArray();
            var previouslyUsed = voices.Where(source => source.clip == softEffect).ToArray();
            optionalAudio.PlayEffect(brightEffect, 0.7f);
            var reused = previouslyUsed.SingleOrDefault(source => source.clip == brightEffect);
            DemoEffectReused = previouslyUsed.Length == 2 && reused != null
                && optionalAudioHost.GetComponents<AudioSource>().Length == 3;
            Log(DemoEffectReused ? $"第 3 次播放复用音源 {reused.GetEntityId()}，音效声部仍为 2。" : "未观察到音效声部复用。");
        }

        internal void SetDemoMusicEnabled(bool enabled)
        {
            OpenOptionalAudio();
            optionalAudio.SetEnabled(effectsOn: true, musicOn: enabled);
            musicEnabled = enabled;
            Log($"{(enabled ? "播放 / 续播" : "暂停")}音乐，位置 {optionalAudio.MusicPosition:F2} 秒。");
        }

        internal void RunDemoSaveConflict()
        {
            if (DemoSavePath == null)
                DemoSavePath = Path.Combine(Application.temporaryCachePath,
                    "GGFrameworkDemo-Save-" + Guid.NewGuid().ToString("N"), "save.txt");

            var writerA = new CompareExchangeTextFile(DemoSavePath);
            var writerB = new CompareExchangeTextFile(DemoSavePath);
            const string initial = "金币=10";
            if (!writerA.CompareExchange(writerA.Read(), initial))
                throw new IOException("初始化演示存档时发生写入冲突。");

            string snapshotA = writerA.Read();
            string snapshotB = writerB.Read();
            if (!writerA.CompareExchange(snapshotA, "金币=20"))
                throw new IOException("写入 A 时发生写入冲突。");

            string backupPath = DemoSavePath + ".backup";
            byte[] backupBeforeConflict = File.ReadAllBytes(backupPath);
            bool rejected = !writerB.CompareExchange(snapshotB, "金币=99");
            DemoSaveCurrent = writerA.Read();
            DemoSaveBackup = File.ReadAllText(backupPath);
            DemoSaveRejectedStaleWrite = rejected && backupBeforeConflict.SequenceEqual(File.ReadAllBytes(backupPath));
            Log($"存档 A/B 均读到 {snapshotB}。A 写入 {DemoSaveCurrent}，B 的旧快照{(rejected ? "被拒绝" : "被接受")}，备份为 {DemoSaveBackup}。");
        }

        private void DrawOptionalCore()
        {
            Heading("Audio：音效复用与音乐续播", "连续播放 3 次音效，只使用 2 个声部。启动音乐后暂停，观察播放位置，再继续播放。");
            GUILayout.BeginHorizontal();
            Button("连续播放 3 次音效", PlayDemoEffects);
            Button(musicEnabled ? "暂停音乐" : "播放 / 续播音乐", () => SetDemoMusicEnabled(!musicEnabled));
            GUILayout.EndHorizontal();
            if (optionalAudio != null)
                GUILayout.Label($"音效声部：{optionalAudio.EffectVoiceCount} · 正在播放：{optionalAudio.ActiveEffectVoices}\n" +
                    $"音乐：{(optionalAudio.MusicPlaying ? "播放中" : "已停止 / 暂停")} · {optionalAudio.MusicPosition:F2} 秒", textStyle);

            GUILayout.Space(20);
            Heading("Persistence：存档冲突与备份", "A 和 B 读取同一份存档。A 先提交，B 再用旧快照提交，观察当前文件和备份。");
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Button("运行存档冲突", RunDemoSaveConflict);
#endif
            if (DemoSaveCurrent != null)
            {
                GUILayout.Label($"B 的旧快照和备份检查：{(DemoSaveRejectedStaleWrite ? "已拒绝，备份保持不变" : "检查失败")}\n" +
                    $"当前存档：{DemoSaveCurrent} · 备份：{DemoSaveBackup}", textStyle);
                GUILayout.Label(DemoSavePath, smallStyle);
            }
        }

        private void DisposeOptionalCore(ShowcaseCleanup cleanup)
        {
            cleanup.Run("Audio", () => optionalAudio?.Dispose());
            if (softEffect) cleanup.Run(nameof(softEffect), () => Destroy(softEffect));
            if (brightEffect) cleanup.Run(nameof(brightEffect), () => Destroy(brightEffect));
            if (demoMusic) cleanup.Run(nameof(demoMusic), () => Destroy(demoMusic));
            cleanup.Run("Demo save files", () => DeleteDemoSaveFiles(cleanup));
        }

        private void DeleteDemoSaveFiles(ShowcaseCleanup cleanup)
        {
            if (DemoSavePath == null) return;
            try
            {
                string directory = Path.GetDirectoryName(DemoSavePath);
                if (!Directory.Exists(directory)) return;
                foreach (var suffix in new[] { "", ".writer", ".tmp", ".backup" })
                    cleanup.Run("Demo save" + suffix, () => File.Delete(DemoSavePath + suffix));
                Directory.Delete(directory);
            }
            catch (IOException e) { Debug.LogWarning("清理演示存档失败：" + e.Message); }
            catch (UnauthorizedAccessException e) { Debug.LogWarning("清理演示存档失败：" + e.Message); }
        }
    }
}
