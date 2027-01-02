# GGFramework-Demo

**云海航线 · Unity 游戏客户端体验**

[![云海航线启动页，选择离线探索或联机探索](documents/images/skyport/departure.png)](#快速开始)

想先玩一局？从默认启动页选择 **离线探索 → 晴空港 → [星轨挑战](documents/star-flight.md)**，在 20 秒内点击 5 次移动航标。通关后退出并重开，查看最高分和下一关。选「联机探索」还能在开发版中[断线续玩、切换演示账号](documents/star-flight.md#断线续玩与换号)。

选择探索模式，启程前往晴空港。依次点亮灯塔、观星台和飞艇，领取一枚金币，再点金币查看 Core 事件记录。[打开体验指南](documents/showcase-guide.md)

先在 **角色背包** 查看当前装备，或从底栏进入[空港补给站](documents/config-shop.md)切换货架、试购补给，或前往[星辉试射场](documents/effects-showcase.md)点击靶心，体验冲击波与镜头震动。选择右上角的 **开发者工具** 可查看图标批次、对象复用和操作记录。

[热更新 preview.17 验收与接入](documents/hot-release.md#preview17-验收记录) · 主工程通过 UPM 直接使用发布标签。

[热更新 preview.17 运行时矩阵](tools/runtime-matrix/README.md) · 主 Demo 验证 ToLua，隔离工程验证纯资源和 HybridCLR。

[内存与显存监控](documents/memory-monitor.md) · 查看九个模块的预算和 Windows 进程显存，运行托管数组与 GPU 渲染纹理压测。

[preview.10 本地验收](documents/hot-release.md#preview10-本地验收)加入隔离后自动救援、稳定版续签、双记录修复、组合故障回滚和受限 Lua 执行。本地归档与 GitHub Release 附件的 SHA-256 一致。

[热更新 preview.9 本地验收](documents/hot-release.md#preview9-本地验收)覆盖新安装灰度分流、签名包内基线、临时 I/O 失败后的整体恢复、镜像批量缺件和 Lua 提交前验证。

已发布的 preview.17 基线通过 UPM 将 GGHotUpdate、Editor 和 ToLua 固定到 [GGResource fa1651b](https://github.com/gonglei007/GGFramework-GGResource/commit/fa1651b449374cd8f36c03da59c9f806d5ba5884)，包含 [I4-01 下载前计划](documents/hot-release.md#i4-01-下载前计划)。单独克隆 Demo 即可打开，无需本地打包。[可选运行时与本地联调](documents/hot-release.md)提供详细步骤。该基线使用 [GGHotUpdate](https://github.com/gonglei007/GGFramework-GGResource/releases/tag/hotupdate-v0.1.0-preview.17)、 [GGHotUpdate.Editor](https://github.com/gonglei007/GGFramework-GGResource/releases/tag/hotupdate-editor-v0.1.0-preview.17) 和 [GGHotUpdate.ToLua](https://github.com/gonglei007/GGFramework-GGResource/releases/tag/hotupdate-tolua-v0.1.0-preview.17) 的 preview.17 标签。首次打开工程需要能访问 GitHub。[preview.8 历史验收](documents/hot-release.md#preview8-验收)覆盖启动确认、主镜像故障和撤回双写失败。

[热更新 preview.7 验证](documents/hot-release.md#preview7-生产保护验证)记录了启动隔离、撤回恢复和健康版本保留。Transport 仍使用 preview.6。[在线体验](https://gonglei007.github.io/GGFramework-Docs/architecture/hot-update-architecture.html) · [查看双图](#基础与资源)

[![Demo 公开体验](https://img.shields.io/badge/Demo-%E5%85%AC%E5%BC%80%E4%BD%93%E9%AA%8C-2563eb)](https://github.com/gonglei007/GGFramework-Docs/blob/main/roadmap/package-status.md) [![Unity 6000.7.0f1](https://img.shields.io/badge/Unity-6000.7.0f1-334155)](unity_project/ProjectSettings/ProjectVersion.txt) [![Core v0.4.0-preview.3](https://img.shields.io/badge/Core-v0.4.0--preview.3-2563eb)](https://github.com/gonglei007/GGFramework-Core/tree/v0.4.0-preview.3)

在 Unity 工程里追踪资源释放、断线重连和切场失败回退。从晴空港的「全部模块」选择功能页，按页内提示操作，在底部「操作记录」查看实际回调。

**[运行](#快速开始)** · [模块](#体验模块) · [实拍](#功能截图) · [验收](#验证记录) · [源码](#项目导航)

[![晴空港航标巡游和底栏入口](documents/images/skyport/harbor.png)](documents/showcase-guide.md)

**[发布状态](https://github.com/gonglei007/GGFramework-Docs/blob/main/roadmap/package-status.md)**　Demo 随 main 更新。[Unity 6000.7.0f1](unity_project/ProjectSettings/ProjectVersion.txt) 工程使用 [Core v0.4.0-preview.3](unity_project/Packages/manifest.json)，复现时以[锁文件](unity_project/Packages/packages-lock.json)为准。

## 快速开始

准备 Git 和 Unity 6000.7.0f1，建议先用 Windows Editor。首次导入需访问 GitHub 和 Unity 包服务，只克隆本仓库即可。

```bash
git clone https://github.com/gonglei007/GGFramework-Demo.git
```

1. 在 Unity Hub 中打开 `GGFramework-Demo/unity_project`，等 Unity Package Manager（UPM）完成导入。
2. 选择 **GGFramework → Demo → Play Showcase**。缺少示例清单时，菜单会自动构建示例 Bundle。
3. 选择 **离线探索 → 启程**，也可以在右上角 **开发者工具** 中点击 **Start offline · activate v2**。示例从本机回环服务获取更新，跳过游戏服认证，使用 v2 数据进入大厅。

[跨模块回归复现](documents/cross-module-regression.md)覆盖重连中结束会话、支付请求重放边界和热更新失败后的可用性。

联机体验选 **联机探索 → 启程**，由本机回环服务模拟游戏服。要换模式，点击大厅右上角「返回启动页」。旧版的启动、取消、重试和故障注入按钮都在「开发者工具」中。

### 第一次验证

从大厅底栏进入 **全部模块 → 资源管理**，观察「当前引用」和下方日志。

1. 点「加载 / 获取引用」，等加载完成后再点一次。首次异步读取配置，第二次复用缓存。
2. 点两次「释放一个引用」。第一次释放后仍能读取配置，第二次移除缓存。

**预期结果**　引用计数依次为 **1 → 2 → 1 → 0**，最终提示「引用归零，缓存已释放」。这里使用 Unity Resources 和 [GGResource Groups preview.2](documents/resource-groups-showcase.md)。界面通过 `FindAsset` 即时读取，每次主动加载才通过 `AcquireAsset` 增加一份持有。「资源预算 / 队列」演示的是另一套缓存策略。

<details>
<summary>首次运行遇到问题</summary>

- 找不到 Git 时，先确认终端能运行 `git --version`，再重启 Unity Hub。下载失败时检查 GitHub 和 Unity 包服务。
- 直接播放 `Assets/FrameworkShowcase/Scenes/ClientStartup.unity`、切换目标平台或修改示例资源后，先执行 **GGFramework → Demo → Build Sample Bundles**。已有清单时 Play Showcase 不会强制重建。
- 示例优先验证 Windows Editor 与 Windows x64 Mono Player。其他平台需核对 ToLua 原生插件。本机回环服务使用 TCP，不能据此判断 WebGL 可用。
- [Android ARM64 IL2CPP 构建与真机复现](documents/android-regression.md) 单独检查开发 APK。真机两轮冷启动待验证，CI 不接入手机。

[启动与环境说明](documents/showcase-guide.md#启动) · [启动配置](documents/client-startup-showcase.md#配置启动体验)

</details>

## 体验模块

按 **F3** 打开[运行诊断](documents/runtime-diagnostics.md)。启动时看当前步骤，进大厅后核对资源由谁持有、请求重试了几次、详情窗口属于哪一页。也可以从 **全部模块 → 运行诊断** 进入。冻结快照后，后台任务和资源释放照常进行。

**[故障演练](documents/runtime-diagnostics.md#开发版故障演练)**　Editor 或 Windows 开发版进入晴空港后按 **F3**。先试「资源缺失」，观察临时持有从 1 回到 0。选择「联机探索」启动后还可断线、使 Token 过期或触发一次 503。正式版保留只读诊断。下文的启动调试、故障按钮和自动回归命令适用于开发环境。

[热更新发布管理器](documents/hot-release.md#用-json-发布三组资源) 支持在 Unity 编辑器中预览和发布配置表、Bundle 与 Lua。先运行 `GGFramework/Demo/Build Sample Bundles`，再从 `GGFramework/Demo/Hot Update` 依次打开 v1、v2 配置。

点底栏「全部模块」查看所有可用功能页。宽屏也可以用左侧栏切换，向下滚动查看其他示例。按 Esc 返回空港。

### 启动与恢复

从 **Play Showcase → 云海航线** 启程。第一次选离线，看大厅如何接手资源、切场失败时如何保留训练场。再从大厅右上角返回启动页，选联机，试一次断线续玩。

<p align="center">
  <a href="documents/images/ggclient/client-lifecycle.png"><img src="documents/images/ggclient/client-lifecycle.png" width="440" alt="GGClient 客户端全生命周期，从云海航线启动到晴空港闯关、恢复和退出"></a>
</p>

[高清 PNG](documents/images/ggclient/client-lifecycle.png) · [SVG 源图](documents/images/ggclient/client-lifecycle.svg) · [跟着流程图体验](documents/client-startup-showcase.md#客户端全生命周期)

<details>
<summary>展开 GGClient 模块依赖、启动时序与运行期资源作用域图</summary>

**模块依赖与职责**　[查看 Demo 使用的包和版本](documents/client-startup-showcase.md#运行期包版本)

<p align="center">
  <a href="documents/images/ggclient/client-packages.png"><img src="documents/images/ggclient/client-packages.png" width="500" alt="GGClient 模块依赖与职责，启动和运行分别依赖 Core，切场与恢复按需安装"></a>
</p>

[高清 PNG](documents/images/ggclient/client-packages.png) · [SVG 源图](documents/images/ggclient/client-packages.svg)

**启动时序**　[观察成功交接、失败清理和取消重试](documents/client-startup-showcase.md#启动时序与大厅交接)

<p align="center">
  <a href="documents/images/ggclient/startup-sequence.png"><img src="documents/images/ggclient/startup-sequence.png" width="500" alt="GGClient 启动时序，逐阶段登记资源、取消重试和一次性交接"></a>
</p>

[高清 PNG](documents/images/ggclient/startup-sequence.png) · [SVG 源图](documents/images/ggclient/startup-sequence.svg)

**运行期资源作用域**　[核对换号前后的资源持有数](documents/client-startup-showcase.md#四类资源作用域)

<p align="center">
  <a href="documents/images/ggclient/runtime-scopes.png"><img src="documents/images/ggclient/runtime-scopes.png" width="500" alt="GGClient 运行期资源作用域，全局模块、账号会话及独立的场景、页面和单局"></a>
</p>

[高清 PNG](documents/images/ggclient/runtime-scopes.png) · [SVG 源图](documents/images/ggclient/runtime-scopes.svg)

</details>

**[启动交接](documents/client-startup-showcase.md#启动时序与大厅交接)**　使用默认配置进入晴空港后按 **F3**，在「资源持有」查看「启动交接 5」。独立入口 **Play Feature Lobby** 跳过启动流程，没有这批资源。

从底栏打开 **场景切换**。试试[装备与三发挑战](documents/showcase-guide.md#装备与三发挑战)，在 2/5 处取消一次，再确认启程。用右上角 **开发者工具** 或 **全部模块 → 客户端运行期** 查看 GGClient 的运行、切场与恢复操作。

[![训练场实拍，装备星图罗盘后命中靶心](documents/images/skyport/training.png)](documents/showcase-guide.md#装备与三发挑战)

- **[切场回滚](documents/client-startup-showcase.md#场景资源预加载)**　在「客户端运行期」先点「进入训练场」，再点「模拟切场失败」。必要图标缺失时，训练场仍可用。再选并发 **2**，勾选「暂留 2/5」进入补给站，点「取消切换」后仍在训练场。勾选「缺少装饰」重试，补给站可用 4 份资源完成切换。
- **[资源释放](documents/client-startup-showcase.md#四类资源作用域)**　在训练场模拟失败，共享徽标持有数从 4 增到 5 再回到 4。点「退出账号并留在大厅」，旧场景释放，新会话回到主页，持有数变为 3。
- **[断线恢复](documents/client-startup-showcase.md#联机恢复)**　从「联机探索」进入 **全部模块 → 联机恢复**。推送积分 +1，模拟后台断线，等服务端序号到 3 后点「回到前台」。积分从 1 补到 6，再次同步不重复计分。也可在[星轨挑战中断线续玩](documents/star-flight.md#断线续玩与换号)，看本局分数和连击是否保留。

**继续验证**　在「客户端运行期」点「让下一次资料请求返回 503 并恢复」，观察第二次读取成功。再试[联机故障注入](documents/client-startup-showcase.md#联机故障注入)与[重连等待时退出或换号](documents/client-startup-showcase.md#重连等待时退出或换号)，检查重试次数、登录与支付不自动重放，以及旧连接的迟到回调。

[启动资源交接与回退](documents/client-startup-showcase.md) · [运行与账号切换](documents/client-startup-showcase.md#运行切场与恢复)

### CsAsync 异步编排（可选）

**[跨启动热更新](documents/client-startup-showcase.md#跨启动热更新)**　在启动页打开 **开发者工具**，点 **Interrupt v2 at 50%**，等下载中断后退出。重开同一程序，点 **Resume v2**，观察剩余字节、Range 和重试次数。进入大厅后可在 **异步任务监控** 查看交接的版本和执行方式。移除 CsAsync 后保留协程路径。

普通离线和联机启动都会[预加载 5 项大厅资源](documents/client-startup-showcase.md#大厅资源预加载)。选并发 **2**，勾选 **Hold after 2**，观察进度、取消和重试。试用 **Fail home once** 或 **Skip shop once**，对比必要项失败与可选项降级。移除 CsAsync 后自动切换为协程。

在启动页打开 **开发者工具**，选择 **Start offline + CsAsync · serial tasks**，观察配置读取、校验和大厅交接。进入 **CsAsync 编排** 后点击 **暂留首批回调**，等两个名额占满再切页。新页按顺序显示 4 项资源，旧页的 2 个迟到回调不会写入 UI。[安装、原理与验证](documents/client-startup-showcase.md#csasync-异步编排)

进入大厅的 **[异步任务监控](documents/client-startup-showcase.md#异步任务监控)**，点 **演练并发竞争**，等三个批次出现后点 **放行一项**，观察关键任务优先取得空位。也可以取消排队任务或演练 3 秒超时。两种调度方式都共享 4 个资源读取名额。

### 基础与资源

- **Core 基础**　金币为零时点「进入 Running」，再发布金币并重试。取出、归还、再取出对象，核对实例 ID。[操作与 API](documents/showcase-guide.md#操作与预期结果)
- **资源管理**　先做[引用计数验证](#第一次验证)，再试[双组隔离](documents/resource-groups-showcase.md)。点「验证热更切换与回退」，观察 v3 校验失败及 v2 缺失后的 [v1 回退](documents/showcase-guide.md#windows-player-实拍热更回退)。
- **统一热更新**　同一按钮还会验证配置表、AssetBundle 和 Lua 的整套激活、离线回滚、客户端升级、选择文件损坏修复及授权检查。[示例与验收](documents/hot-release.md)
- **资源预算 / 队列**　加载 A、B 后 Trim，结束旧范围后再看哪些资源被驱逐。[缓存与排队](documents/resource-budget-guide.md)

[统一热更新架构图](documents/hot-release.md#统一热更新架构图) · [热更新原理图](documents/hot-release.md#热更新原理图) · [在线交互体验](https://gonglei007.github.io/GGFramework-Docs/architecture/hot-update-architecture.html)

<details>
<summary>展开 preview.5 两张图，点击查看高清原图</summary>

<p align="center">
  <a href="https://raw.githubusercontent.com/gonglei007/GGFramework-Docs/d78b05f6dea1c02ef80607a8ef3630d7fa8e67b9/images/hot-update-architecture-preview5.png"><img src="https://raw.githubusercontent.com/gonglei007/GGFramework-Docs/d78b05f6dea1c02ef80607a8ef3630d7fa8e67b9/images/hot-update-architecture-preview5.png" width="400" alt="GGHotUpdate preview.5 统一热更新架构图，从分组发布、候选目录清理到整套提交"></a>
  <a href="https://raw.githubusercontent.com/gonglei007/GGFramework-Docs/d78b05f6dea1c02ef80607a8ef3630d7fa8e67b9/images/hot-update-principle-preview5.png"><img src="https://raw.githubusercontent.com/gonglei007/GGFramework-Docs/d78b05f6dea1c02ef80607a8ef3630d7fa8e67b9/images/hot-update-principle-preview5.png" width="400" alt="GGHotUpdate preview.5 热更新原理图，对照 v1 升级到 v2、临时回退和回滚持久化"></a>
</p>

</details>

### 网络与用户

[从登录到连续重玩](documents/cross-module-regression.md#从登录到连续重玩) · 看换号、断线恢复和三局训练的资源归还。

[五组失败对照](documents/cross-module-regression.md#先证明错误能被发现) · 用同一输入检查事件、对象池、迟到加载、热更和 UI 刷新。

[弱网与恢复对照](documents/cross-module-regression.md#弱网与恢复对照) · 角色回弹看输入确认，重连后积分不对看补拉游标。

[结算结果未知时](documents/cross-module-regression.md#结算结果未知时) · 对照客户端请求次数和服务端到账记录。

- **HTTP 网络**　点「服务不可用 503」，手动重试仍返回 503。取消后点「成功 200」发起新请求。[HTTP 结果](documents/showcase-guide.md#http-与-sdk-的边界)
- **HTTP 网络**　连接本地 WebSocket，模拟服务端断线后检查新会话和回显。同页还可试 DNS 缓存命中和失败回退。[长连接](documents/websocket-showcase.md) · [HttpDNS](documents/showcase-guide.md#httpdns-回环体验)
- **用户 / SDK**　注入一次登录失败后重试，查看[游戏服会话](documents/game-server-auth-showcase.md)与[模拟支付](documents/showcase-guide.md#http-与-sdk-的边界)。支付只产生本地事件，不调用真实渠道或提供生产验单。

### 界面与脚本

- **UI 导航**　进入背包、打开详情窗口再返回主页，观察窗口随页面隐藏。点「启动加载并切页」查看[旧回调隔离](documents/page-generation-showcase.md)。
- **晴空港**　从底栏点击「UI 体验」，进入[独立 UGUI 场景](documents/ugui-showcase.md)。
- **Lua 脚本**　修改金币倍率，执行本地脚本，观察 C# 收到的返回值。[脚本示例](documents/showcase-guide.md#操作与预期结果)

### 配置商店

- **配置 / 商店**　[验证跨启动恢复](documents/hot-release.md#i4-03-资源与商店同版)。内置更新成功后初始为 V2，拒绝损坏候选后为 V1。打开「GGData · 配置商店」，手动从 V1 更新到 V2，再试重复 ID、缺少价格和错误引用。观察商品与图标保持在最后可用版本。打开 **8 件集市**，体验 CsAsync 的 1 / 2 / 4 并发上限、缺图恢复和取消释放。移除包后自动使用协程。[操作与 JSON 示例](documents/config-shop.md)

### 渲染、音频与存档

- **渲染 / 特效**　播放「命中火花」，提前停止后再次播放，比较实例 ID。卸载特效场景后核对资源租约。[播放与清理](documents/effects-showcase.md)
- **音频 / 存档**　用 GGAudio 连续播放音效，暂停再续播音乐。用 GGData Persistence 模拟两次写入，观察旧快照被拒绝以及备份保留。[音频](documents/optional-core-showcase.md#audio) · [存档](documents/optional-core-showcase.md#persistence)

## 功能截图

以下保留早期 Windows Player 运行画面，功能入口现已迁到「全部模块」。[查看新版大厅](documents/showcase-guide.md)

<details>
<summary>旧版开发者大厅实拍</summary>

![早期开发者大厅及其功能侧栏](documents/images/demo-6000.7/lobby.png)

</details>

**资源管理 · 引用归零**　[加载两次再释放两次](#第一次验证)，缓存移除，当前引用为 0。

![资源引用归零，日志显示两次获取和两次释放](documents/images/demo-6000.7/released.png)

**GGClient · 切场失败**　[先进入训练场再模拟失败](#启动与恢复)。当前版本会提示缺少必要场景资源。与下图的早期演示一样，当前场景仍为训练场。

![切场失败后保留训练场](documents/images/demo-6000.7/rollback.png)

**WebSocket · 重连后回显**　[模拟服务端断线](documents/websocket-showcase.md)，等会话编号变为 #2 后点「发送并接收回显」，核对返回的「你好，GGNetwork」。

![本地 WebSocket 重新连接后收到新会话回显](documents/images/demo-6000.7/reconnect.png)

**渲染 / 特效 · 2D 冲击波**　[播放特效](documents/effects-showcase.md)，观察实例 ID 和资源租约。[卸载场景后租约归零](documents/images/demo-6000.7/cleanup.png)。

![运行中的 2D 冲击波及实例状态](documents/images/demo-6000.7/effect.png)

## 性能实测

[退出后才到的登录回调，会改掉新会话吗](documents/player-middleware.md) · 验证初始化重试、跨线程回调和宿主退出。

[启动失败后，旧请求还能进大厅吗](documents/player-boot.md) · 在 Windows Player 验证启动依赖、重试和两种退出时机。

[图没变，换了来源还要重审吗](documents/editor-candidate.md) · 从候选图复核到 Unity 入库与交付隔离。

[改一张共享贴图，哪些预制体需要重验](documents/editor-delivery.md) · 核对资源依赖、变更范围和交付清单。

[两个材质互换文件名后，预制体还认得它们吗](documents/editor-rename.md) · 三次打开 Editor，验证冲突拦截、回滚和引用保持。

[导入失败后，预制体还能读到旧图吗](documents/editor-import.md) · 在两个 Editor 进程中检查尺寸拦截、回滚和重试。

[换掉读取实现，旧页面还会收到事件吗](documents/player-scopes.md) · 验证内存和文件读取替换、页面隔离和异常退出清理。

[关掉地图，任务栏还能读到共享配置吗](documents/player-leases.md) · 复核等待取消、迟到结果和最后一次归还。

[回到原房间，复用的角色该恢复谁的状态](documents/player-lifecycle.md) · 跟踪六次切场、同一角色和两次回访。

[只有两个音效声部，第三声会打断谁](documents/player-audio.md) · 检查并发轮转、暂停续播和切场释放。

[NPC 绕障后怎样停止追击并找到新目标](documents/player-pursuit.md) · 观察路径、角色位置和目标切换。

[角色撞墙后，镜头怎样恢复](documents/player-motion.md) · 对比中心射线与球扫，读回遮挡前后的两组画面。

[断线后，结算成功了吗](documents/settlement-recovery.md) · 用同一 Windows Player 跨服务端重启核对重复领取、旧回执与最终余额。

[Windows Player 性能与渲染对照](documents/player-performance.md) · 同一构建对照对象池、UI 局部刷新、图标引用和静态网格合并，另测场景分帧初始化、透明层绘制与退场贴图释放。

## 验证记录

- **2026-12-28 · 配置商店图标批次**　[41fa7ff GitHub Actions](https://github.com/gonglei007/GGFramework-Demo/actions/runs/52310390281/attempts/2) 通过桌面回归 11/11 阶段。Editor 冒烟 269 项，Windows Player 冒烟 268 项，[商店各 19/19，含新增 CsAsync 各 8/8](documents/showcase-verification.md#41fa7ff-远端验收)。[Android 开发包检查](documents/showcase-verification.md#41fa7ff-android-apk-检查)通过，未运行真机。
- **2026-12-28 · CsAsync 远端验收**　[70c0c9a GitHub Actions](https://github.com/gonglei007/GGFramework-Demo/actions/runs/52277331504/attempts/2) 通过桌面回归 11/11 阶段。Editor 和 Windows Player 启动与运行期各 97/97，含 [CsAsync 各 6/6](documents/showcase-verification.md#70c0c9a-远端验收)。[Android 开发包检查](documents/showcase-verification.md#70c0c9a-android-apk-检查)通过，未运行真机。
- **2026-12-28 · CsAsync 可选编排**　[独立克隆验收](documents/showcase-verification.md#csasync-可选编排)通过 Editor 和 Windows Player 启动与运行期各 97/97，移除包后 Editor 通过 91/91。
- **2026-12-23 · I3-03 重连复核**　[ab1a179 GitHub Actions](https://github.com/gonglei007/GGFramework-Demo/actions/runs/51258942925) 通过 11/11 阶段。Editor 与 Windows Player 启动与运行期各 82/82，含[重连等待各 10/10、补拉交接各 8/8](documents/showcase-verification.md#ab1a179-远端验收)。Android 开发包检查通过，[真机切后台和切网](documents/android-regression.md#i3-03-真机切后台与切网)待验。
- **2026-12-23 · I3-03 重连复核**　[c3eb8f4 GitHub Actions](https://github.com/gonglei007/GGFramework-Demo/actions/runs/51249858397) 通过 11/11 阶段。Editor 和 Windows Player 启动与运行期各 82/82，含[重连等待各 10/10、补拉交接各 8/8](documents/showcase-verification.md#c3eb8f4-远端验收)。Android 开发包检查通过，[真机切后台、切网](documents/android-regression.md#i3-03-真机切后台与切网)待验。
- **2026-12-23 · I3-03 两个重连时点**　[7da04fa GitHub Actions](https://github.com/gonglei007/GGFramework-Demo/actions/runs/51244664774) 通过 11/11 阶段。Editor 和 Windows Player 启动与运行期各 82/82，其中[重连等待各 10/10、补拉交接各 8/8](documents/showcase-verification.md#7da04fa-远端验收)。Android ARM64 IL2CPP 开发包检查通过，[真机切后台和切网](documents/android-regression.md#i3-03-真机切后台与切网)待验。
- **2026-12-23 · I3-03 重连等待远端验收**　[53d2de2 GitHub Actions](https://github.com/gonglei007/GGFramework-Demo/actions/runs/51204849183) 通过 11/11 阶段。Editor 与 Windows Player 启动与运行期各 74/74，含[重连等待与旧回调隔离各 10/10](documents/showcase-verification.md#53d2de2-远端验收)。Android ARM64 IL2CPP 开发包构建和签名检查通过，[真机切后台、切网](documents/android-regression.md#i3-03-真机切后台与切网)待验。
- **2026-12-23 · I3-03 重连等待**　[独立克隆 11/11 阶段](documents/showcase-verification.md#i3-03-重连等待与旧回调隔离)。Editor 和 Windows Player 启动与运行期各 74/74，含旧连接与迟到回调隔离各 10/10。[Android 真机切后台和切网](documents/android-regression.md#i3-03-真机切后台与切网)待验。
- **2026-12-23 · I3-02 远端验收**　[2e358e6 GitHub Actions](https://github.com/gonglei007/GGFramework-Demo/actions/runs/51102824866) 通过 11/11 阶段。Editor 和 Windows Player 启动与运行期各 64/64，其中[新增故障注入各 10/10](documents/showcase-verification.md#i3-02-联机故障注入)。[Android ARM64 IL2CPP 开发版 APK](documents/showcase-verification.md#android-apk-构建检查) 构建与签名检查通过，未运行真机测试。
- **2026-12-22 · I3-02 联机故障注入**　[独立克隆 11/11 阶段](documents/showcase-verification.md#i3-02-联机故障注入)。Editor 和 Windows Player 启动与运行期各 64/64，含 10 项新增检查，覆盖两次断线、并发刷新、重试上限和登录、模拟支付的单次送达。
- **2026-12-22 · 联机恢复**　[4729637 远端回归](https://github.com/gonglei007/GGFramework-Demo/actions/runs/51083158782)与独立克隆均通过 11/11 阶段。Editor 与 Windows Player 启动与运行期各 54/54，其中[联机恢复 12/12](documents/showcase-verification.md#i3-01-联机恢复)。
- **2026-12-21 · I1 资源生命周期**　[7 项通过条件与双端回归对照](documents/showcase-verification.md#i1-06-资源生命周期验收)。[f5d3a9b 远端](https://github.com/gonglei007/GGFramework-Demo/actions/runs/50644853583)通过 11/11 阶段。独立克隆补测同名页面重开和场景资源销毁次数后，Editor 与 Windows Player 启动与运行期均为 42/42。
- **2026-12-20 · 四类资源作用域**　[独立克隆通过 11/11 阶段](documents/showcase-verification.md#i1-05-四类资源作用域)，Editor 与 Windows Player 各通过 41 项启动与运行期断言，覆盖切场回滚、取消重试和换账号清理。
- **2026-12-20 · GGResource Groups preview.2**　[独立克隆通过 11/11 阶段](documents/showcase-verification.md#i1-04-groups-preview2)，Editor 与 Windows Player 各通过 9 项新增断言，覆盖四处资源迁移及新旧接口混用。
- **2026-12-20 · GGData Config**　[独立克隆通过 11/11 阶段](documents/showcase-verification.md#ggdata-config-配置商店)，Editor 和 Windows Player 的商店断言各 9/9，覆盖有效切换、失败保留和迟到图标隔离。

- **2026-12-15 · 本页实拍**　基于 [`e53f402`](https://github.com/gonglei007/GGFramework-Demo/commit/e53f4025b80feb1f0e5e9d97bbd3d65e923aa74d) 构建 Windows x64 Mono Player。临时采集脚本调用示例操作并截取运行画面，未随工程发布。[采集步骤与边界](documents/showcase-guide.md#首页实拍)
- **2026-12-14 · 完整回归**　[`b3b91c9` 通过全部 11 个阶段](https://github.com/gonglei007/GGFramework-Demo/actions/runs/49210889709)。Edit Mode 215/215，音频 Play Mode 15/15，Editor 与 Player 启动测试各 33/33。[分项记录](documents/showcase-verification.md) · [后续运行](https://github.com/gonglei007/GGFramework-Demo/actions/workflows/unity-regression.yml)

<details>
<summary>历史验证与旧版截图（Unity 6000.3.13f1）</summary>

### 2026-11-22 预览版升级验证

2026-11-22 使用 Core **v0.4.0-preview.1**（`4092c62`）的独立克隆曾通过七阶段回归。该记录对应当时的版本。 [验证记录与来源](documents/verification-2026-11-22/README.md) · [缓存与队列实际画面](documents/resource-budget-guide.md#windows-player-实际画面)

### 2026-11-20 实跑回归

Windows 11 / Unity 6000.3.13f1 下，Core 66/66、Editor 冒烟 28/28、Windows x64 Mono Player 冒烟 27/27。新增生命周期每轮 35 项，关闭 Domain Reload 连续两轮及 Player 均通过。[运行证据](documents/verification-2026-11-20/results.json) · [复现入口与未覆盖项](documents/showcase-guide.md#生命周期与重复播放回归)。当时修复了大厅 UI 归属清理、内置 Loxodon 重复播放标记及三个旧 NGUI Prefab 的脚本引用。

[旧版大厅](documents/images/showcase-current.jpg) · [热更回退](documents/showcase-guide.md#windows-player-实拍热更回退) · [认证重登](documents/game-server-auth-showcase.md#windows-player-实拍刷新被拒与重登) · [存档冲突](documents/optional-core-showcase.md#persistence)

以下三张图保留旧版操作与布局，运行基线为 [`7fd311a`](https://github.com/gonglei007/GGFramework-Demo/commit/7fd311a7c925e8ee61a37e5a604a5549cc4395e3)。

### 资源预算与范围保护

加载 A、B 后执行 **Trim 到预算**。预算为 24 KB，两张纹理的声明总权重为 32 KB。它们仍在保护范围内，所以两项都被保留。 [资源预算与队列指南](documents/resource-budget-guide.md)

![资源预算页面显示 A、B 两张受保护的纹理，总权重 32 KB，Trim 后移除 0 项](documents/images/showcase-resource-budget.jpg)

### WebSocket 断线重连

模拟服务端断线后，界面显示已自动连接到会话 #2。再次发送消息，回显区收到相同内容。 [WebSocket 体验指南](documents/websocket-showcase.md)

![WebSocket 页面在会话 #2 收到回显，操作记录显示此前断线并自动重连](documents/images/showcase-websocket-reconnect.jpg)

### 切页与代次令牌

从主页启动异步加载并切到背包。背包先显示自己的资料，随后到达的主页回调被忽略，计数显示「已应用 1 次，已忽略旧回调 1 次」。 [切页代次令牌指南](documents/page-generation-showcase.md)

![背包页显示自己的加载资料，日志记录旧主页回调已被忽略](documents/images/showcase-page-generation.jpg)

</details>

## 项目导航

- **继续体验**　[开发者体验指南](documents/showcase-guide.md) · [大厅源码](unity_project/Assets/FrameworkShowcase) · [客户端启动配置](documents/client-startup-showcase.md)
- **接入项目**　[GGFramework-Docs](https://github.com/gonglei007/GGFramework-Docs#readme) · [模块仓库索引](https://github.com/gonglei007/GGFramework-Docs#模块仓库索引) · [依赖图与版本](https://github.com/gonglei007/GGFramework-Docs#模块关系)
- **回到知识库**　[GameDevMind](https://github.com/gonglei007/GameDevMind#readme) · [六篇实践导读](https://github.com/gonglei007/GameDevMind/blob/main/docs/工程实践/GGFramework.md) 采用 Demo `e2a7586`、Unity 6000.3.13f1 与 Core v0.3.0。复现文章时请按导读切换版本。

### 模块关系

[Core](https://github.com/gonglei007/GGFramework-Core#快速开始) 提供基础能力，[GGClient](https://github.com/gonglei007/GGFramework-GGClient#核心能力与模块职责) 串联启动和恢复。按功能查阅 [GGResource](https://github.com/gonglei007/GGFramework-GGResource#快速开始)、[GGNetwork](https://github.com/gonglei007/GGFramework-GGNetwork#快速开始)、[GGUI](https://github.com/gonglei007/GGFramework-GGUI#快速开始)、[GGUser](https://github.com/gonglei007/GGFramework-GGUser#快速开始)、[GGRendering](https://github.com/gonglei007/GGFramework-GGRendering#readme)、[GGData](https://github.com/gonglei007/GGFramework-GGData#快速开始) 和 [GGAudio](https://github.com/gonglei007/GGFramework-GGAudio#快速开始)。

<details>
<summary>单独调试、构建与包版本</summary>

### 环境

- 在 **GGFramework → Demo → Modules** 选择 **Play Feature Lobby** 或 **Play UGUI Sample** 可跳过启动流程。验证启动与资源交接请使用 **Play Showcase**。
- 用 **Build Windows Showcase** 构建后运行 `unity_project/output/showcase/GGFrameworkDemo.exe`。默认进入启动页，参数 `--showcase-lobby` 或 `--ugui` 可直达对应示例。
- [依赖清单](unity_project/Packages/manifest.json) 指定版本，[锁文件](unity_project/Packages/packages-lock.json) 记录实际提交。ClientStartup 固定到 [`v0.1.0-preview.2`](documents/showcase-verification.md#clientstartup-发布标签独立克隆验收)（`74628d0`），Runtime `0.1.3` 与 Flow、Recovery `0.1.0-preview.3` 的[三个标签](documents/client-startup-showcase.md#运行期包版本)均指向 `284b9b1`。[GGClient 六种安装组合与回退验收](documents/showcase-verification.md#ggclient-独立安装与回退)
- 旧版单独 Bundle 示例使用 [Bundle Version Store](https://github.com/gonglei007/GGFramework-GGResource/tree/versioning-v0.1.0-preview.1/GGResource/Packages/com.gonglei.ggframework.ggresource.versioning) 和 [FileDownloadClient](https://github.com/gonglei007/GGFramework-GGNetwork/blob/transport-v0.1.0-preview.5/Transport/README.md#streaming-file-downloads)，通过本机 HTTP 下载安装真实 Bundle，校验发布端 SHA-256。生产发布与渠道接入需单独验证。

### 工程组成（`unity_project/Assets/ggsource/`）

- **`LuaFramework/`** —— 位于 ToLua 之上的 Lua 框架层，包括 `Common` / `ConstDefine` / `Controller` / `Framework` / `Manager` / `Network` / `ObjectPool` / `Utility` / `View` 及入口 `Main.cs`。
- **`Scripts/`** —— C# 运行时与系统层，按职责分目录。
  - `Systems/` 包含各功能单例系统（`ResourceSystem` / `NetworkSystem` / `UISystem` / `UserSystem` / `DownloadSystem` / `GameSystem` / `LuaSystem` / `SoundSystem` / `PackageSystem` / `ExtractSystem` 等），均继承自 Core 的 `Singleton<T>`。
  - `UI/`、`User/`（SDK 接入）、`Network/`、`Resource/`、`Platform/`、`Hotfix/`、`Utils/`、`VFX/`、`Animation/`、`Editor/` 等。

[Outbox 上报队列和 GGData 落盘](documents/cross-module-regression.md#outbox-与-ggdata-持久化)覆盖满队拒绝、写入冲突、显式丢弃与恢复确认。

旧 `HttpNetworkSystem` 和 `DownloadSystem` 通过 GGNetwork Transport 发请求。C# 和 Lua 继续使用原入口。请求句柄提供状态、响应读取与取消。[旧接口与句柄类型](documents/showcase-guide.md#http-与-sdk-的边界)

### 关于「副本对齐」（ADR-0003）

旧 `GameDebugger` 继续服务启动 Prefab 和 ToLua。旧 `ZipUtil` 保留 C# 和 Lua 方法名，网络文本编解码使用 Core 的 `GZipText`，带密码和进度回调的 ZIP 归档读取由 Demo 的 SharpZipLib 适配负责。

`GameDebugger` 由旧 Prefab 挂载，FPS 计数器和全局日志由宿主自行配置。[旧日志与 ZIP 入口](documents/showcase-guide.md#旧日志与-zip-入口)

</details>

### 自动化 Unity 回归与 CI

停止播放后，可在 **GGFramework → Demo** 下分别执行 **Run Smoke Tests** 和 **Run Startup Smoke Tests**。完整回归还会检查关闭 Domain Reload 后连续两次退出与 Player 清理。

[一次性 runner 使用说明](tools/ci/README.md) · [Unity 验收清单](ci/unity-regression.json) · [首页浏览器检查](tools/check-readme.cjs)

分支推送触发 Unity 作业，需要已激活的 Windows 工作机。一次性 runner 优先使用[工作机存储配置](tools/ci/README.md)，未配置时默认在 SSD 上创建工作目录和共享 UPM 缓存。运行 `./tools/ci/Start-OneShotRunner.ps1 -ShowPaths` 可预览路径，未配置时也可用 `-RunnerRoot` 和 `-UpmCacheRoot` 分别指定。

PR 中的契约检查及首页检查独立运行。确认实跑结果请核对同一提交的 **Unity Regression** 作业与报告。
