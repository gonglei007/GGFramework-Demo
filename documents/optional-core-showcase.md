# GGAudio 与 GGData Persistence 体验

用 Unity 6000.7.0f1 打开 `unity_project`，选择 **GGFramework → Demo → Modules → Play Feature Lobby**，点击左侧 **音频 / 存档**。

## Audio

1. 点击 **连续播放 3 次音效**。前两次占用两个声部，第三次在其中一个存量 AudioSource 上播放更高的音。操作记录显示被复用的音源实例 ID，声部总数保持为 2。
2. 点击 **播放 / 续播音乐**，等待位置增加。点击 **暂停音乐**，观察位置保持不动。再次点击 **播放 / 续播音乐**，位置从暂停点继续增加。音乐以 8 秒为一轮循环。

![Windows Player 音频页，声部总数为 2，音乐暂停在 4.46 秒，日志显示第三次播放复用了已有音源](images/optional-audio-paused.jpg)

按钮下方显示声部总数和音乐位置。本次音乐暂停在 **4.46 秒**，下方操作记录同时显示了第三次音效播放的复用结果。

示例使用 `AudioChannels.PlayEffect`、`ReplaceMusicClip` 和 `SetEnabled`。音效和音乐在运行时生成，退出体验大厅时释放。

## Persistence

1. 点击 **运行存档冲突**。两个 `CompareExchangeTextFile` 实例先后读取同一个初始值 `金币=10`。
2. A 先写入 `金币=20`。B 用旧快照尝试写入 `金币=99`，比较并交换返回 `false`。
3. 面板会显示当前文件 `金币=20` 和 `.backup` 中的上一版 `金币=10`。示例比较了 B 提交前后的备份字节。可按面板给出的路径在本次播放期间查看文件，退出体验大厅时会清理该实例的临时目录。

![Windows Player 的存档冲突示例显示旧快照被拒绝，当前金币为 20，备份金币为 10](images/showcase-persistence-conflict.png)

图中使用实拍时指定的相对临时路径，普通运行时显示本次播放的临时存档路径。

## 固定依赖与验证

| 包 | 版本 | GitHub 包路径 |
| --- | --- | --- |
| GGAudio | [`v0.1.0-preview.2`](https://github.com/gonglei007/GGFramework-GGAudio/releases/tag/v0.1.0-preview.2) | [根目录 UPM 包](https://github.com/gonglei007/GGFramework-GGAudio/blob/b9d35f696c182fa3a6f1f41c163b35527d47e766/package.json) |
| GGData Persistence | [`persistence-v0.1.0-preview.2`](https://github.com/gonglei007/GGFramework-GGData/releases/tag/persistence-v0.1.0-preview.2) | [Persistence 子包](https://github.com/gonglei007/GGFramework-GGData/blob/612b956ad348851c8afccf3b1899fc3fa4f208ae/Persistence/package.json) |

[manifest](../unity_project/Packages/manifest.json) 用公开标签安装 GGAudio 和 GGData Persistence。[UPM 锁文件](../unity_project/Packages/packages-lock.json) 将音频包解析到 [`b9d35f6`](https://github.com/gonglei007/GGFramework-GGAudio/commit/b9d35f696c182fa3a6f1f41c163b35527d47e766)，Persistence 从 Core `10dcb4e` 切换到 GGData [`612b956`](https://github.com/gonglei007/GGFramework-GGData/commit/612b956ad348851c8afccf3b1899fc3fa4f208ae)，Core 主包仍为 `v0.4.0-preview.3`。音频包 ID `com.gonglei.ggframework.core.audio`、命名空间和程序集保持兼容，不要额外安装旧 Audio 副本。

存档仍使用 `GGFramework.Core.Persistence.CompareExchangeTextFile`，沿用 `com.gonglei.ggframework.core.persistence` 包 ID。无需安装 Core 旧副本。Demo 只写临时演示数据，不启用实验性的 SecureStorage。要试用双包或从旧工程升级，请参阅 [GGData 迁移指南](https://github.com/gonglei007/GGFramework-GGData#安装与迁移)。

在 Unity Test Runner 中，Audio 的上游测试位于 **Play Mode**，Persistence 的上游测试位于 **Edit Mode**。Demo 的 Editor 与 Windows Player 冒烟均验证声部复用、播放位置暂停与续播、连续两次存档冲突及备份保留。生命周期回归检查退出后清理音源、音乐片段和临时文件。
