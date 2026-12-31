# 客户端启动体验

[重连中登出、换号与关闭大厅的复现步骤](cross-module-regression.md#i3-03-重连中结束会话)

单独克隆 Demo 即可。Unity 从 GitHub 安装 [ClientStartup `v0.1.0-preview.2`](https://github.com/gonglei007/GGFramework-GGClient/releases/tag/v0.1.0-preview.2) 和 [GGUser 启动适配包 `startup-v0.1.0-preview.2`](https://github.com/gonglei007/GGFramework-GGUser/blob/a5af63f08d8e0991881077d2596774a21e53c51e/Startup/README.md)。同一个启动场景根据选择决定是否注册认证阶段。

[全生命周期](#客户端全生命周期) · [启动交接](#启动时序与大厅交接) · [切场回滚](#场景资源预加载) · [联机恢复](#联机恢复) · [资源释放](#四类资源作用域) · [模块依赖与版本](#运行期包版本)

## 客户端全生命周期

使用 Unity **6000.7.0f1** 打开 `unity_project`。运行 **GGFramework → Demo → Play Showcase**，首次进入时菜单会生成示例 Bundle。直接打开 `Assets/FrameworkShowcase/Scenes/ClientStartup.unity` 前，请先运行 **Build Sample Bundles**。

默认进入「云海航线」。选择 **离线探索** 或 **联机探索**，点击 **启程**，也可以按 Enter。启动时显示真实阶段进度，可中途取消。进入大厅后从底栏 **全部模块** 打开各个示例。[航标巡游和奖励说明](showcase-guide.md)

<p align="center">
  <a href="images/ggclient/client-lifecycle.png"><img src="images/ggclient/client-lifecycle.png" width="560" alt="GGClient 客户端全生命周期，从云海航线启动到晴空港闯关、恢复和退出"></a>
</p>

[高清 PNG](images/ggclient/client-lifecycle.png) · [SVG 源图](images/ggclient/client-lifecycle.svg) · [返回 Demo 首页](../README.md#启动与恢复)

**建议跑两轮**　用 Editor 或 Windows 开发版，保持默认回环配置。先离线走到训练场，验证失败回滚，再返回启动页联机体验。模拟故障的按钮仅在开发环境中提供。

| 路径 | 体验入口 | 观察重点 |
| --- | --- | --- |
| 离线探索 | 晴空港 → 全部模块 → 客户端运行期 | 大厅收到启动资源。进入训练场后让下一次切场失败，原场景与资源仍可用。 |
| 联机探索 | 晴空港 → 全部模块 → 联机恢复 | 大厅复用登录会话。后台断线后补回遗漏积分，重复同步不会多算。 |
| 联机续玩 | 晴空港 → [星轨挑战](star-flight.md#断线续玩与换号) → 第一关 | 先命中一次，点「模拟断线」。断线时暂停，恢复后继续同一局，结算或退出后释放单局资源。 |

## 启动时序与大厅交接

<p align="center">
  <a href="images/ggclient/startup-sequence.png"><img src="images/ggclient/startup-sequence.png" width="560" alt="GGClient 启动时序，逐阶段登记资源、取消重试和一次性交接"></a>
</p>

[高清 PNG](images/ggclient/startup-sequence.png) · [SVG 源图](images/ggclient/startup-sequence.svg) · [查看各阶段实现](#demo-如何接线)

1. **在启动页暂停**　打开右上角「开发者工具」，并发选 **2**，勾选 **Hold after 2**，点 **Start offline · activate v2**。停在 2/5 后按 **F3**，在「资源持有」查看「启动预载 2」。关闭诊断面板后点 **Resume preload**。
2. **在大厅确认交接**　正常进入晴空港后按 **F3**，同一位置显示「启动交接 5」。这是当前会话持有的预加载项数。[可选资源降级](#大厅资源预加载)时完成进度可以是 5/5，实际只持有 4 项。
3. **对照失败分支**　返回启动页，点 **Fail lobby initialization**。确认停在启动页并提示 `Prepared data released`。联机时还可用 **Fail initialization after sign-in** 检查已登录会话是否随失败尝试释放。

启动流程先清理临时资源。宿主确认当前请求成功后，通过 `TryTakeHandoff` 领取保留资源，最多一次。大厅用 `runtime.SessionContext.Own(handoff)` 接手释放责任。直接运行 **Modules → Play Feature Lobby** 时跳过启动，诊断中的启动交接数为 0。

右上角的 **开发者工具** 保留原有的英文操作，下面提及的英文启动按钮都在这里。按 Esc 关闭工具面板。

| 操作 | 预期结果 |
| --- | --- |
| **Start offline · activate v2** | 执行本机资源示例并跳过游戏服认证。大厅接收从真实 AssetBundle 读取的 v2 数据，并在离开时释放。 |
| **Start online · sign in** | 额外挂载 GGUser 认证阶段。大厅使用交接来的会话发起实际回环 HTTP 受保护请求，日志显示会话和玩家金币。 |
| **Reject corrupt update** | 先安装 v1，拒绝与发布摘要不符的 v3，读回仍可用的 v1 并进入大厅。 |
| **Fail lobby initialization** | 更新完成并准备数据后，在初始化阶段模拟失败。界面显示 `Prepared data released`，停留在启动页。 |
| **Reject online authentication** 或 **Fail initialization after sign-in** | 模拟票据拒绝或登录后初始化失败。释放本次会话，停留在启动页。 |
| **Hold a callback → Cancel → Retry from start → Deliver the old callback** | 第一次准备好数据后点取消，旧资源立即释放。重试会准备自己的数据，迟到的旧回调显示为已丢弃。点 **Continue the current attempt** 后，大厅只接收重试的数据。 |
| **Hold an online login response → Cancel → Retry from start → Deliver the old callback** | 每次等待 `Online login response held` 再继续操作。旧会话在取消时释放，收到迟到的成功响应后仍保持退出。继续当前尝试后，大厅只接收重试会话。 |

Windows x64 Player 通过 **Build Windows Showcase** 构建。直接运行 `GGFrameworkDemo.exe` 即可打开 ClientStartup，已有的 `--startup` 用法也会进入同一场景。离线和联机成功后都进入同一大厅，交接完成后启动场景卸载。大厅中的 **返回启动页** 可重新选择模式。

ClientStartup 运行阶段、管理交接资源并隔离旧尝试。Demo 提供回环服务、热更适配和大厅跳转，每次尝试使用独立的临时版本目录。选择联机时，Demo 才创建包含 GGUser 认证阶段的流程；进入大厅后由交接对象持有该会话。已发布的 [ClientStartup `v0.1.0-preview.1`](https://github.com/gonglei007/GGFramework-GGClient/releases/tag/v0.1.0-preview.1) 对应上一轮启动体验。

## 大厅资源预加载

打开 **GGFramework → Demo → Play Showcase**，选 **Start offline · activate v2** 或 **Start online · sign in**。GGClient 在更新成功、联机认证完成后执行 `Preload lobby resources`，再初始化大厅。独立模块入口不经过这一步，仍可直接进入大厅。

| 启动前的选择 | 启动后观察什么 |
|---|---|
| **Next start · limit** 选 1、2 或 4 | 启动页显示调度方式、完成数、并发峰值、持有数与每项状态。进入大厅后在「全部模块」查看交接摘要。 |
| 选 **2**，勾选 **Hold after 2** | 进度停在 2/5，持有 2 项，另有 2 项占用名额，最后 1 项等待。点 **Resume preload** 继续。 |
| **Fail home once** | 模拟缺少必要的首页资料，启动失败并释放本次资源。点 **Retry from start**，新尝试重新读取并交接。 |
| **Skip shop once** | 模拟商店表缺失。处理完 5 项后持有 4 项，商店显示 `deferred`。进大厅打开「配置 / 商店」，按需读取 V1。 |
| 暂留时点 **Cancel**，再点 **Retry from start** | 原批次归还资源，不再启动排队项。新批次使用独立分组，迟到的旧结果不能更新进度或写入大厅。 |

故障和暂留开关只影响下一次启动。完成数包含已降级的项目。并发名额从发起读取一直占用到交付或失败，包含人为暂留的时间。

| Resources 内容 | 要求 | 大厅如何使用 |
|---|---|---|
| `Config`、`NavigationHome` | 必要 | 大厅标题和首页资料。串行编排示例也借用这份 Config，余额仍来自原有业务流程。 |
| `NavigationInventory` | 可选 | 打开背包时借用资料。资料缺失不阻塞导航，切页竞态示例仍主动发出真实读取。 |
| `Shop`、`EffectRecipes` | 可选预加载 | 内置发布集交接已验证的 GGData 商店表。跳过商店预加载后首次打开仍使用同版 JSON。特效目录缺失时按需加载。 |

[预加载实现](../unity_project/Assets/FrameworkShowcase/LobbyPreload.cs)通过可选适配器的 `RunLimitedAsync` 调用 CsAsync。移除包后自动改用协程，两条路径共用同一份读取、校验和交付逻辑。状态按资源清单顺序显示。Unity 主线程上的 `Resources.LoadAsync` 可以在取消后完成，回调必须检查尝试是否仍然有效。

每次尝试先用 `StartupContext.TryOwn` 登记批次。GGResource Groups 仅持有运行时文本副本，按句柄释放，不销毁导入的源资产。失败或取消时由启动流程清理。成功后随一次性交接进入大厅的会话作用域，在会话结束或大厅退出时释放。[回归入口和断言](cross-module-regression.md) · [两套独立克隆验收](showcase-verification.md#大厅预加载双路径验收)

## CsAsync 异步编排

Demo 的 [manifest](../unity_project/Packages/manifest.json) 和 [UPM 锁文件](../unity_project/Packages/packages-lock.json) 已固定 [unity-v0.1.0-preview.1](https://github.com/gonglei007/CsAsync/releases/tag/unity-v0.1.0-preview.1)，对应 [ea1a653](https://github.com/gonglei007/CsAsync/commit/ea1a65365a822fab68c40e3d864da93a4cb1dd8a)。原离线、联机和模块直达入口保持原有流程。

1. 在启动页的 **开发者工具** 选择 **Start offline + CsAsync · serial tasks**。GGClient 仍负责更新、取消、失败清理和大厅交接。初始化阶段额外用 Waterfall 串行读取 Config、校验初始金币、生成大厅摘要。当前配置的初始金币为 128，展示值独立于热更和账号余额。
2. 大厅自动打开 **CsAsync 编排**。从其他模式进入时也可在 **全部模块** 或左侧标签打开。点击 **并行加载 4 项资源**，观察最多两个任务同时占用名额。页面文本、Config、StartupSettings、EffectRecipes 都来自真实的本地 Resources，结果按输入顺序发布。任务在交付前额外等待 350 毫秒，方便观察名额变化，计数包含等待交付的任务。
3. 点击 **暂留首批回调**，等待显示 2/4，再按 **切换主页 / 背包，取消旧批次并重新加载**。GGUI 切页时 GGClient 释放旧页面的子作用域，取消等待，并放行被暂留的回调。旧批次有 2 项未启动、2 个迟到结果、0 次界面写入。新批次只在 Unity 主线程写入一次，面板显示更新线程与主线程编号。切到其他体验标签也会取消未完批次。
4. 通过 **GGFramework → Demo → Run Startup Smoke Tests** 或 Windows Player 的 `--showcase-startup --showcase-output <目录>` 运行回归。在报告中查找六条 `PASS: CsAsync`。完整依赖下 CI 要求每条恰好出现一次。

### 可选依赖的边界

[编排适配器](../unity_project/Assets/FrameworkShowcase/Async/Package/CsAsyncDemo.cs) 将 Unity API 放进 `UnityFlow.Step` 或 `InvokeAsync`，并将页面取消令牌传给 `CollectAsync`。取消停止等待和排队，已发出的 `ResourceRequest` 仍能完成。面板只读取打包进 Resources 的文本，未取得 GGResource 的持有句柄。

移除 `Packages/manifest.json` 中的 `com.gonglei.csasync` 并等待 UPM 刷新后，CsAsync 专用启动按钮和编排标签自动隐藏。启动热更新、大厅预加载、商店图标批次和场景切换自动改用 Unity 协程。旧 ggsource 同步执行器隔离在 `CsAsync.Legacy`，未装包时启用兼容的 `CsAsync.TaskCallback`，保留 ToLua 的类型名。恢复依赖时使用下面的固定 Git URL，不要再额外导入 DLL。

```text
https://github.com/gonglei007/CsAsync.git?path=/Packages/com.gonglei.csasync#unity-v0.1.0-preview.1
```

## 跨启动热更新

先运行 **GGFramework → Demo → Build Sample Bundles**，再打开 **Play Showcase**。打开右上角 **开发者工具**，以下按钮面向默认的本机回环服务。普通离线、联机启动使用临时目录。跨启动演练使用独立的 `Application.persistentDataPath/GGDemoResume-v2`。旧版 `GGDemoResume-v1` 缺少商店清单，保留原目录，首次使用新目录重新安装。受保护的发布目录不变。

1. 点 **Interrupt v2 at 50%**。首次启动先安装 v1，再更新 v2。回环服务发送额外测试文件的前 256 KiB 后断开连接。等待启动失败提示再退出，此次故意关闭自动重试和降级，以便保留断点。50% 只指这份 512 KiB 文件。
2. 重开同一程序，点 **Resume v2**。也可在失败后直接点 **Retry from start**。服务端接受 `Range: bytes=262144-`，只传剩余 256 KiB。进度条表示本次传输计划的完成比例，字节数表示本次实际接收量。进入大厅后打开 **异步任务监控**，可核对版本和 Range。
3. 要观察取消，可在首次下载或续传中点 **Cancel update**，再点 **Resume v2**。取消不进入大厅。重试等待旧写入退出，按已保留的实际字节继续。已经安装 v2 时再次检查不会重复下载。
4. 用启动页开发者工具中的 **Reject corrupt update** 验证失败回滚。允许回退时只交接已验证的 v1 奖励表、商店、Bundle 与 Lua。[核对商品与恢复结果](hot-release.md#i4-03-资源与商店同版)。关闭 `allowFallback` 时停在失败页。

GGClient 管理整次启动。内置发布集使用 [三个顺序步骤](../unity_project/Assets/FrameworkShowcase/HotUpdate/ReleaseExercise.Sets.cs)，依次恢复本地版本或安装基线、更新候选版本、读取已激活的数据。可选的 CsAsync Waterfall 通过 UnityFlow 在主线程派发，移除包后由协程执行同一组步骤。GGHotUpdate 管理版本选择、差异、校验和提交，GGNetwork Transport 处理 Range。传输重试只在下载层执行，不占用本地资源的四个读取名额。受保护渠道仍在大厅交接后确认健康，外部 Bundle 地址沿用原有接口。

### 自动验证

Editor 和 Windows Player 的启动回归各含 13 项 `Update` 检查，覆盖[下载计划摘要交接](hot-release.md#i4-01-下载前计划)、顺序调度、保留半包、复用已校验文件、断点续传、交接与清理、已是最新版、摘要改变、服务器忽略 Range、503 限次重试、实时进度、取消及立即重试。原有损坏版本检查同时要求走回滚路径。

构建 Windows Player 后可在 Demo 仓库根目录独立运行下面的 [双进程验证](../tools/ci/Invoke-UpdateRestart.ps1)。无包克隆改用 `-Backend Coroutine`。每次使用新输出目录。

```powershell
$run = Join-Path $env:TEMP ("gg-resume-" + [guid]::NewGuid())
./tools/ci/Invoke-UpdateRestart.ps1 -RepositoryRoot . -OutputRoot $run -Backend CsAsync
```

第一个 Player 在断流后确认 v1 和半包，退出后第二个 Player 从同一目录恢复。脚本检查两个独立进程的退出码和报告。第二个进程还要核对只下载剩余字节、未重取表文件、无残留半包，以及实际大厅接收到一致的 v2 数据。此用例覆盖断流后退出重开，不模拟断电。

## 异步任务监控

选择 **GGFramework → Demo → Play Showcase**，离线或联机进入大厅，打开 **异步任务监控**。这里能看到启动时完成的大厅批次。移除 `com.gonglei.csasync` 后面板仍可用，调度器显示 **Unity 协程**。

| 操作 | 如何核对结果 |
|---|---|
| 点 **演练并发竞争**，等待三个批次出现 | 后台图标先占满 4 个名额，另外 2 项尚未启动。普通页面和关键切场各有 2 项等待。三个批次都从 Resources 真实读取纹理，暂留交付以便观察。 |
| 点 **放行一项** | 一份图标交付，关键切场先拿到空位。全局占用仍为 4，同级请求按申请顺序处理。 |
| 取消普通页面，再点 **全部放行** | 已取消的批次不再发起读取，其他两批分别完成 6 项和 2 项。取消演练或离开面板只会停止演练批次。 |
| 点 **演练 3 秒超时**，保持暂留 | 历史中出现「超时」。已发出的 Unity 请求可以结束，旧回调不会写入后续批次。 |
| 在 **客户端运行期** 暂留切场，切到监控页取消候选批次 | 返回运行期面板，原场景仍可用。切离商店和 CsAsync 页面会按原有规则取消加载，可在历史中查看。 |

### 预算与资源归属

[BatchBudget](../unity_project/Assets/FrameworkShowcase/BatchBudget.cs) 在 Unity 主线程管理整个 Demo 共享的 **4 个资源读取名额**。大厅和切场优先级为关键，CsAsync 示例页面为普通，商店为后台。优先级只决定空位归属，不抢占已经开始的读取。HTTP 下载、热更及各模块内部任务仍走各自的调度策略。

[LimitedBatch](../unity_project/Assets/FrameworkShowcase/LimitedBatch.cs) 保留每批 1、2、4 档上限。CsAsync 的工作项或协程先取得本批名额，再申请全局名额。面板「排队」包含本批尚未派发的任务和等待全局空位的任务。默认 **60 秒** 从提交批次开始计算，包含排队和人为暂留，不受游戏时间缩放影响。超时终止本批，业务层决定重试或回滚。

- 普通完成会在主线程交付后归还名额。取消、超时或宿主销毁会撤销排队项，丢弃迟到结果。Unity 已发出的 `ResourceRequest` 无法中断，尚未结束的读取仍计入全局占用，完成后才归还名额。
- 任务结束和资源释放是两个时点。GGResource Groups 句柄由原来的启动尝试、商店页面或场景作用域持有。大厅和新场景可以复用交接成功的资源，监控面板无权释放它们。
- [监控面板](../unity_project/Assets/FrameworkShowcase/FrameworkShowcase.Tasks.cs) 保留最近 24 批的编号、状态、用时、并发峰值和异常计数。它不在历史中保存业务对象、请求或资源句柄。重新进入播放模式会清空历史。

[双路径回归](cross-module-regression.md#异步任务预算回归) · [本地验收记录](showcase-verification.md#异步任务管理双路径验收) · [自动化断言](../unity_project/Assets/FrameworkShowcase/FrameworkShowcase.TaskVerification.cs)

## 场景资源预加载

**先试一次回滚**　在「全部模块 → 客户端运行期」进入训练场，等状态稳定后再点「模拟切场失败」。ClientFlow 只释放准备失败的候选场景。确认训练场卡片仍在、候选卡片消失、[共享徽标](#四类资源作用域)回到 4 份。若加载太快看不清中间状态，可用下表的「暂留 2/5」在取消前检查候选资源。

离线或联机进入大厅，打开 **客户端运行期**。场景资源从 Unity Resources 真实读取，本地缓存命中时很快就会提交。需要检查准备中的状态时，在切换前勾选 **暂留 2/5**。并发上限会保留，暂留和故障选项只影响下一次切换。

| 体验步骤 | 观察结果 |
| --- | --- |
| 选并发 **1**，点 **进入训练场** | 完成 5/5，持有 5 份资源。训练场卡片显示盾牌、任务和闪烁星标。 |
| 点 **模拟切场失败** | 候选场景尝试读取缺失的必要图标，原场景不受影响。候选引用归还，共享模板回到 1 份。 |
| 选 **2**，勾选 **暂留 2/5**，点 **进入补给站** | 2 项已交付、2 项仍占用名额、1 项在排队。训练场卡片保持可用。点 **取消切换** 回到训练场。 |
| 选 **4**，勾选 **缺少装饰** 和 **暂留 2/5**，重进补给站，再点 **继续交付** | 5 项处理完毕，持有 4 份，降级 1 项。晶石和任务正常显示，星标缺席。原场景的盾牌副本释放。 |
| 再次暂留切场，点 **退出账号并留在大厅** | 当前和候选场景一起卸载。新账号不继承旧场景或迟到的结果，全局徽标仍可用。 |

[共享批次调度](../unity_project/Assets/FrameworkShowcase/LimitedBatch.cs)供大厅、商店和场景使用。安装 CsAsync 时由 `RunLimitedAsync` 调度，移除后由协程调度。并发名额从发起读取一直保留到交付。取消会停止等待与排队，已发出的 Unity 读取仍可能返回，交付前必须检查候选作用域。

[场景加载器](../unity_project/Assets/FrameworkShowcase/FrameworkShowcase.RoomLoad.cs)把每份 GGResource Groups 句柄交给 `FlowStage.Context.Own`。场景配置、卡片 Prefab 和目的地图标为必要项，星标与入场音效可以降级。模板、配置与音频沿用导入资源，Groups 仅销毁运行时纹理副本。新旧场景可分别持有同一模板。准备阶段绑定未激活的卡片，ClientFlow 提交后才激活并播放入场音效，无需二次加载。失败或取消只清理候选，换号清理整个会话。

[双路径回归步骤](cross-module-regression.md) · [验收记录](showcase-verification.md#场景资源预加载双路径验收)

## 运行、切场与恢复

在大厅的 **全部模块 → 客户端运行期** 打开运行面板。建议先离线体验切场和回退，再联机体验资料请求重试和切换账号。

| 操作 | 预期结果 |
| --- | --- |
| 挂起，再恢复 | 状态在 Running 与 Suspended 间切换。挂起期间暂停大厅状态机与 WebSocket 轮询，底层网络 I/O 仍可完成。 |
| 进入训练场，模拟切场失败 | 创建附加 Unity 场景，准备失败后卸载候选场景，训练场仍保留。 |
| [进入补给站，暂留后取消，再重新进入](#场景资源预加载) | 取消后仍处于训练场。5 项资源处理完且必要项齐备后，才提交补给站并卸载训练场。 |
| 联机进入后让下一次资料请求返回 503 | 回环服务先返回一次 503，ClientRecovery 按配置重试，只读资料请求在第二次恢复。支付和登录不自动重放。 |
| 模拟过期并刷新，再模拟刷新被拒 | GGUser 负责刷新。需要重新登录时停止恢复，使用“重新登录游戏服”继续。 |
| 退出账号并留在大厅 | 释放旧账号、场景与页面，回到本地会话的主页。全局共享徽标继续可用。 |
| 切换账号并返回启动 | 尝试登出游戏服，结束当前会话、连接与练习场景，然后回到启动页。可重新选择离线或联机。返回启动页后联机默认使用 `local-player`。 |
| 演练初始化失败、退出重开与旧回调隔离 | 独立运行时注入初始化异常，再启动、重启并交付旧回调。下方逐项报告结果，当前大厅不受影响。 |

大厅按 Resources、Lobby、Network 的顺序注册模块，退出时逆序释放。启动数据和游戏服会话由同一个 `StartupHandoff` 持有，通过 `runtime.SessionContext.Own(handoff)` 交给当前会话。ClientFlow 的每个练习场景使用独立作用域。资料读取和联机恢复分别使用独立的 ClientRecovery，共用启动配置中的重试策略。

### 联机恢复

从启动页选 **联机探索 → 启程**，或在 **开发者工具** 选择 **Start online · sign in**。进入晴空港后打开 **全部模块 → 联机恢复**。启动交接的 GGUser 会话首次读资料成功后，大厅自动连接本地 Pomelo 服务、订阅积分并同步序号。只需一次登录。服务使用回环地址与临时端口。

从新启动的联机会话开始，等连接与订阅就绪再执行下表。若「模拟后台断线」不可用，请检查是否使用 Editor 或开发版，并确认启动配置中的 `pauseOnBackground` 已开启。要在实际对局中观察恢复，按[星轨挑战的续玩步骤](star-flight.md#断线续玩与换号)操作。

| 操作 | 应看到的变化 |
| --- | --- |
| 推送积分 +1 | 订阅收到第 1 条变更，积分和本地序号都变为 1。 |
| 模拟后台断线 | 连接在后台断开。等待服务端序号变为 3，本地仍为 1。服务端保留了 +2、+3 两条未推送的记录。 |
| 回到前台 | 验证会话，重新握手，确认订阅后按序号补拉。积分变为 6，双方序号为 3，累计补回 2 条。当前有效订阅仍为 1。 |
| 验证并同步，再推送积分 +1 | 保留健康连接和订阅。重复同步不加分，新推送将积分变为 7。 |
| 模拟在线断线 | 无需前后台切换也能进入相同的恢复流程。新连接恢复订阅，补回 2 条，积分变为 12。 |
| 断线并积压 33 条 | 服务端仅保留最近 32 条，客户端通过快照一次追到序号 39、积分 45。快照次数增加 1，补回条数保持 4。 |
| 过期后恢复 | 在回环服务使访问凭据过期，再发受保护请求。GGUser 刷新凭据后继续恢复。点击下方「模拟过期且刷新被拒」后，服务端拒绝刷新，连接关闭。使用「重新登录游戏服」重新接入。 |

面板的「恢复」包括首次接入。「合并」表示已有任务运行时加入该任务的调用次数。「校验」只统计首次交接之后的受保护检查。「累计订阅」按连接代次记录服务端确认次数。每次联机体验使用独立的模拟积分，与大厅金币、存档和支付分开。主动断开或退出账号时关闭本次回环服务，重新开启会从零开始。

```mermaid
sequenceDiagram
    participant App as Demo 大厅
    participant Recovery as ClientRecovery
    participant Auth as GGUser
    participant WS as GGNetwork / Pomelo
    App->>Recovery: 回到前台或收到断线通知
    App->>Recovery: 同会话的并发事件加入已有任务
    Recovery->>Auth: 读取受保护资料，必要时刷新
    alt 需要重新登录
        Auth-->>App: 停止恢复并关闭连接
    else 会话有效
        opt 原连接已断开
            Recovery->>WS: 握手并等待连接确认
        end
        opt 当前连接尚未订阅
            Recovery->>WS: score.subscribe
        end
        Recovery->>WS: score.changes(after)
        WS-->>Recovery: 变更序列或快照
        Recovery-->>App: 校验连续性与总积分，提交新序号
    end
```

- [恢复协调](../unity_project/Assets/FrameworkShowcase/WebSocket/FrameworkShowcase.OnlineRecovery.cs)由当前账号的子作用域持有。前台事件与断线通知共用一个 `ClientRecovery`。单独读取资料的 503 重试使用另一个实例，避免把不同操作的结果互相复用。主动断开、登出、换账号和退出会使当前连接的回调失效。
- [回环服务](../unity_project/Assets/FrameworkShowcase/WebSocket/ShowcaseWebSocketServer.cs)按连接记录订阅，保留最近 32 条积分变更。客户端用最后确认序号请求差量，跳过重复序号，发现缺口时重新同步。超出历史范围时服务端返回当前快照。回环示例每次只保留一个活动身份，生产服务还需独立校验长连接身份与订阅权限。
- 开启 `pauseOnBackground` 时，模拟后台按钮和系统事件走同一入口。离线启动、直接打开模块大厅时不创建联机恢复任务，可继续单独操作 [WebSocket 示例](websocket-showcase.md)。完整 Demo 仍安装联机包，纯离线项目的最小依赖保持为 Core 和 ClientStartup。

### 联机故障注入

本节演练限 Editor 和开发构建。先从 [F3 故障演练](runtime-diagnostics.md#开发版故障演练) 单独检查 503、过期刷新和断线，再到联机恢复页组合验证。正式构建不提供这些操作。

选择 **Start online · sign in**，在大厅的 **联机恢复** 页向下滚动到 **故障注入**。从新会话开始，保留默认的 3 次重试、650 毫秒间隔，每一步等面板稳定再继续。服务端的 401、503 和登录计数会跨同一大厅的重新登录累计，观察每一步的增量。

| 操作 | 观察结果 |
| --- | --- |
| 双断线 + 并发 401 + 503 | 旧连接断开。两次资料读取同时收到 401，共用一次刷新。刷新后的其中一次读取返回 503。重试成功并订阅后，服务端在补拉响应前再次断线。两次断线共用一轮恢复，第三次尝试完成。服务端有效订阅为 1，补回 4 条变更，积分为 10。 |
| 推送积分 +1 | 新订阅只收到一次，序号为 5，积分为 11。 |
| 连续 503 至上限 | 首次校验和 3 次重试均失败。连接关闭，仍保持登录，等待一段时间也不会自行重连。点击 **验证并同步** 开始新一轮，积分保持 11。 |
| 模拟支付 401、模拟支付 503 | 每点一次，服务端模拟支付计数只增加 1。界面显示失败状态码，不刷新、不自动重发。回环端点只返回失败，不创建真实订单，也不会调用渠道支付。 |
| 并发 401 拒绝刷新 | 两次读取只触发一次被拒的刷新。旧会话退出恢复，连接关闭，出现 **重新登录游戏服**。 |
| 模拟登录 503（仅一次） | 登录计数只增加 1，保持未登录。主动点击 **重新登录游戏服** 才建立新订阅，序号和积分归零。 |

**重放边界**　[请求规则](../unity_project/Assets/FrameworkShowcase/Auth/ShowcaseRecoveryRequests.cs)只允许资料读取 `/ggaccount/profile` 进入 GGUser 的 401 刷新与重发流程。刷新成功后每个原请求最多重发一次。503 由 ClientRecovery 按 `maxRecoveryRetries` 限制，重复断线不会重置本轮预算。长连接只自动恢复 `score.subscribe` 和 `score.changes`。发放积分、登录、模拟支付及未知请求都不进入自动重放路径。更低的重试上限可能让双断线演示提前停止，可手动恢复。

[双端验收与请求次数](showcase-verification.md#i3-02-联机故障注入) · [HTTP 故障注入](../unity_project/Assets/FrameworkShowcase/Auth/ShowcaseAuthFixture.cs) · [WebSocket 断线与订阅](../unity_project/Assets/FrameworkShowcase/WebSocket/ShowcaseWebSocketServer.cs)

### 重连等待时退出或换号

从 **Start online · sign in** 进入大厅，在 **联机恢复** 面板找到 **重连等待**。先点一次 **推送积分 +1**，记住当前账号和积分。以下三个按钮都先让回环服务断开 WebSocket，再令资料校验返回一次 503，自动在第一次重试前执行所选操作。使用默认的 650 毫秒间隔即可，无需抢点。重试次数或间隔为 0 时没有等待窗口，按钮禁用。

| 操作 | 检查结果 |
| --- | --- |
| 等待时登出 | 旧连接关闭，服务端撤销会话。等超过一个重试间隔，仍需主动登录。重新登录后积分从 0 开始，推送一次只加 1。 |
| 等待时切换账号 | 留在大厅，在 `local-player` 和 `local-player-b` 间切换。旧账号与所属场景释放，新账号重新登录并建立一份订阅。再次推送，确认新账号只收到自己的积分。 |
| 等待时退出大厅 | 回到启动页。等超过一个重试间隔，不会自动进入旧大厅。可重新选择离线或联机。 |

[中断演练](../unity_project/Assets/FrameworkShowcase/WebSocket/FrameworkShowcase.ReconnectInterruption.cs)复用真实登出、账号作用域替换和大厅退出路径。两次连接的服务端编号可能相同，客户端按连接代次和当前作用域派发消息。自动化还会延后投递旧连接的真实积分推送，并注入迟到的连接和断线通知。[桌面检查明细](showcase-verification.md#i3-03-重连等待与旧回调隔离) · [Android 真机记录](android-regression.md#i3-03-真机切后台与切网)

### 四类资源作用域

<p align="center">
  <a href="images/ggclient/runtime-scopes.png"><img src="images/ggclient/runtime-scopes.png" width="560" alt="GGClient 运行期资源作用域，全局模块、账号会话及独立的场景、页面和单局"></a>
</p>

[高清 PNG](images/ggclient/runtime-scopes.png) · [SVG 源图](images/ggclient/runtime-scopes.svg) · [页面、场景与会话的接入代码](#如何接入)

图中的全局模块、账号、场景和页面对应下方的共享徽标实验。按 **F3 → 资源持有**，对照「全局共享徽标」和「专属卡片」。徽标数统计同一枚纹理的持有者，启动交接数统计预加载项。切场时只对比前者。

「星轨挑战」在账号会话下另建[单局作用域](../unity_project/Assets/FrameworkShowcase/FrameworkShowcase.StarFlight.cs)，独立持有关卡图标、音效和特效。断线等待时保留本局，结算、退出或换号时释放。这些资源不计入共享徽标。

在 **客户端运行期** 观察青色徽标和四个卡片位置。数字来自 GGResource Groups 的 `refCount`。**UI 导航** 也显示同一份数据。启动时有三份徽标持有，分别来自全局、当前账号、当前可见页面。

| 操作 | 共享徽标 | 专属资源变化 |
| --- | --- | --- |
| 点击「进入背包」，打开详情后返回主页 | 3 → 3 | 只为可见页面保留卡片。旧页卡片归还，返回时重建主页卡片，背包窗口关闭。重复进入同一页不会增加持有。 |
| 进入训练场 | 3 → 4 | 候选栏先显示训练场，准备完成后移入场景栏。 |
| 在训练场模拟切场失败 | 4 → 5 → 4 | 故障场景的卡片归零。训练场的卡片和原场景保持可用。 |
| 进入补给站，准备时取消，再试一次 | 每次 4 → 5 → 4 | 取消只丢弃候选。成功后保留补给站并卸载训练场，旧卡片归还。 |
| 在背包点击「退出账号并留在大厅」 | 4 → 3 | 结束旧会话，清除旧页面、窗口和练习场景，回到主页。新本地会话编号递增，继续使用同一枚徽标。 |
| 切换账号并返回启动，或退出大厅 | 旧客户端归零 | 关闭客户端时，资源模块归还最后一份持有，销毁运行时纹理。 |

「退出账号并留在大厅」会尝试登出已连接的游戏服。新编号用于区分本地会话，不代表第二个服务器账号。需要重新选择离线或联机时，请用「切换账号并返回启动」。左侧功能标签只切换演示面板，切换 GGUI 页面请用「进入背包」和「返回主页」。

#### 如何接入

- [作用域示例](../unity_project/Assets/FrameworkShowcase/ResourceGroups/FrameworkShowcase.ResourceScopes.cs) 在 Resources 模块创建运行时纹理。账号、页面和场景各持有该纹理的一个独立句柄和一张专属 TextAsset 卡片。面板只借用纹理和读取条目，不额外持有。
- [页面切换](../unity_project/Assets/FrameworkShowcase/FrameworkShowcase.PageLoading.cs) 在 GGUI 实际切换可见页后释放旧页面的 `ClientScope`，再从会话创建新子作用域。代次令牌拦截旧资料回调。
- [房间与换号](../unity_project/Assets/FrameworkShowcase/FrameworkShowcase.ClientRuntime.cs) 通过 `runtime.SessionContext` 建立会话内的流程。[场景加载器](../unity_project/Assets/FrameworkShowcase/FrameworkShowcase.RoomLoad.cs)用 `stage.Context.Own(handle)` 登记候选资源。ClientFlow 负责交接成功后的旧场景释放，以及失败和取消时的候选清理。换号只替换会话，保留客户端模块。
- 计数归零时缓存立即移除条目，播放模式下原生对象在帧末销毁。测试在下一帧检查旧对象已销毁，并核对未退出的持有者仍能读取原对象。

### 运行期包版本

<p align="center">
  <a href="images/ggclient/client-packages.png"><img src="images/ggclient/client-packages.png" width="560" alt="GGClient 模块依赖与职责，启动和运行分别依赖 Core，切场与恢复按需安装"></a>
</p>

[高清 PNG](images/ggclient/client-packages.png) · [SVG 源图](images/ggclient/client-packages.svg) · [GGClient 选包与安装](https://github.com/gonglei007/GGFramework-GGClient#模块依赖与安装选择)

箭头指向直接依赖。单机宿主只做启动时安装 Core 和 ClientStartup 即可。完整 Demo 还安装了 GGUser 适配包，离线启动会跳过认证。进入大厅后，ClientFlow 和 ClientRecovery 分别使用 ClientRuntime 的会话上下文。

| 包 | Demo 固定标签 | 在大厅中的职责 |
| --- | --- | --- |
| ClientRuntime | [`runtime-v0.1.3`](https://github.com/gonglei007/GGFramework-GGClient/tree/runtime-v0.1.3) | 管理大厅模块与会话，换号时释放旧会话资源 |
| ClientFlow | [`flow-v0.1.0-preview.3`](https://github.com/gonglei007/GGFramework-GGClient/tree/flow-v0.1.0-preview.3) | 准备候选场景，失败或取消时保留原场景 |
| ClientRecovery | [`recovery-v0.1.0-preview.3`](https://github.com/gonglei007/GGFramework-GGClient/tree/recovery-v0.1.0-preview.3) | 合并恢复请求，对临时故障有限重试 |

[manifest.json](../unity_project/Packages/manifest.json) 声明四个 GGClient 发布标签，[packages-lock.json](../unity_project/Packages/packages-lock.json) 中三个运行期包的 `hash` 均为 [`284b9b1`](https://github.com/gonglei007/GGFramework-GGClient/commit/284b9b17d03226c0cd9bedf2b5a51b06eb379ca0)。ClientStartup 单独使用 `v0.1.0-preview.2`，解析到 [`74628d0`](https://github.com/gonglei007/GGFramework-GGClient/commit/74628d0aa0b03358f5da8c00f579762f3ce4746e)。GGUser 启动适配包解析到 `a5af63f`。

**与空工程对照**　Demo 的四个流程包对应 GGClient 的 `All` 组合。Core `v0.4.0-preview.3` 和四个流程包的标签及锁定提交均一致。完整 Demo 还集成 GGUser 启动适配包与 Memory。[发布标签独立克隆验收](showcase-verification.md#clientstartup-发布标签独立克隆验收) · [六组实测与最低 Unity 版本](showcase-verification.md#ggclient-独立安装与回退) · [空工程复现命令](https://github.com/gonglei007/GGFramework-GGClient/blob/6d974b3a070dd7f6fcb211095d3c36369cd49856/Validation/README.md#六种空工程组合)

**回退前**　先保存宿主代码、清单和锁文件。Demo 的[内嵌 GGClient Memory](../unity_project/Packages/com.gonglei.ggframework.ggclient.memory/package.json) 要求 Runtime `0.1.3`。要复现 Runtime `0.1.2` 或更早版本的回退，请按[独立工程步骤](https://github.com/gonglei007/GGFramework-GGClient/blob/6d974b3a070dd7f6fcb211095d3c36369cd49856/Validation/README.md#原地升级与回退)操作。回退完整 Demo 时需一并恢复匹配的 Memory 和宿主代码。

[大厅模块注册](../unity_project/Assets/FrameworkShowcase/FrameworkShowcase.cs) · [运行面板与回归](../unity_project/Assets/FrameworkShowcase/FrameworkShowcase.ClientRuntime.cs) · [四张图的来源](https://github.com/gonglei007/GGFramework-GGClient/tree/4b84d6ddfefe2c239acc52d306bac79eed278de3/images)

<details>
<summary>早期预览版与回退验证</summary>

首批运行期标签 [`runtime-v0.1.0-preview.1`](https://github.com/gonglei007/GGFramework-GGClient/releases/tag/runtime-v0.1.0-preview.1)、[`flow-v0.1.0-preview.1`](https://github.com/gonglei007/GGFramework-GGClient/releases/tag/flow-v0.1.0-preview.1)、[`recovery-v0.1.0-preview.1`](https://github.com/gonglei007/GGFramework-GGClient/releases/tag/recovery-v0.1.0-preview.1) 指向 [`655730c`](https://github.com/gonglei007/GGFramework-GGClient/commit/655730ce3577d6776933671047d7cf565349e41f)。更早的 `38de9aa` 使用相同包版本号，可通过锁定提交区分。旧版验收使用过 [GGUser 启动适配 `a6ace65`](https://github.com/gonglei007/GGFramework-GGUser/commit/a6ace652db0fbdc1a70ddab696833a858312f079)。[早期安装与回退指南](https://github.com/gonglei007/GGFramework-GGClient/blob/runtime-v0.1.0-preview.1/Validation/README.md)

</details>

## Demo 如何接线

| 阶段 | Demo 中的实现 |
| --- | --- |
| 检查本地数据 | `loopback` 环境检查本地示例资源。`http` 环境使用配置的更新服务。 |
| 检查更新并加载数据 | GGNetwork Transport 下载清单与 Bundle，GGResource 校验并选定版本，再加载真实 Bundle 数据。启用回退时，更新下载或完整性校验失败后读取本次已安装的 v1。 |
| 联机认证（按需注册） | GGUser 可选适配包通过 GGNetwork 传输交换本机模拟票据。每次尝试创建会话和回环服务，成功后由大厅持有，失败或取消时按会话、传输、服务的顺序释放。 |
| 预加载大厅资源 | [LobbyPreload](../unity_project/Assets/FrameworkShowcase/LobbyPreload.cs) 限流加载 5 项资源。必要项失败时终止本次启动，可选项缺失时降级。 |
| 初始化大厅数据 | 阶段确认已取得可用数据。启动成功且结果仍属于当前请求时，调用方领取一次交接，加载 `lobbyScene`，并将清理责任转给大厅。场景加载失败时，由调用方释放已领取的资源。 |

重试创建新的尝试。旧回调在发布加载结果前检查 `StartupContext.IsCurrent`，失去归属的回调会被丢弃。[Demo 启动适配器](../unity_project/Assets/FrameworkShowcase/StartupShowcase.cs) · [GGClient 启动流程](https://github.com/gonglei007/GGFramework-GGClient)

## Windows Player 实拍

选择损坏更新后，启动面板显示 `Entering lobby with v1`，三个阶段均已完成。取消并重试后再交付旧回调，面板显示 `Late result discarded`，新尝试仍停在更新阶段。

![更新失败后使用 v1，三个阶段已完成](images/showcase-startup-fallback-v1.png)

![迟到的旧回调已丢弃，新尝试仍在等待](images/showcase-startup-stale-callback.png)

## 大厅退出时的异常处理

大厅退出时先使运行期作用域令牌失效，再释放会话的启动交接和场景，随后依次清理网络、界面与资源模块。联机会话归启动交接对象所有，大厅不会重复释放。某项释放失败时，`Shutdown()` 会继续处理其余资源，最后抛出带步骤名称的 `AggregateException`。`OnDestroy` 将异常写入 Unity 日志。重复退出不会再次执行清理。

启动冒烟测试还会在联机大厅注入一个释放时抛错的资源。测试先播放命中特效、创建预算纹理并借出池对象，再调用两次退出逻辑。检查交接数据和会话均已释放、错误只报告一次、订阅已移除，并等到预览场景卸载后核对租约和实例。最后卸载大厅并再次联机启动。

## 配置启动体验

编辑 [StartupSettings.json](../unity_project/Assets/FrameworkShowcase/Resources/FrameworkShowcase/StartupSettings.json)，重新进入启动场景即可体验修改。Windows Player 在构建时打包这份配置。

| 字段 | 用途 |
| --- | --- |
| `environment` | 默认 `loopback`，由 Demo 启动本地 HTTP 服务。`http` 使用 `updateBaseUrl` 指定的 HTTP(S) 根路径，服务需提供与 Demo 一致的 `hot-update/{version}/{file}` 路由和示例资源。 |
| `lobbyScene` | 启动成功后加载的场景。填写构建场景列表中的完整 Unity 资产路径，场景根节点须有接收交接的 `FrameworkShowcase`。 |
| `updateTimeoutSeconds` | 安装基线、下载更新和读取资源共用的超时预算，范围 1–300 秒。 |
| `maxDownloadRetries` | 每个文件首次下载后允许的重试次数，范围 0–5，受整体超时预算限制。 |
| `pauseOnBackground` | 默认开启。Unity 发送暂停与恢复通知时挂起、恢复运行中的大厅，保留手动挂起状态。 |
| `maxRecoveryRetries` | 资料读取、联机恢复及独立 WebSocket 的最大重试次数，范围 0–5，默认 3。 |
| `recoveryDelayMs` | 恢复等待时间，范围 0–10000 毫秒，默认 650。 |
| `allowFallback` | 更新下载或完整性校验失败时，允许读取本次启动已安装的 v1。设为 `false` 后，损坏更新示例会停在启动页并显示失败。 |

启动阶段仍由 `StartupFlow` 编排。回退要求先成功安装 v1，因此该示例需要能访问更新服务以取得基线。配置错误会在启动页显示。自定义 Player 构建是否允许明文 HTTP 由 Unity 的 Player Settings 决定，远程服务可使用 HTTPS。

自动验证使用随仓库提供的配置。运行菜单 **Run Startup Smoke Tests**，或执行 `GGFrameworkDemo.exe --showcase-startup --showcase-output <目录>`。Editor 与 Windows Player 均验证 ClientStartup 为首场景、选择前大厅尚未创建、离线跳过认证、联机会话交接，以及切换为活动大厅后卸载启动场景。联机恢复专项还会检查事件合并、刷新、重订阅、差量与快照恢复。[联机恢复实测](showcase-verification.md#i3-01-联机恢复) · [故障注入实测](showcase-verification.md#i3-02-联机故障注入) · [重连等待与旧回调](showcase-verification.md#i3-03-重连等待与旧回调隔离)

还会检查大厅卸载释放、初始化失败清理、热更回退与迟到结果隔离。[本地资源交接验收](showcase-verification.md#clientstartup-资源交接独立克隆验收) · [上一版远端验收](showcase-verification.md#clientstartup-接入的远端-unity-regression)

Demo 的离线按钮只跳过认证阶段，其他大厅功能仍使用 GGUser。纯单机宿主安装 Core 和 ClientStartup 即可，注册本地读档和初始化等阶段。[可选适配包](https://github.com/gonglei007/GGFramework-GGUser/blob/a5af63f08d8e0991881077d2596774a21e53c51e/Startup/README.md)
