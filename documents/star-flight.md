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

## 断线续玩与换号

1. 选择 **联机探索 → 晴空港 → 星轨挑战**，进入第一关，先命中一次。在 Editor 或开发版点右下角的 **模拟断线**。本地服务断开 WebSocket，客户端暂停倒计时和点击，保留图标、分数和连击。回环网络恢复很快，停表时间可能很短。
2. GGClient Recovery 通过 GGUser 验证会话，重建 GGNetwork 订阅并补拉积分。恢复完成后点击同一目标继续。网络积分和本局命中分独立。重试耗尽可以手动重新连接，凭据失效需退出本局重新登录。
3. 通关后点 **选择关卡 → 账号 A → B**，检查 B 的最高分与解锁状态。换回 A 后可以继续 A 的进度。换号结束当前对局，断线重连只恢复同一会话。离线入口单独存档。
4. 验证离线读档时，通关第一关，记下分数，彻底退出再启动同一个 Player。重新选择离线探索，确认第一关最高分保持一致，第二关已解锁。让第二关超时，再从结算窗口重试并返回大厅。

## 从配置到结算

- [StarLevels.json](../unity_project/Assets/FrameworkShowcase/Resources/FrameworkShowcase/StarLevels.json) 决定闯关顺序。[GGData Config 校验](../unity_project/Assets/FrameworkShowcase/StarLevel.cs)接受 1～5 关，ID 唯一，标题最多 8 字，图标从 Star、Crystal、Shield、Tonic 选择。命中目标为 1～30 次，限时 5～90 秒，速度 0.2～2，半径 32～60。修改难度时保留 ID，以便沿用成绩。新增关卡后同步更新回归预期。
- [大厅控制器](../unity_project/Assets/FrameworkShowcase/FrameworkShowcase.StarFlight.cs)在 GGClient 会话下创建单局作用域。异步读取商店图标后，GGResource Groups 仅持有关卡自己的副本。取消会使作用域失效，迟到的加载结果无法写入新一局。结算、退出或换号时清理持有、音效和特效对象。
- [对局界面](../unity_project/Assets/FrameworkShowcase/FrameworkShowcase.StarFlightUI.cs)和命中判定共用同一目标坐标。命中触发 GGRendering 的 VignettePulse 和 GGAudio 的 AudioChannels。达标后短暂停留供反馈播完，再由 GGUI 在 Home 页显示 [StarResultWindow](../unity_project/Assets/FrameworkShowcase/StarResultWindow.cs)，沿用大厅的缩放和绘制方式。
- GGData Persistence 使用 CompareExchangeTextFile 按关卡 ID 合并胜利成绩，写冲突后重新读取并重试一次。存档位于 `Application.persistentDataPath/GGFrameworkDemo/StarFlight/` 下，离线使用 `offline.json`，两个联机演示账号使用 `pilot-a.json` 和 `pilot-b.json`。这些是本机进度。读取失败保留原文件，写入失败提示未保存且不开放新的关卡。

## 验证与范围

在关卡准备好后按 **F3**，查看「页面栈 → 星轨结算 / 目标」。准备或游玩时持有 1，结算时归属 Home 且持有 0，返回大厅后窗口关闭。查看诊断时计时和点击暂停。

[启动回归](../unity_project/Assets/FrameworkShowcase/StarFlightVerification.cs)用独立临时存档走默认离线流程，按目标坐标驱动同一命中判定。Editor 和 Windows 开发版都要求 16 条 `Star flight` 断言。Windows 开发版使用 `--showcase-skyport --showcase-output <独立目录>` 可额外采集 `star-map.png`、`star-play.png`、`star-result.png`，需要可渲染的图形窗口。带 `--showcase-route-only` 仅验证流程。

[续玩回归](../unity_project/Assets/FrameworkShowcase/StarContinuityVerification.cs)再检查 13 项 `Star continuity`。断线叠加一次资料 503，恢复后继续原局，连续 8 轮失败、重试、胜利、回大厅。每轮核对目标和音效释放、窗口关闭、资源持有与订阅数。另在重连等待期间换号，投递旧连接迟到的积分推送。

[跨进程和无诊断专项](../tools/ci/README.md#星轨挑战跨进程回归)使用全新的临时存档目录。Editor 和 Windows 各自先写后读，由不同进程进入默认大厅。定义 `GG_DEMO_NO_DIAGNOSTICS` 会从编译中移除诊断面板、快照、故障注入和对应入口。关卡的网络恢复、存档和结算独立运行。

[返回体验指南](showcase-guide.md) · [回归说明](cross-module-regression.md)
