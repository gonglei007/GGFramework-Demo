# 星轨挑战

从 **GGFramework → Demo → Play Showcase** 选择 **离线探索**，启程进入 **晴空港 → 星轨挑战**。Windows Player 使用相同的默认启动页。无需先完成航标巡游，也不用进开发者工具。

## 玩一局

1. 选择「晨星浅湾」，等航标图标出现。点 **开始挑战** 才开始计时。加载时可取消，失败可以重新选关。
2. 用鼠标点击移动圆环内的图标。每命中一次，目标会移到新位置，画面边缘闪光并播放短音。命中圆心加 50 分，连击最多额外加 50 分。点空会断连击并扣 1 秒。按 **Esc** 或点 **暂停** 可以休息。
3. 达标后按剩余整秒奖励分数，每秒 10 分。结算会显示命中数、失误数、得分和最高分。点 **下一关** 继续，或选 **再试一次**、**选择关卡**、**返回大厅**。超时可以重试，提前返回选关会放弃本局。
4. 回到大厅再次打开「星轨挑战」，检查已解锁关卡和最高分。低分重玩不会降低记录。通关三关后可以自由重玩。

| 关卡 | 目标 | 时限 | 命中半径（设计单位） |
| --- | ---: | ---: | ---: |
| 晨星浅湾 | 5 | 20 秒 | 50 |
| 水晶暗礁 | 8 | 18 秒 | 45 |
| 风暴之门 | 11 | 16 秒 | 41 |

## 从配置到结算

- [StarLevels.json](../unity_project/Assets/FrameworkShowcase/Resources/FrameworkShowcase/StarLevels.json) 决定闯关顺序。[GGData Config 校验](../unity_project/Assets/FrameworkShowcase/StarLevel.cs)接受 1～5 关，ID 唯一，标题最多 8 字，图标从 Star、Crystal、Shield、Tonic 选择。命中目标为 1～30 次，限时 5～90 秒，速度 0.2～2，半径 32～60。修改难度时保留 ID，以便沿用成绩。新增关卡后同步更新回归预期。
- [大厅控制器](../unity_project/Assets/FrameworkShowcase/FrameworkShowcase.StarFlight.cs)在 GGClient 会话下创建单局作用域。异步读取商店图标后，GGResource Groups 仅持有关卡自己的副本。取消会使作用域失效，迟到的加载结果无法写入新一局。结算、退出或换号时清理持有、音效和特效对象。
- [对局界面](../unity_project/Assets/FrameworkShowcase/FrameworkShowcase.StarFlightUI.cs)和命中判定共用同一目标坐标。命中触发 GGRendering 的 VignettePulse 和 GGAudio 的 AudioChannels。达标后短暂停留供反馈播完，再由 GGUI 在 Home 页显示 [StarResultWindow](../unity_project/Assets/FrameworkShowcase/StarResultWindow.cs)，沿用大厅的缩放和绘制方式。
- GGData Persistence 使用 CompareExchangeTextFile 按关卡 ID 合并胜利成绩，写冲突后重新读取并重试一次。存档位于 `Application.persistentDataPath/GGFrameworkDemo/StarFlight/` 下，离线使用 `offline.json`，两个联机演示账号使用 `pilot-a.json` 和 `pilot-b.json`。这些是本机进度。读取失败保留原文件，写入失败提示未保存且不开放新的关卡。

## 验证与范围

在关卡准备好后按 **F3**，查看「页面栈 → 星轨结算 / 目标」。准备或游玩时持有 1，结算时归属 Home 且持有 0，返回大厅后窗口关闭。查看诊断时计时和点击暂停。

[启动回归](../unity_project/Assets/FrameworkShowcase/StarFlightVerification.cs)用独立临时存档走默认离线流程，按目标坐标驱动同一命中判定。Editor 和 Windows 开发版都要求 16 条 `Star flight` 断言。Windows 开发版使用 `--showcase-skyport --showcase-output <独立目录>` 可额外采集 `star-map.png`、`star-play.png`、`star-result.png`，需要可渲染的图形窗口。带 `--showcase-route-only` 仅验证流程。

I6-01 只验证同一进程内重新读取存档。跨进程读档、联机中断续玩、换号与多轮清理归入 I6-02。[返回体验指南](showcase-guide.md) · [回归说明](cross-module-regression.md)
