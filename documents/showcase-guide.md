# 开发者体验指南

## 云海航线

**[星轨挑战](star-flight.md)**　从默认启动页离线进入晴空港，点「星轨挑战」选关。无需先完成巡游。限时命中移动目标，结算后重试、进入下一关或返回大厅。闯关进度独立保存。联机开发版可在局内点「模拟断线」，恢复后继续挑战。选关页可切换账号，分别检查成绩。

![晴空港的航标巡游](images/skyport/harbor.png)

1. 运行 **GGFramework → Demo → Play Showcase**，选择离线或联机模式并启程。想复现失败与重试，打开启动页右上角的 **开发者工具**，沿用下文的英文按钮。
2. 点击发光的航标，按灯塔、观星台、飞艇的顺序走完航线。点 **领取 1 金币** 后，点右上角的金币，查看 Core 事件和记录。若关闭过金币订阅，恢复订阅后再领取。
3. 航标进度保留到本次大厅退出。切到商店后按 Esc 返回可以继续，每次进入大厅只可领取一次。奖励只影响本地 Core 示例，不写入账号、存档或支付系统。
4. **全部模块** 打开功能目录。模块内可以收起操作记录，宽屏可用侧栏切换。**UI 体验** 会前往独立的 UGUI 场景，离开当前大厅。
5. 底栏 **配置商店** 和 **渲染特效** 分别打开[空港补给站](config-shop.md)与[星辉试射场](effects-showcase.md)。用 **开发者工具** 查看底层操作，用 **体验视图** 返回同一模块的游戏界面。

![全部模块入口](images/skyport/modules.png)

**[开发版故障演练](runtime-diagnostics.md#开发版故障演练)**　从「联机探索」进入晴空港，按 F3，依次点「资料 503」「Token 过期」「断开连接」。每次等结果出现再继续。第一次重试 1 次，第二次刷新 1 次且恢复重试归零，第三次补回两条积分记录。关闭面板再推送积分，核对只加一次。

**[运行诊断](runtime-diagnostics.md)**　启动页的开发者工具、大厅的全部模块和各模块的操作记录旁都有入口。也可按 **F3** 覆盖当前界面。切场准备到 2/5 时，对照场景和候选资源的持有数。返回原画面取消后再打开，候选持有应归零。

### 装备与三发挑战

1. **挑选装备**。在 **配置商店 → 空港集市** 试购星图罗盘，点 **打开背包**。也可以从晴空港底栏打开 **角色背包**。点击物品查看详情，再点 **装备**。再次点开可卸下。Esc 先关详情，再返回原界面。
2. **出发**。点 **去训练**。候选场景实际完成 2/5 项资源时暂停，点 **确认启程** 交付剩余资源。也可以先从 **场景切换** 进入补给站，再试 **前往训练场 → 取消切换** 或 **模拟切场失败**。两次都应保留补给站，再次启程成功后才卸载旧场景。
3. **打靶**。点击圆靶，内、中、外圈分别得 10、6、3 分。装备任意物品每次命中再加 2 分。靶外点击不消耗次数，三发后点 **再来一轮**。得分只在本地显示，切换到另一个场景或退出账号时清空。
4. **查看特效**。在训练场点 **进入试射场**。首次点击靶心按装备的图标类型试射，药剂为命中火花，护盾与水晶为冲击波，星形物品为方向火花。之后可手动选择其他动效。切换装备会重置试射选择。

![飞行员背包与当前装备](images/skyport/inventory.png)

[装备详情](images/skyport/details.png) · [加载到 2/5 时取消或继续](images/skyport/crossing.png) · [训练场实拍](images/skyport/training.png)

[角色背包](../unity_project/Assets/FrameworkShowcase/FrameworkShowcase.FlightPack.cs) 复用 GGUI 的 Inventory 页面和 Details 窗口。背包仅保存物品数据，关闭时归还页面并清空借用的图标引用。[场景切换](../unity_project/Assets/FrameworkShowcase/FrameworkShowcase.Journey.cs) 复用 GGClient 和原有五项场景加载流程。返回空港只切换界面，当前场景由会话继续持有。账号切换后清空背包、装备、得分与场景。**开发者工具** 保留原来的并发、缺少装饰和取消测试。

### Windows Player 实拍复测

运行 **Build Windows Showcase** 后在仓库根目录执行以下 PowerShell 命令。请在有图形设备的 Windows 桌面运行。脚本会进入真实大厅，调用与按钮相同的处理方法，检查点亮顺序、切页保留、订阅关闭和防止重复领奖，还会验证试购超额保护、同 ID 商品隔离、取消后重新上架、试射重播及离开时释放场景，同时覆盖装备、切场取消、失败回退、训练计分及换号清理，共输出 13 张 PNG。请保持窗口可见，空白画面会使验证失败。日志包含 `PASS Voyage`、`PASS Outfitter` 和 `PASS Skyport`，成功退出码为 0。

```powershell
$out = Join-Path $env:TEMP ("skyport-" + [guid]::NewGuid())
New-Item -ItemType Directory -Path $out | Out-Null
$exe = "./unity_project/output/showcase/GGFrameworkDemo.exe"
& $exe -force-d3d11 -screen-fullscreen 0 -screen-width 1280 -screen-height 720 --showcase-skyport --showcase-output $out -logFile "$out/player.log" | Out-Null
```

[主视觉与生成提示词](../art/SkyHarbor.md) · [启动页与进度](../unity_project/Assets/FrameworkShowcase/StartupShowcase.Skyport.cs) · [大厅和航标](../unity_project/Assets/FrameworkShowcase/FrameworkShowcase.Skyport.cs) · [实拍验证](../unity_project/Assets/FrameworkShowcase/SkyportVerification.cs)

## 历史画面

以下是早期的开发者大厅，保留原始截图和当时的操作记录。

![Windows Player 开发者体验大厅，显示功能侧栏、操作区与操作记录](images/demo-6000.7/lobby.png)

## 首页实拍

2026-12-15 在 [Demo `e53f402`](https://github.com/gonglei007/GGFramework-Demo/commit/e53f4025b80feb1f0e5e9d97bbd3d65e923aa74d) 的独立副本中，用 Unity 6000.7.0f1 构建 Windows x64 Mono Player。临时脚本在 Player 内调用与按钮相同的处理方法，用 `ScreenCapture.CaptureScreenshot` 保存 1280×1000 原始帧。它只用于采集，未加入正式工程。以下步骤可手动复现。

1. 在[客户端启动页](images/demo-6000.7/start.png)选择 **Start offline · activate v2**，等待进入大厅。
2. 进入「资源管理」，[两次获取同一资源](images/demo-6000.7/double.png)，再逐次释放至零。
3. 回到「开始体验」，打开 GGClient，进入训练场后模拟切场失败。核对当前场景仍为训练场。
4. 在「HTTP 网络」连接本地 WebSocket，模拟服务端断线，在新会话中发送回显消息。
5. 在「渲染 / 特效」播放 2D 冲击波，再[播放命中火花](images/demo-6000.7/both.png)，点击「卸载特效场景」，核对[资源租约归零](images/demo-6000.7/cleanup.png)。

[查看各步实拍](../README.md#功能截图) · [旧版大厅](images/showcase-current.jpg) · [2026-11-19 初版截图](images/showcase.png)

截图展示本机回环服务和示例资源的结果。鼠标命中、真机与生产服务需另行验证。退出和重复播放请查阅[生命周期回归](#生命周期与重复播放回归)。

## 启动

安装 Git 和 Unity 6000.7.0f1 后，单独克隆 Demo：

```powershell
git clone https://github.com/gonglei007/GGFramework-Demo.git
```

Core 由 Unity Package Manager 自动从公开 GitHub 仓库获取，固定依赖为
`https://github.com/gonglei007/GGFramework-Core.git#v0.4.0-preview.3`。
音频由 [GGAudio `v0.1.0-preview.2`](https://github.com/gonglei007/GGFramework-GGAudio/releases/tag/v0.1.0-preview.2) 提供，存档使用 [GGData Persistence `0.1.0-preview.2`](https://github.com/gonglei007/GGFramework-GGData/releases/tag/persistence-v0.1.0-preview.2)。[可选包体验指南](optional-core-showcase.md)
UPM 从 GitHub 安装 manifest 中固定的 ClientStartup、ClientRuntime、ClientFlow、ClientRecovery、GGUser 启动适配包和其他独立包。旧场景的兼容组件随 Demo 一起提供。[客户端启动体验](client-startup-showcase.md)

用 Unity 6000.7.0f1 打开 `unity_project`。选择 **GGFramework → Demo → Play Showcase**，在启动场景选择离线或联机后进入大厅。只调试功能模块时，选择 **GGFramework → Demo → Modules → Play Feature Lobby**，或直接播放 `Assets/FrameworkShowcase/Scenes/FrameworkShowcase.unity`。
场景已加入 Build Settings 并作为默认构建入口，旧 Launcher / Demo 场景仍保留。

联机启动后，打开[联机恢复](client-startup-showcase.md#联机恢复)。先推送积分，再模拟后台断线，让服务端序号领先本地两条。回到前台后观察会话、连接编号、订阅和积分追平过程。重新登录后可在同页体验[双断线、并发 401、连续 503 和刷新拒绝](client-startup-showcase.md#联机故障注入)，或[在重连等待期间登出、切换账号和退出大厅](client-startup-showcase.md#重连等待时退出或换号)。

大厅首页的 **GGClient · 运行、切场与恢复** 提供挂起恢复、场景回退、重启和账号切换。在运行面板或 UI 导航页可观察[全局、账号、场景与页面的资源持有数](client-startup-showcase.md#四类资源作用域)。选择联机启动还可在这里体验一次真实回环 HTTP 503 后恢复读取资料。[运行期体验步骤](client-startup-showcase.md#运行切场与恢复)

大厅独立于旧 `GameSystem`、Lua 业务入口和线上热更检查。资源页的热更演示由按钮触发，并使用本机回环服务。
默认支持 Windows Editor / Windows 桌面 Player。其他桌面平台需匹配的 ToLua 原生插件；
回环 HTTP fixture 使用 TCP，不适用于 WebGL。示例 Bundle 需针对当前目标平台重新生成。

首次导入需要 Git 位于 PATH 中，并能访问 GitHub 和 Unity 包服务。Unity Package Manager 会取得 manifest 中声明的 Core 固定版本与 Unity 包；“离线体验”指完成包解析后运行示例不依赖公网业务服务。若出现 Git executable not found，安装 Git 后重启 Unity Hub；若下载失败，检查 GitHub / Unity 包服务网络连接。

## 操作与预期结果

| 体验页 | 操作顺序 | 观察结果 | 实际 API |
| --- | --- | --- | --- |
| Core | 金币为 0 时进入 Running → 发布金币 → 再进入 | 首次被守卫拒绝，再次成功 | `StateMachine<T>.AddTransitionGuard/ChangeState` |
| Core | 取消订阅 → 发布 → 恢复订阅 → 发布 | 取消后金币不变，恢复后增加一次 | `EventBus.Subscribe/Unsubscribe/Publish` |
| Core | 取出 → 归还 → 再取出 | 日志中的 instanceID 相同 | `GameObjectPool.Get/Release` |
| Core | 后台计算、协程延迟 | 界面继续响应；显示工作线程与主线程编号及完成数 | `TaskSystem.QueueJob`、`MainThreadDispatcher.Post`、`CoroutineUtil` |
| [配置 / 商店](config-shop.md) | 快速换表 → 8 件集市 → 暂留首批 → 取消批次 → 模拟首图缺失 | 旧结果不写回，取消后释放全部持有，缺图时其余 7 项完成 | `ConfigTable.TryReplace`、`ConfigSnapshot.Get`、`ResourceGroups.AcquireAsset` |
| 资源 | 加载两次 → 释放两次 | 引用 1 → 2 → 1 → 0，最后移除缓存 | `Resources.LoadAsync`、`FindAsset`、`AcquireAsset`、`Dispose` |
| 资源 | 加载缺失资源 → 加载正常资源 | 失败状态可恢复，不阻塞后续加载 | 同上 |
| 资源 | Simulation 模拟加载 | 不打包即可读取工程内配置 | `SimulationResources`、`SimplePathInfoParser` |
| 资源 | Build Sample Bundles → 加载真实 AssetBundle | 清单与真实 Bundle 读取成功 | `BundleManifestLoader`、`BundleManager`、`FileAsyncBundleLoaderBuilder`、`BundleResources` |
| 资源 | Build Sample Bundles → 验证热更切换与回退 | 通过 HTTP 直接打开普通 Bundle，再校验并切换 v1、v2，拒绝损坏的 v3，最后从缺文件的 v2 回退至 v1 | `NativeBundleLoader`、`FileDownloadClient.Download`、`BundleVersionStore.Activate/ReadActiveVersion` |
| 资源预算 / 队列 | 加载 A / B → trim → 结束旧范围只保留 A | 保护范围可超预算；空闲 B 被驱逐，实际纹理销毁 | `BudgetedResourceCache.Add/TryGet/UnpinAll/TrimToBudget` |
| 资源预算 / 队列 | 入队 A / 重复 A / B / C → 完成 → 取消 → 同键替换 → 重放旧回调 | 去重、最多两项、FIFO 续接；过时租约不改变新请求 | `ResourceRequestQueue.GetOrCreate/Pump/Complete/CancelAll` |
| HTTP | 成功 200 → 业务失败 409 | 记录 JSON，业务失败显示反馈 | `HttpNetworkSystem.PostWebRequest` |
| HTTP | 服务不可用 503 → 取消 / 重试 → 成功 200 | 取消不会重发；手动重试再次收到 503；后续正常请求成功 | `onWaiting/onResponseError/onDialog` |
| UI | 背包 → 详情 → 关闭所有窗口 → 再开详情 → 返回 | 页面栈恢复 Home，归属背包的窗口隐藏 | `UISystem.PresentPage/ShowWindow/HideAllWindows/DismissPage` |
| UI | 启动加载并切页 | 新页资料应用后，旧页结果被忽略 | [Core 代次令牌](page-generation-showcase.md) |
| 音频 / 存档 | 连续播 3 次音效 → 播放、暂停、续播音乐 | 复用两个声部，音乐从暂停位置继续 | `AudioChannels` |
| 音频 / 存档 | 运行存档冲突 | B 的旧快照被拒绝，当前文件与备份各保留对应版本 | `CompareExchangeTextFile` |
| 用户 | 注入一次登录失败 → 登录重试 | 收到失败事件，之后登录成功 | `ChannelSdkSession.Login/Changed` |
| 用户 | 支付成功 / 失败 / 取消 → 登出 → 再登录 | 三种事件各触发一次；UID 保持一致 | `ISDK`、`SDKPay/SDKLogout` |
| Lua | 修改倍率 → 执行 | C# 读取修改后的 Lua 返回值；语法错误显示原因 | `LuaState.DoString<string>` |

所有界面操作调用真实框架类。侧栏和操作记录使用 IMGUI，UI 页的页面栈与窗口显示状态由已有 UISystem 驱动。
对象池中的 token 是用于观察复用身份的空 GameObject；没有额外模型或渲染资源依赖。

热更演示从构建产物读取发布端 SHA-256，通过回环 HTTP 下载清单和 Bundle。模拟缺文件的操作发生在本轮的临时版本库里。**Build Windows Showcase** 生成可访问本机 HTTP fixture 的开发包，并在构建后恢复项目的 HTTP 设置。

## 资源示例

Core 0.4 的独立 **资源预算 / 队列** 页使用运行时纹理和受控模拟完成，演示缓存权重与请求租约；与下述 GGResource 引用计数 / AssetBundle 示例分别维护。[逐步体验说明](resource-budget-guide.md)给出每次操作的预期结果、真实 I/O 边界和退出清理顺序。

配置源文件为 `Assets/FrameworkShowcase/Resources/FrameworkShowcase/Config.json`。
本地后端通过 Unity `Resources.LoadAsync<TextAsset>` 读取配置，将**运行时 TextAsset 副本**交给大厅独立的 GGResource Groups 实例。连续加载和释放可观察引用数从 1 到 2、再到 1 和 0。引用归零销毁副本，导入的源资源仍可读取。缺失请求保留现有缓存，可继续加载正常配置。界面读取文本不会增加持有，`CachedResource` 仅用于读取条目身份和计数。[四处资源的持有与释放](resource-groups-showcase.md#借用与持有)

**Build Sample Bundles** 构建配置、双组资源及其依赖、热更版本，输出至 `Assets/StreamingAssets/ShowcaseBundles/`，
使用当前 Build Target，同时生成原路径需要的 Loxodon `BundleManifest`。产物已被现有 `.gitignore` 排除，
切换平台或修改配置后重新构建即可。Simulation 与 Bundle 示例使用 `showcaseconfig@完整资产路径`。

这是本地资源加载与生命周期的最小闭环；生产环境的版本比对、下载、校验、解密、增量更新、回滚，
仍应按 GGResource / Demo 原有发布流程配置，不在大厅中隐式连接旧业务服务。

旧 `ggsource` 的 `DownloadSystem.RequestDownload` 通过独立的 `FileDownloadClient` 下载文件。原进度、
总字节数和成功 URL 回调仍可调用。旧请求句柄的 `Abort()` 可取消单个任务，`ClearDownLoad()` 可清空待处理下载。
失败和取消会保留目标文件，并通过 `DemoHttpRequest.State` 和 `Callback` 通知。文件下载接口不提供原始 HTTP 响应，句柄的
`Response` 为空。默认最多重试三次，每次等待三秒，并采用平台的证书校验。Editor 和 Windows Player 的回归会
从旧接口验证进度、总量、成功只回调一次、重试等待时取消和失败保留文件。

旧 `PackageSystem` 的更新流程也通过 `FileDownloadClient` 读取 `files.txt` 和资源文件。单次更新最多同时下载五个文件，全部成功后沿用旧同步和版本文件写入流程。关闭该组件会清理本批下载；重试耗尽时保留已安装文件，并沿用原弹窗或完成回调。旧启动入口继续直接完成，回归在临时目录里用回环服务执行后续更新状态。

### Windows Player 实拍：热更回退

点击「验证热更切换与回退」后，面板显示 v1 安装、v2 激活、v3 校验失败时继续读取 v2，以及 v2 缺失后恢复读取 v1。

首次体验请重新运行 **Build Sample Bundles**。下方截图展示单独的 Bundle 回退。同一按钮还会验证 GGHotUpdate 和 GGLua，可对照 preview.5 的[统一热更新架构图](hot-release.md#统一热更新架构图)和[热更新原理图](hot-release.md#热更新原理图)查看配置表、Bundle 与 Lua 如何一起切换。

先在浏览器对比[临时回退](https://gonglei007.github.io/GGFramework-Docs/architecture/hot-update-architecture.html#fallback)和[回滚持久化](https://gonglei007.github.io/GGFramework-Docs/architecture/hot-update-architecture.html#persist)，再按[验收步骤](hot-release.md#体验步骤)运行 **Run Smoke Tests**，核对磁盘选择及离线重启结果。

![Windows Player 的资源管理页，面板显示六项热更检查通过，操作记录确认从 v2 回退并读取 v1](images/showcase-hot-update-rollback.png)

### HttpDNS 回环体验

在「HTTP 网络」页找到「HttpDNS：解析、TTL 与回退」。本地服务为 localhost 返回 127.0.0.1，TTL 为 2 秒。

1. 点「解析 / 再查」观察首次解析与请求计数。再点一次，缓存命中，解析服务计数保持不变。
2. 点「TTL 到期后刷新」推进示例时钟。过期缓存被移除，再向本机解析服务查询一次。
3. 点「解析失败并回退」。本地解析服务返回 503，业务 GET 仍使用原来的 localhost，并显示真实 HTTP 状态。

Demo 通过固定的 [GGNetwork HttpDNS 预览包](https://github.com/gonglei007/GGFramework-GGNetwork/tree/httpdns-v0.1.0-preview.2/HttpDNS) 调用 RawHttpClient。Editor 和 Windows Player 的冒烟验证同域请求合并、TTL 边界、原域名回退，以及退出后晚到的结果不写回缓存。演示仅使用回环 HTTP。

## HTTP 与 SDK 的边界

回环 HTTP 页使用 GGNetwork Transport `0.1.0-preview.5` 的 `RawHttpClient`，由 Unity Package Manager 按提交解析。
体验页持有客户端，每次操作创建一个请求，退出时取消剩余请求并释放客户端。在响应快照上读取 HTTP 状态和响应正文。
`ShowcaseServer` 在 `127.0.0.1` 提供固定成功、业务失败和 503 响应。界面分别显示 HTTP 状态和业务码，
所以库存不足会显示 HTTP 200、业务 409。503 可显式重试一次或取消，点击取消当前请求会使本次结果失效。
游戏服认证使用 GGUser 的会话适配器。旧 `ggsource` 的 C# 启动流程通过 `GameSystem` 和 `SubGameSystem` 调用
`HttpNetworkSystem`。Lua 的 `HttpNetworkManager` 通过 `GetServiceRequestX` 和 `PostServiceRequestX` 调用同一实例，
回调仍接收 JSON 字符串。这些请求现在由 GGNetwork Transport 的 `RawHttpClient` 发送，沿用设备与授权请求头、
业务错误回调和确认重试流程。旧方法继续返回可观察、可取消的请求句柄。C# 使用 `DemoHttpRequest`、`DemoHttpRequestState` 和
`DemoHttpResponse`；显式声明旧第三方类型的源码需要更新类型名。返回句柄可读取 `State`、`Response.StatusCode`、
`Response.DataAsText`、响应字节与响应头，`Abort()` 后由 `Callback` 通知。Lua 可以继续调用旧方法，并从新生成的
ToLua 绑定读取上述属性与调用 `Abort()`。低层 `PostWebRequest` 的重载沿用 ToLua 显式委托，使用 `System.Action_SimpleJson_JsonObject(fn)` 传入回调。Demo 的 HTTP 与下载均由 GGNetwork Transport 发送。
`HttpRequestTimeout` 配置整体请求时限，关闭该时限时使用 `HttpConnectTimeout` 作为后备。Editor 和 Windows Player 的
回归使用本地服务覆盖 GET 和 JSON 签名、表单、Lua 回调、业务错误、确认和拒绝重试、请求超时及主动取消。
[GGNetwork Transport 接入说明](https://github.com/gonglei007/GGFramework-GGNetwork/blob/transport-v0.1.0-preview.5/Transport/README.md)

大厅向 GGUser 的 `ChannelSdkSession` 注入本地 `ShowcaseSDK`。点击「注入一次登录失败」后可重试。登录后依次选择支付成功、失败和取消，每笔模拟订单产生一次结果事件。登出后可以再次登录，重开大厅时会创建新的渠道会话。

模拟 UID 保存在 `Application.persistentDataPath/GGFrameworkShowcase/demo-uid.txt`，支付金额为 0。真实渠道通过宿主的 `IChannelSdk` 适配器接入。 [渠道包接入指南](https://github.com/gonglei007/GGFramework-GGUser/tree/channels-v0.1.0-preview.1/GGUser/Packages/com.gonglei.ggframework.gguser.channels)

Lua 页每次创建并释放独立解释器，只运行基础 Lua 规则，不加载旧业务脚本、Unity Lua 模块或远程补丁。

### 旧日志与 ZIP 入口

旧 `GGFramework.prefab` 和 ToLua 保留 `GameDebugger`，Lua 仍可调用 `GameDebugger.sPushLog`。旧 `ZipUtil.Zip` / `Unzip` 经 [Core GZipText](https://github.com/gonglei007/GGFramework-Core#040-preview3gzip-文本编解码) 编解码 UTF-8，Lua 的 `Unzip` 同时接受二进制 GZip 和 Base64 文本。

热更解包仍通过 SharpZipLib 读取 ZIP。历史方法名 `ExtractGZipFile` 继续接受密码并报告进度。每次调用返回一次完成结果，归档条目仅写到目标目录内。

## 自动验证

先执行 **GGFramework → Demo → Build Sample Bundles**，再执行 **Run Smoke Tests** 进入 Play Mode，
执行实际 API 操作并在结束后退出 Play Mode。结果写入 `unity_project/Logs/showcase-smoke-results.txt`。
失败时包含已通过项目和失败原因；单步异步等待有 15 秒超时，总体有 100 秒看门狗。
不要在尚未保存的活动播放会话中执行此命令。

Windows PowerShell 批处理示例（从仓库根执行）：

```powershell
$editor = 'C:\Program Files\Unity\Hub\Editor\6000.7.0f1\Editor\Unity.exe'
$project = Join-Path $PWD 'unity_project'
# 首次或修改资源后构建示例 Bundle。
Start-Process $editor -WindowStyle Hidden -Wait -ArgumentList @(
  '-batchmode', '-nographics', '-quit', '-projectPath', $project,
  '-executeMethod', 'GGFramework.Demo.Editor.ShowcaseTools.BuildSampleBundles',
  '-logFile', "$project/Logs/showcase-bundles.log"
)
# 冒烟测试由回调退出进程，不传 -quit。
Start-Process $editor -WindowStyle Hidden -Wait -ArgumentList @(
  '-batchmode', '-projectPath', $project,
  '-executeMethod', 'GGFramework.Demo.Editor.ShowcaseTools.RunSmokeTests',
  '-logFile', "$project/Logs/showcase-smoke.log"
)
# Core、Persistence 和 Demo 的 Edit Mode 测试。
Start-Process $editor -WindowStyle Hidden -Wait -ArgumentList @(
  '-batchmode', '-nographics', '-projectPath', $project,
  '-runTests', '-testPlatform', 'EditMode',
  '-testResults', "$project/Logs/core-tests.xml",
  '-logFile', "$project/Logs/core-tests.log"
)
# Audio 可选包的 Play Mode 测试。
Start-Process $editor -WindowStyle Hidden -Wait -ArgumentList @(
  '-batchmode', '-projectPath', $project,
  '-runTests', '-testPlatform', 'PlayMode',
  '-testResults', "$project/Logs/audio-tests.xml",
  '-logFile', "$project/Logs/audio-tests.log"
)
```

结果以 Unity 退出码、测试 XML 和冒烟报告为准。旧插件的编译警告不等同于测试失败。

菜单 **Build Windows Showcase** 会构建资源与开发版 Player，输出至 `unity_project/output/showcase/GGFrameworkDemo.exe`（不入库）。正常启动即可体验；自动验证可运行：

```powershell
# 截图需要可见窗口；仅验证逻辑可用 Hidden，但截图可能为黑帧。
Start-Process "$project/output/showcase/GGFrameworkDemo.exe" -WindowStyle Normal -Wait -ArgumentList @(
  '-screen-width', '1280', '-screen-height', '800', '-screen-fullscreen', '0',
  '--showcase-smoke', '--showcase-output', "$project/Logs/player-verification",
  '-logFile', "$project/Logs/showcase-player.log"
)
```

Player 自动测试会写入报告与主要页面截图，然后用 0（成功）或 1（失败）退出。无图形设备时跳过截图；隐藏窗口可能产生黑帧，视觉验收应使用可见窗口。

## 生命周期与重复播放回归

2026-11-20 在 Windows 11 / Unity 6000.3.13f1 实跑修复后版本：Core EditMode 66/66、Editor 冒烟 28/28、Windows x64 Mono Development Player 冒烟 27/27。新增生命周期回归每轮 35 项断言，关闭 Domain Reload 的两个完整播放周期及 Player 均通过，退出码均为 0。[逐轮报告、环境、时间与原始报告摘要](verification-2026-11-20/results.json)。

先构建 Sample Bundles，再执行 **GGFramework → Demo → Run Lifecycle Checks**。完整重复播放检查使用 **Run Lifecycle Checks Twice Without Domain Reload**：先导入检查三个修复 Prefab，再运行两个播放与退出周期，结束后恢复调用前的 Editor 播放设置。批处理以 `GGFramework.Demo.Editor.ShowcaseLifecycleTools.RunWithoutDomainReload` 为 executeMethod，启用图形设备，不传 `-nographics` 或 `-quit`。报告在 `Logs/showcase-lifecycle-cycle-1.txt`、`cycle-2.txt`（完整文件名同前缀）及 `showcase-lifecycle-results.txt`；Editor 真正返回 EditMode 后才退出进程。

开发版 Player 可传 `--showcase-lifecycle --showcase-output <绝对目录>`，回归结束写 `lifecycle-results.txt` 后以 0/1 退出。本次 Player 使用 `-batchmode -nographics`，只验收 API 与生命周期，没有截图或界面视觉结论。

回归检查事件退订、迟到任务结果隔离、池实例销毁、专属 TextAsset 计数与销毁、导入源资产保留、本地 Bundle 卸载、回环端口关闭，以及 UI 登记/页面栈清理和同会话重开；同时断言其他拥有者的 UI 登记仍存在。原始失败及修复后报告一并保留。修复仅作用于本仓库内置副本：独立 GGUI 的公共 RemoveUIBase 契约及其他 Loxodon 副本没有自动变化。

这不证明全工程无内存泄漏、共享资产多拥有者安全、所有在途请求竞态、NGUI/UGUI 视觉一致或生产热更新/渠道支付通过。更完整的项目验收仍须在目标设备和真实服务执行。

## 扩展入口

- `FrameworkShowcase.cs`：场景初始化和各模块操作；`FrameworkShowcase.GUI.cs`：导航、指引与状态呈现。
- `FrameworkShowcase.Bundles.cs`：Simulation / AssetBundle 两个后端。
- `FrameworkShowcase.ResourceBudget.cs`：Core 预览缓存、运行时纹理、受控请求准入和取消示例；退出时显式清理自己的资源。
- `ShowcaseServer.cs`：增加可复现的本机 HTTP 响应。
- `ShowcaseSDK.cs`：增加 SDK 故障注入；`ShowcaseSmoke.cs`：同步增加结果断言。
- `Editor/ShowcaseTools.cs`：打开场景、播放、构建示例资源、批处理验证。

热更版本库通过 UPM 固定到 GGResource 预览版。Demo 提供清单解析和临时版本库根目录。热更示例持有独立的 GGNetwork `FileDownloadClient`，退出时清理本次下载。Editor 与 Windows Player 的冒烟回归都验证 16 MiB 文件落盘、两种取消时机、原文件保留和重新打开下载实例。固定提交记录在 [Unity manifest](../unity_project/Packages/manifest.json)。
共享能力使用公开的 Core v0.4.0-preview.3 固定标签。GGUser 发布渠道与认证接口，Demo 维护模拟适配器、回环服务和操作界面。

## 自动化回归与 CI

从仓库根调用 `tools/ci/Invoke-UnityRegression.ps1` 即可顺序执行本地 Bundle、Core、Editor 冒烟、关闭 Domain Reload 两次退出、Player 构建与两类 Player 回归。它要求全新的输出目录，检查实际 Editor 版本、准确提交、进程退出码、新报告、逐项结果和退出/释放证据，拒绝跳过、空跑及陈旧报告。

[完整参数、Actions 触发、一次性 runner 启动、artifact 和边界](../tools/ci/README.md)统一维护；[本仓契约](../ci/unity-regression.json)定义必需阶段。GitHub 托管的 PR 契约校验不会代替真实 Unity 执行；没有一次性 runner 时实际 Unity job 会排队。合并前和合并后的新 SHA 分别需要完成真实回归。
