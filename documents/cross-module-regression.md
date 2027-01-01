# 跨模块回归复现

[Demo 首页](../README.md) · [运行契约](../ci/unity-regression.json) · [完整回归](../tools/ci/README.md) · [Android 验证边界](android-regression.md)

在 Unity 6000.7.0f1 的 Windows 工程打开 `unity_project`，退出播放模式，先执行 **GGFramework → Demo → Build Sample Bundles**。下表菜单都在同一子菜单内。每轮使用本次生成的报告，先看首行 `SUCCESS`，再逐条核对 `PASS: ` 行。

| 要复现的问题 | Editor 菜单和工程内报告 | 开发版 Windows Player |
|---|---|---|
| 重连时退出、登出或换号 | Run Startup Smoke Tests · `Logs/startup-results.txt` | `--showcase-startup` |
| [热更新编排与跨启动恢复](client-startup-showcase.md#自动验证) | Run Startup Smoke Tests · 13 条 `PASS: Update` | `--showcase-startup`，另跑 [双进程续传](../tools/ci/Invoke-UpdateRestart.ps1) |
| [切场预加载、回滚与交接](client-startup-showcase.md#场景资源预加载) | Run Startup Smoke Tests · 12 条 `PASS: Room` | `--showcase-startup` |
| [大厅资源预加载与交接](client-startup-showcase.md#大厅资源预加载) | Run Startup Smoke Tests · 12 条 `PASS: Preload` | `--showcase-startup` |
| [CsAsync 串行启动、限流加载、切页取消和主线程更新](showcase-verification.md#70c0c9a-远端验收) | 同一次启动回归，核对 6 条 `PASS: CsAsync` | `--showcase-startup` |
| 并发刷新和支付请求的重放边界 | 同一次启动回归 | 同一次启动回归 |
| 热更新候选失败后还有哪些内容可用 | Run Smoke Tests · `Logs/showcase-smoke-results.txt` | `--showcase-smoke` |

Player 由 **Build Windows Showcase** 构建。每次追加 `--showcase-output` 和独立输出目录。CI 中对应 `editor-startup`、`player-startup`、`editor-smoke`、`player-smoke`。前两项在完整依赖下各要求 196 条完整启动断言（含[星轨挑战 16 项和续玩 13 项](star-flight.md)），[协程回退回归](../tools/ci/README.md#csasync-双路径回归)各要求 190 条，后两项各包含 134 条以 `Release ` 开头的断言（preview.16，历史版本 preview.15 为 131 条）。多个场景共用同一轮，不能累加阶段总数。

### 异步任务预算回归

[手动演练](client-startup-showcase.md#异步任务监控)和启动回归使用同一套共享预算。按[两种安装组合](../tools/ci/README.md#csasync-双路径回归)运行，在 Editor 和 Windows Player 的四份启动报告中分别核对 15 条 `PASS: Tasks `，每条必须恰好出现一次。

| 检查项 | 通过条件 |
|---|---|
| 三批竞争、优先级、排队取消、退出面板 | 全局同时占用不超过 4 个名额。放行一项后关键批次先执行，其他任务不被抢占。 |
| 同步重复回调、同步异常、提前取消 | 每项只结算一次。保留最初的读取异常，已经取消的批次不发起读取。 |
| 排队超时、同级顺序、执行中取消、超时重试 | 空位按同级申请顺序分配。旧回调不写入新批次，不重复归还名额。 |
| 商店超时、宿主销毁 | 已持有的图标和等待中的句柄全部释放，排队任务不再启动。 |
| 压力与历史上限 | 32 轮混合 1、2、4 档，每轮三批各 5 项，共 480 次模拟读取。逐轮检查活动、占用和等待均归零，历史只保留最近 24 批。 |

### 慢盘和并发构建下的故障定位

- 热更新通过受保护内容检查后，再从登录请求发出时计算 15 秒回包期限。检查六轮 `Release protected login` 的登录次数均为 1，两个 OnlineHeld 回包必须成功才可触发取消。检查回环日志的端口、接入、写入、返回和失败类型，禁止自动重发登录。
- 构建样例时，若版本已落盘但 `current.json` 暂时受占用，重选时重新验证目标，读回指针与描述文件比较。只在单写者的临时样例目录内重试，退避为 100、200、400、800 毫秒。持续占用或内容不符都应失败。
- 启动报告需同时包含 `Lobby detaches` 和 `Lobby still clears`。先同步检查资源所有权和事件，再在原 5 秒内等待场景、播放、租约和 Unity 对象全部释放。超时日志按对象指出残留。

## I5-02 故障注入

Editor 与开发版 Player 的启动报告各要求 12 条 `PASS: Fault panel `。对应[开发版故障演练](runtime-diagnostics.md#开发版故障演练)。同一轮中先走离线的任务与资源检查，再用联机大厅的真实回环服务核对恢复。关闭面板后停止观察，原大厅还要能收到一次且仅一次推送。另用[两份 Windows 构建](runtime-diagnostics.md#正式构建隔离)核对发布边界。

## I5-01 运行诊断

[面板操作与读数](runtime-diagnostics.md) · [验收记录](showcase-verification.md#i5-01-运行诊断)

在两端的冒烟和启动报告中搜索 `PASS: Diagnostics `。每端冒烟 8 条，启动与运行期 6 条。先对照持有数，再确认退出一帧后旧对象已销毁。冻结快照应保留当时的数字，恢复刷新后显示当前持有者。不要将历史数字当作仍持有资源的证据。

## 从登录到连续重玩

[知识库实测与证据边界](https://github.com/gonglei007/GameDevMind/blob/main/docs/工程专题/GGFramework完整业务流程与真机验证.md) · [Android 两次冷启动](android-regression.md)

先按上表运行启动回归。分别在 Editor 和 Windows Player 的 `startup-results.txt` 中按顺序筛选 `PASS: Journey`，应各得 8 行。它们已计入 90 项。不同故障会重建大厅，保留整份报告，避免拼接几个进程的成功片段。

| 操作 | 观察与否决条件 |
|---|---|
| 拒绝损坏更新 | 内置样本保留 v1。大厅可读，退出后数据释放。另跑冒烟核对表、Bundle 与 Lua 离线回退 |
| 在线启动 | 登录后读取受保护资料，v2 交给主页。帐号、页面和全局各持一份徽标 |
| 模拟后台断开 | 回到前台补拉后游标为 4、积分为 7。重复订阅或切走主页均失败 |
| 在重试等待期间切换帐号 | A 留下训练房、背包窗口和迟到推送。B 从主页收第一条新推送，不能继承旧房间和窗口 |
| 在 B 的同一大厅连续挑战三局 | 每局两次有效命中，重复末击不再请求积分。退场归还对象、关闭窗口、卸载命中特效场景。三局后游标为 4，仍只有一个订阅 |

这是自动驱动的训练用例。命中使用池对象和实际特效，战斗规则仅有两点生命值。回环积分不验证服务端发奖。后台事件由测试触发，实际系统切后台、低内存和长时间运行另测。

## 先证明错误能被发现

在 Unity Test Runner 的 EditMode 下筛选 [FailureControlTests](../unity_project/Assets/FrameworkShowcase/Tests/Editor/FailureControlTests.cs)，运行五项。每项在相同输入下切换一种错误策略，要求错误侧命中特定反例，修复侧满足原约束。两个分支都正确、测试跳过或意外异常都会使验收失败。

| 测试 | 如何触发 | 错误侧 → 修复侧 |
|---|---|---|
| EventAfterExit | 监听者退出后再次广播 | 额外调用 1 → 0，第二位监听者仍收到事件 |
| PoolReuse | 缩放为三倍，归还后取回同一实例 | 新借用者读到 3 → 1 |
| ClosedPage | 关闭又重开同一个页面，再交付旧请求 | 旧写入 1 → 0，仍存活的旧资源 1 → 0 |
| MixedRelease | 表已可用，脚本版本校验失败 | 表 2 配脚本 1 → 一起保留 1，另验合法更新可切换 |
| UiBatch | 64 条变更分别刷新整页或合并提交 | 同样的 64 格终态，属性写入 4096 → 64 |

手动运行后查工程 Logs 下与各测试同名的 txt。CI 在 `core-editmode` 的 NUnit 明细后保存五份对照及其原文摘要。最后一份含计时频率及八对计时，预热后交替先后顺序。门禁核对写入次数和终态，墙钟时间只作观测。

这些是编辑器隔离实验。页面用受控回调重现迟到交付，发布用两个临时版本文件，UI 只计属性赋值路径。实际脚本、Bundle 和窗口生命周期另见上文启动与冒烟回归。[七个案例、服务端复现与验证边界](https://github.com/gonglei007/GameDevMind/blob/main/docs/工程专题/失败案例与反向验证.md)

## 弱网与恢复对照

两个角色位置对不上和积分多加了一次，都可能发生在重连后。先确认要恢复的对象，再选实验。

| 现象 | 应保留的编号 | 去哪里复现 |
|---|---|---|
| 自己移动时回弹 | 输入号、连续确认号、快照号 | [多人游戏弱网、预测与状态恢复](https://github.com/gonglei007/GameDevMind/blob/main/docs/工程专题/多人游戏弱网、预测与状态恢复.md)的独立 UDP 客户端、代理和服务端 |
| 回到前台积分没追上 | 已应用的事件序号、当前订阅数 | [联机恢复](client-startup-showcase.md#联机恢复)的本地 Pomelo 服务 |
| 换号后收到旧补拉 | 会话代次、补拉请求所属帐号 | 下方重连中结束会话的启动回归 |

按联机恢复页面顺序从全新登录开始。推送一次后模拟后台断线，等服务端序号到 3，再回前台。应补回两条，积分为 6，有效订阅只有一个。重复同步不加分。继续按原步骤推送、模拟在线断线，再积压 33 条，越过服务端保留的 32 条，检查快照计数增加一次。若跳过中间操作，只核对游标与增量，不能照抄最终积分。

在两端启动报告中分别搜索 `Online recovery uses a snapshot when the cursor predates retained changes` 和 `Recovery faults One live push follows the interrupted catch-up without duplicate credit`。前者检查历史不足时切到快照，后者检查补拉后推送只生效一次。

Demo 验证 WebSocket 之上的会话与业务恢复，后台断线由样例主动触发。UDP 对照另行启动，在回环链路注入丢包和乱序。两组实验没有共用传输层，不能据此认定 GGNetwork 提供移动预测或已经验证真实无线网络。

## 结算结果未知时

在 Editor 和 Windows Player 的启动报告中搜索 `Recovery faults Payment 401 and 503 each reach the server once without refresh or replay`。模拟支付两种错误各送达一次。再看上一节的积分推送断言。两项可以排查客户端擅自重发和重复应用，无法判断服务端有没有提交。

若结算确认丢失，保留原帐号与结算键，界面显示待确认。重连后按原键查询，换号后丢弃旧回调。查到已入账就刷新余额，仍待处理则交给服务端核对，避免换个请求号再领一次。这是接入建议，Demo 未实现结算查单。

在独立的[服务端多进程与故障恢复实测](https://github.com/gonglei007/GameDevMind/blob/main/docs/工程专题/服务端多进程与故障恢复实测.md)中，分别在提交前和提交后中断结算进程。重启后核对同一业务键的流水数和余额增量。该实验使用游戏奖励，不覆盖支付渠道验单，Unity 也不连接实验服务。

## I3-03 重连中结束会话

[ab1a179 远端验收](showcase-verification.md#ab1a179-远端验收)两端各 82/82。[首次重试前的 10 项](showcase-verification.md#ab1a179-重连等待-10-项)和[重新订阅后的 8 项](showcase-verification.md#ab1a179-补拉交接-8-项)均在每端各通过一次。

[c3eb8f4 远端验收](showcase-verification.md#c3eb8f4-远端验收)两端各 82/82。按触发时点查阅[首次重试前的 10 项](showcase-verification.md#c3eb8f4-重连等待-10-项)和[重新订阅后的 8 项](showcase-verification.md#c3eb8f4-补拉交接-8-项)。

[7da04fa 远端验收](showcase-verification.md#7da04fa-远端验收)列出两端各 82 项启动与运行期断言中，[重连等待 10 项](showcase-verification.md#重连等待-10-项)和[补拉交接 8 项](showcase-verification.md#补拉交接-8-项)的报告序号与结果。

先区分两个时刻。[重试等待](showcase-verification.md#i3-03-重连等待与旧回调隔离)在 503 之后、尚未建连时交接，检索 `Reconnect isolation` 共 10 条。下面的 8 条专测已经重新订阅、补拉还未应用的时刻。

[故障注入](../unity_project/Assets/FrameworkShowcase/WebSocket/FrameworkShowcase.RecoveryBoundaries.cs)让回环服务器实际断线，并在服务端产生 +2 和 +3 两次变化。连接恢复并重新订阅后，在主线程分发前暂扣一次真实的 `score.changes` 回复。此时旧游标未推进，另一个调用方正在等待同一轮恢复。手点断线按钮无法稳定复现这个时序。

| 暂扣后执行 | 放回回复后的判定 |
|---|---|
| 登出并用同一演示身份重新登录 | 旧会话已撤销、旧服务订阅归零。新连接初始为 0 分，随后一条新推送只加 1 分 |
| 打开背包和详情，结束账号会话 | 旧房间、窗口、页面卡和账号卡清理，本地新会话保留共享徽标，不自动联机 |
| 连续两次关闭大厅 | 根和会话失效，启动数据释放，徽标最后一份引用归零 |

三个分支都把延迟回复按**原连接代次**放回[实际分发队列](../unity_project/Assets/FrameworkShowcase/WebSocket/FrameworkShowcase.WebSocket.cs)，检查其未执行、旧等待已结束、没有再次订阅或安排重试。在报告中搜索 `Recovery boundary `，三种操作共 8 条。这里的换号是换成新的本地会话，关闭是调用大厅生命周期方法。没有模拟两个真实账号互相切换、杀进程或设备切网。

## 两次断线与并发刷新

[验证步骤](../unity_project/Assets/FrameworkShowcase/WebSocket/FrameworkShowcase.RecoveryVerification.cs)先让两个资料读取同时收到 401，再让一次读取返回 503，并在第一次补拉完成前再次断线。核对一次刷新、一个活跃订阅、四条缺口只补一次。之后送达一条推送，游标为 5，分数为 11。分别注入模拟支付 401 和 503，每次只收到一个请求，资料读取数、恢复轮次和积分都保持不变。

在联机大厅可按[故障面板](client-startup-showcase.md)分别观察。自动化使用回环服务，未连接支付渠道，无法证明订单验单、扣款或发货正确。

## 样例打包时的提交点

若日志出现 `ReleasePublisher.ReplaceCurrent`，先区分版本目录已经落盘和当前指针已经切换。Windows 曾在两者之间报告文件替换失败，表现为样例归档或 Player 缺失。

[编辑器构建](../unity_project/Assets/FrameworkShowcase/Editor/BuildHotReleases.cs)仅在每轮新建的私有工作目录中恢复。版本还没写入时重试发布，已写入则通过原发布器的 Rollback 或 RollbackSet 校验并选中同一版本，最后逐字比对当前指针。普通 I/O 异常最多重试四次。已有同名版本、内容不一致或持续失败会终止构建。不要把这个单写者假设用于生产发布目录。

[EditMode 回归](../unity_project/Assets/FrameworkShowcase/Tests/Editor/HotReleaseTests.cs)分别注入落盘前后失败、持续占用、重复版本和描述不匹配。实际构建还需通过样例文件、Windows Player 和 Android 包检查。

## 热更新中的旧版本可用性

[发布练习](../unity_project/Assets/FrameworkShowcase/HotUpdate/ReleaseExercise.cs)先从损坏的表格压缩包回退到差异下载，激活 v2，随后验证错误 Lua 摘要、语法错误保留旧 VM、重新打开已安装的补丁、表结构拒绝和激活前取消。最终从两组当前目录重新核对表格和资源指针，读取 `items.csv` 中的 `1,20`，并在重新打开后保留的 ToLua 实例中调用 `Grant(7)` 得到 14。只检查版本号会漏掉文件不可读或实例已失效的问题。

见[热更新复现](hot-release.md)。这条链验证两组独立的本地状态，没有验证跨组原子提交、远程发布或移动原生插件。

## Outbox 与 GGData 持久化

[Editor 与 Windows Player 共用的上报演练](../unity_project/Assets/FrameworkShowcase/ShowcaseSmoke.Outbox.cs)使用独立临时文件，模拟可丢弃的遥测上报。GGNetwork Outbox 只管理 FIFO 和重试，宿主为同一批报告定义 ID、创建时间、过期策略、确认条件和序列化，GGData Persistence 的 CompareExchangeTextFile 负责写入和冲突检测。两包之间没有依赖。

- 默认满队返回 Full，调用方保留新报告并决定后续重试。旧 Enqueue 满队会抛出异常。
- 过期写者无法覆盖其他写者的快照，失败后内存和磁盘均保留待发送项。
- 只有允许丢弃的队列调用 EnqueueDroppingOldest。检查被移除的 ID、新队首的重试时间和迟到确认。
- 重开文件后按 FIFO 顺序逐项确认，再次重开验证队列为空。

本演练模拟确认信号，未向外部服务发送报告。订单、支付、奖励仍由业务系统承担服务端幂等、对账和恢复责任。
