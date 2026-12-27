# 只有两个音效声部，第三声会打断谁

[返回 Demo](../README.md) · [Player 脚本](../unity_project/Assets/FrameworkShowcase/AudioProbePlayer.cs) · [实测校验](../tools/ci/audio.py) · [反例测试](../tools/ci/test_audio.py) · [主线回归](https://github.com/gonglei007/GGFramework-Demo/actions/workflows/unity-regression.yml)

在两个固定音效声部里先播放 A 和 B，等两个播放位置都前进，再请求 C。脚本保留对原来两个 AudioSource 的引用。结果应从 `AB` 变成 `CB`，原第二声部的 B 继续前进。只看播放数量仍是 2，无法排除 B 被错误替换或从头重播。

这里直接使用 [GGAudio preview.2 的 AudioChannels](https://github.com/gonglei007/GGFramework-GGAudio/blob/b9d35f696c182fa3a6f1f41c163b35527d47e766/Runtime/AudioChannels.cs)。这是调用顺序决定的轮转，任务提示等关键音效若不能被打断，应另划声部或先在业务层决定是否接纳新请求。

## 如何实跑

1. 按[依赖与构建说明](../tools/ci/README.md)准备 Windows、Unity 6000.7.0f1 和可用的音频输出设备。在编辑器选择 **GGFramework → Demo → Build Windows Showcase** 重建当前提交的 Win64 Mono Development Player。
2. 在仓库根目录运行下列命令。实验以 `--audio-regression` 启动 D3D11 Player，片段均为现场创建的 24 kHz 单声道静音 PCM，无需改变系统音量。

```powershell
$dest = Join-Path $env:TEMP ("gg-audio-" + [guid]::NewGuid().ToString("N"))
python tools/ci/audio.py --output $dest
$result = Get-Content "$dest/public/audio.json" -Raw | ConvertFrom-Json
$result.trials | Format-Table firstGate,pair,replaced,bStart,bAfter,cAfter
$result.trials | Format-Table before,paused,held,partial,unpaused,resumed
$result.trials | Format-Table temporaryAfter,sharedAfter,beforeUnload,afterUnload,remaining
```

每次使用新的输出目录。失败时查看 `audio-private/player.log` 和已生成的原始记录。只有通过校验才发布 `public/audio.json`。单独运行 `python -m unittest discover -s tools/ci -p test_audio.py` 可验证判定逻辑，不能生成实测证据。

## 三个容易漏掉的时刻

| 时刻 | 操作 | 应观察到 |
|---|---|---|
| 只解除一个暂停条件 | 第一轮暂停、失焦、取消暂停、恢复焦点。第二轮交换两种条件的先后顺序 | 背景声游标在最后一个条件解除前不动，音效新请求仍被拒绝。最后解除时从原位置续播，先前停止的音效不会自动重播 |
| 旧场景还没卸载 | 两个活动场景各借用片段 C。旧宿主释放临时播放器，重复释放通道，尝试再播放，再等一帧 | 旧通道拒绝使用，旧宿主的声源数为零。[OwnedClipPlayback](https://github.com/gonglei007/GGFramework-GGAudio/blob/b9d35f696c182fa3a6f1f41c163b35527d47e766/Runtime/OwnedClipPlayback.cs) 接收的临时片段被销毁 |
| 旧场景卸载完成 | 查看新场景的 C，释放新通道并卸载新场景，最后由调用方销毁四个借用片段 | C 的游标跨卸载持续前进，调用方的四个片段仍存活到显式销毁前，场景计数恢复 |

只验证脚本调用的暂停与焦点切换、场景对象和播放游标。系统切后台、真实听感、扬声器延迟、内存长期趋势和全局声部上限仍需单独测试。
