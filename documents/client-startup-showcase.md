# 客户端启动体验

使用 Unity **6000.7.0f1** 打开 `unity_project`。先运行 **GGFramework → Demo → Build Sample Bundles**，再运行 **GGFramework → Demo → Play Client Startup**。Unity 也可直接打开 `Assets/FrameworkShowcase/Scenes/ClientStartup.unity`。

| 操作 | 预期结果 |
| --- | --- |
| **Start normally** | 通过回环 HTTP 下载、校验并激活 v2，读取真实 AssetBundle 数据后进入原体验大厅。 |
| **Reject corrupt update** | 先安装 v1，拒绝与发布摘要不符的 v3，读回仍可用的 v1 并进入大厅。 |
| **Hold a callback → Cancel → Retry from start → Deliver the old callback** | 旧回调显示为已丢弃，重试仍停在当前阶段。点 **Continue the current attempt** 后，新尝试独立完成并进入大厅。 |

Windows x64 Player 通过 **Build Windows Showcase** 构建。在 Windows 终端运行 `GGFrameworkDemo.exe --startup` 打开独立启动场景。默认启动入口继续打开原大厅。

Demo 固定使用 [ClientStartup `v0.1.0-preview.1`](https://github.com/gonglei007/GGFramework-GGClient/releases/tag/v0.1.0-preview.1)。包运行阶段并隔离旧尝试，Demo 提供回环服务、热更适配和大厅跳转。每次尝试使用独立的临时版本目录。

## Demo 如何接线

| 阶段 | Demo 中的实现 |
| --- | --- |
| 检查本地数据 | `loopback` 环境检查本地示例资源。`http` 环境使用配置的更新服务。 |
| 检查更新并加载数据 | GGNetwork Transport 下载清单与 Bundle，GGResource 校验并选定版本，再加载真实 Bundle 数据。启用回退时，更新下载或完整性校验失败后读取本次已安装的 v1。 |
| 初始化大厅数据 | 阶段确认已取得可用版本。启动成功且结果仍属于当前请求时，示例加载 `lobbyScene`。 |

重试创建新的尝试。旧回调在发布加载结果前检查 `StartupContext.IsCurrent`，失去归属的回调会被丢弃。[Demo 启动适配器](../unity_project/Assets/FrameworkShowcase/StartupShowcase.cs) · [GGClient 启动流程](https://github.com/gonglei007/GGFramework-GGClient)

## Windows Player 实拍

选择损坏更新后，启动面板显示 `Entering lobby with v1`，三个阶段均已完成。取消并重试后再交付旧回调，面板显示 `Late result discarded`，新尝试仍停在更新阶段。

![更新失败后使用 v1，三个阶段已完成](images/showcase-startup-fallback-v1.png)

![迟到的旧回调已丢弃，新尝试仍在等待](images/showcase-startup-stale-callback.png)

## 配置启动体验

编辑 [StartupSettings.json](../unity_project/Assets/FrameworkShowcase/Resources/FrameworkShowcase/StartupSettings.json)，重新进入启动场景即可体验修改。Windows Player 在构建时打包这份配置。

| 字段 | 用途 |
| --- | --- |
| `environment` | 默认 `loopback`，由 Demo 启动本地 HTTP 服务。`http` 使用 `updateBaseUrl` 指定的 HTTP(S) 根路径，服务需提供与 Demo 一致的 `hot-update/{version}/{file}` 路由和示例资源。 |
| `lobbyScene` | 启动成功后加载的场景。填写构建场景列表中的完整 Unity 资产路径。 |
| `updateTimeoutSeconds` | 安装基线、下载更新和读取资源共用的超时预算，范围 1–300 秒。 |
| `maxDownloadRetries` | 每个文件首次下载后允许的重试次数，范围 0–5，受整体超时预算限制。 |
| `allowFallback` | 更新下载或完整性校验失败时，允许读取本次启动已安装的 v1。设为 `false` 后，损坏更新示例会停在启动页并显示失败。 |

启动阶段仍由 `StartupFlow` 编排。回退要求先成功安装 v1，因此该示例需要能访问更新服务以取得基线。配置错误会在启动页显示。自定义 Player 构建是否允许明文 HTTP 由 Unity 的 Player Settings 决定，远程服务可使用 HTTPS。

自动验证使用随仓库提供的配置。运行菜单 **Run Startup Smoke Tests**，或执行 `GGFrameworkDemo.exe --showcase-startup --showcase-output <目录>`。两端都检查真实 v2 激活、v3 校验失败后读取 v1、加载大厅以及取消后旧回调不能推进重试。[验收记录](showcase-verification.md#clientstartup-接入的远端-unity-regression)
