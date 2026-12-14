# GGFramework-Demo

[![GGFramework · Unity 模块化游戏框架](documents/images/ggframework-cover.webp)](#快速开始)

[客户端启动体验](documents/client-startup-showcase.md) 展示 GGClient 如何编排启动、热更回退和旧回调隔离，并说明如何配置更新服务、重试策略和目标大厅。

启动资源交接示例使用 GitHub 上的 ClientStartup `0.1.0-preview.2` 开发提交。Unity 会按 manifest 和锁文件自动安装，不需要同级 GGClient 仓库。[启动资源交接](documents/client-startup-showcase.md)

**运行期体验** 在大厅选择 **开始体验 → GGClient · 运行、切场与恢复**。ClientRuntime、ClientFlow 和 ClientRecovery 分别固定到各自的 [`0.1.0-preview.1` 发布标签](documents/client-startup-showcase.md#运行期包版本)。可体验模块挂起、切场失败回退、503 恢复、切换账号和重启隔离。[操作与预期](documents/client-startup-showcase.md#运行切场与恢复)

联机和离线从同一个启动场景选择。Demo 的联机适配包固定到 GitHub 提交，单独克隆 Demo 即可体验。[联机与离线启动](documents/client-startup-showcase.md)

GGFramework 的 Unity 集成演示与开发者体验大厅，覆盖 Core 基础能力、资源与热更、HTTP／WebSocket／HttpDNS、UI 导航、渠道 SDK 与游戏服认证、Lua、音频和存档。

[![Unity 6000.7.0f1](https://img.shields.io/badge/Unity-6000.7.0f1-222222?logo=unity)](https://github.com/gonglei007/GGFramework-Demo/blob/main/unity_project/ProjectSettings/ProjectVersion.txt) [![Core dependency v0.4.0-preview.3](https://img.shields.io/badge/Core_dependency-v0.4.0--preview.3-2563eb)](https://github.com/gonglei007/GGFramework-Core/tree/v0.4.0-preview.3) [![Branch main](https://img.shields.io/badge/Branch-main-64748b)](https://github.com/gonglei007/GGFramework-Demo/tree/main)

## 项目导航

**Demo 体验** · [架构文档](https://github.com/gonglei007/GGFramework-Docs) · [Core](https://github.com/gonglei007/GGFramework-Core) · [GGResource](https://github.com/gonglei007/GGFramework-GGResource) · [GGNetwork](https://github.com/gonglei007/GGFramework-GGNetwork) · [GGUI](https://github.com/gonglei007/GGFramework-GGUI) · [GGUser](https://github.com/gonglei007/GGFramework-GGUser)

> **体验入口**：使用 Unity 菜单 **GGFramework → Demo → Play Showcase**，在 ClientStartup 选择离线或联机，再进入功能大厅。[功能截图](#功能截图) · [操作指南](https://github.com/gonglei007/GGFramework-Demo/blob/main/documents/showcase-guide.md) · [验收记录](documents/showcase-verification.md)。

## 模块关系

Demo 通过公开 GitHub UPM 依赖固定使用 **Core v0.4.0-preview.3**。大厅的固定版本体验包括 [Core 切页代次令牌](documents/page-generation-showcase.md)、[GGUI 页面与对话框](documents/ugui-showcase.md)、[GGResource 双组隔离](documents/resource-groups-showcase.md)、[GGNetwork WebSocket 长连接](documents/websocket-showcase.md) 和 [GGUser 游戏服认证](documents/game-server-auth-showcase.md)。

[音频 / 存档](documents/optional-core-showcase.md)使用 Core 的 Audio 和 Persistence 可选包，固定到同一 GitHub 提交 `10dcb4e`。可体验音效声部复用、音乐暂停续播、旧存档写入被拒绝以及备份保留。

[渲染 / 特效](documents/effects-showcase.md) 使用 GGRendering Effects 预览包和 GGResource Groups，体验命中粒子的异步加载、播放、提前停止、对象池复用和场景卸载。

「HTTP 请求」页和游戏服认证通过 UPM 使用 GGNetwork Transport `0.1.0-preview.5`。认证页还固定引用 GGUser 的会话和 GGNetwork 适配包 `0.1.0-preview.1`。[HTTP 操作说明](documents/showcase-guide.md#http-与-sdk-的边界) · [游戏服认证体验](documents/game-server-auth-showcase.md)

大厅模拟渠道使用 GGUser Channel SDK Lifecycle `0.1.0-preview.1`。可体验登录失败重试、三种本地支付结果和登出后重开。[渠道 SDK 体验](documents/showcase-guide.md#http-与-sdk-的边界)

本地 Resources 单资源缓存与双组隔离通过 UPM 使用 GGResource Groups `0.1.0-preview.1`。双组和热更示例均使用 Native AssetBundles `0.1.0-preview.1`。[资源分组与释放](documents/resource-groups-showcase.md)

WebSocket 长连接通过 UPM 使用 GGNetwork WebSocket `0.1.0-preview.1`。Demo 负责重连和界面状态，通过本地服务体验握手、回显、推送和断线恢复。 [长连接体验指南](documents/websocket-showcase.md)

[HttpDNS 回环体验](documents/showcase-guide.md#httpdns-回环体验)使用 GGNetwork HttpDNS `0.1.0-preview.2`。通过本地服务观察首查、缓存命中、TTL 到期刷新和解析失败后的原域名回退。

完整依赖图、工程锁定版本和源码副本边界由[架构文档中心](https://github.com/gonglei007/GGFramework-Docs#模块关系)统一维护。 [框架迭代计划与当前任务](https://github.com/gonglei007/GGFramework-Docs/blob/main/roadmap/project-milestone-backlog.md)

## 快速开始

![Windows Player 的开发者体验大厅，左侧为功能入口，右侧为操作说明，下方为操作记录](documents/images/showcase-current.jpg)

从左侧选择功能页。右侧显示操作说明和当前状态，下方的「操作记录」显示实际回调和结果。

1. 安装 Git 并单独克隆本仓库：`git clone https://github.com/gonglei007/GGFramework-Demo.git`。
2. 用 **Unity 6000.7.0f1** 打开 `unity_project`，等待导入完成。
3. 选择菜单 **GGFramework → Demo → Play Showcase**。菜单首次进入时会生成示例 Bundle。也可先执行 **Build Sample Bundles**，再打开 `Assets/FrameworkShowcase/Scenes/ClientStartup.unity` 后播放。选择离线或联机进入同一大厅。
4. 从侧栏选择功能页，按右侧操作指引运行示例，在「操作记录」中查看实际回调。
5. 资源页的真实 AssetBundle 示例先执行 **Build Sample Bundles**。之后可用 **Run Smoke Tests** 验证主要流程。
6. 打开 **资源预算 / 队列**，体验 Core 预览版的 LRU / 范围保护、请求去重 / FIFO / 取消回调隔离；[逐步操作指南](documents/resource-budget-guide.md)列出预期计数和释放结果。
7. 在资源页点击 **验证热更切换与回退**。Demo 通过回环 HTTP 下载真实 Bundle，激活 v1 和 v2，拒绝校验失败的 v3，再模拟 v2 文件缺失并从 v1 重新读取 Bundle。

通过 **Build Windows Showcase** 构建后，直接运行 `GGFrameworkDemo.exe` 可打开同一启动场景。体验使用本机 HTTP 服务和模拟支付。

单独调试时可从 **GGFramework → Demo → Modules** 打开 **Play Feature Lobby** 或 **Play UGUI Sample**。Windows Player 分别支持 `--showcase-lobby` 和 `--ugui`。[启动体验与实拍](documents/client-startup-showcase.md)

热更示例通过 UPM 使用 **GGResource Bundle Version Store 0.1.0-preview.1**。文件下载通过 GGNetwork Transport 的 `FileDownloadClient` 直接落盘，热更示例独立管理自己的下载任务。示例构建会生成完整清单及发布端 SHA-256。Editor 和 Windows Player 的冒烟回归使用独立临时版本库，验证 v1 安装、v2 激活、v3 校验失败和 v2 缺失后的 v1 回退。 [版本库说明](https://github.com/gonglei007/GGFramework-GGResource/tree/versioning-v0.1.0-preview.1/GGResource/Packages/com.gonglei.ggframework.ggresource.versioning) · [下载 API](https://github.com/gonglei007/GGFramework-GGNetwork/blob/transport-v0.1.0-preview.5/Transport/README.md#streaming-file-downloads)

完整操作步骤、API 对照、测试命令和接入边界见 [开发者体验指南](documents/showcase-guide.md)。

## 功能截图

更多 Windows Player 实拍见[热更回退](documents/showcase-guide.md#windows-player-实拍热更回退)、[认证重登](documents/game-server-auth-showcase.md#windows-player-实拍刷新被拒与重登)和[存档冲突](documents/optional-core-showcase.md#persistence)。

以下画面截自 Unity Windows Player，状态和操作记录来自实际运行。

### 资源预算与范围保护

加载 A、B 后执行 **Trim 到预算**。预算为 24 KB，两张纹理的声明总权重为 32 KB。它们仍在保护范围内，所以两项都被保留。 [资源预算与队列指南](documents/resource-budget-guide.md)

![资源预算页面显示 A、B 两张受保护的纹理，总权重 32 KB，Trim 后移除 0 项](documents/images/showcase-resource-budget.jpg)

### WebSocket 断线重连

模拟服务端断线后，界面显示已自动连接到会话 #2。再次发送消息，回显区收到相同内容。 [WebSocket 体验指南](documents/websocket-showcase.md)

![WebSocket 页面在会话 #2 收到回显，操作记录显示此前断线并自动重连](documents/images/showcase-websocket-reconnect.jpg)

### 切页与代次令牌

从主页启动异步加载并切到背包。背包先显示自己的资料，随后到达的主页回调被忽略，计数显示「已应用 1 次，已忽略旧回调 1 次」。 [切页代次令牌指南](documents/page-generation-showcase.md)

![背包页显示自己的加载资料，日志记录旧主页回调已被忽略](documents/images/showcase-page-generation.jpg)

也可以查看[音频声部复用与音乐暂停截图](documents/optional-core-showcase.md#audio)。

更多 Windows Player 实拍见[热更回退](documents/showcase-guide.md#windows-player-实拍热更回退)、[认证失败与重登](documents/game-server-auth-showcase.md#windows-player-实拍刷新被拒与重登)和[存档冲突](documents/optional-core-showcase.md#persistence)。 这批截图用 Unity 6000.3.13f1 的 Windows x64 Player 实拍，运行基线为 [`7fd311a`](https://github.com/gonglei007/GGFramework-Demo/commit/7fd311a7c925e8ee61a37e5a604a5549cc4395e3)。

## 2026-11-22 预览版升级验证

2026-11-22 使用 Core **v0.4.0-preview.1**（`4092c62`）的独立克隆曾通过七阶段回归。该记录对应当时的版本。 [验证记录与来源](documents/verification-2026-11-22/README.md) · [缓存与队列实际画面](documents/resource-budget-guide.md#windows-player-实际画面)

## 2026-11-20 实跑回归

Windows 11 / Unity 6000.3.13f1：Core 66/66、Editor 冒烟 28/28、Windows x64 Mono Player 冒烟 27/27；新增生命周期每轮 35 项，关闭 Domain Reload 连续两轮及 Player 均通过。[运行证据](documents/verification-2026-11-20/results.json) · [复现入口与未覆盖项](documents/showcase-guide.md#生命周期与重复播放回归)。本次修复大厅 UI 归属清理、内置 Loxodon 重复播放标记及三个旧 NGUI Prefab 的脚本引用。

## 环境

- 适用 Unity 版本：**Unity 6000.7.0f1**
- 框架依赖：经 UPM 引用公开 GitHub 仓库中的 GGFramework.Core，`unity_project/Packages/manifest.json` 固定到 **v0.4.0-preview.3** 标签：

  ```json
  "com.gonglei.ggframework.core": "https://github.com/gonglei007/GGFramework-Core.git#v0.4.0-preview.3"
  ```

  Git 需位于 PATH 中；首次导入需要访问 GitHub 和 Unity 包服务。Unity Package Manager 自动下载固定版本的 Core，`packages-lock.json` 记录实际解析的提交，无需本地 Core 路径。

  Core 的 Runtime 程序集 `autoReferenced: true`，`Assembly-CSharp` 中的脚本（如各 `*System` 单例）可直接解析 `Singleton<T>` 等类型，工程内不再保留本地副本。

## 工程组成（`unity_project/Assets/ggsource/`）

- **`LuaFramework/`** —— 位于 ToLua 之上的 Lua 框架层：`Common` / `ConstDefine` / `Controller` / `Framework` / `Manager` / `Network` / `ObjectPool` / `Utility` / `View` 及入口 `Main.cs`。
- **`Scripts/`** —— C# 运行时与系统层，按职责分目录：
  - `Systems/`：各功能单例系统（`ResourceSystem` / `NetworkSystem` / `UISystem` / `UserSystem` / `DownloadSystem` / `GameSystem` / `LuaSystem` / `SoundSystem` / `PackageSystem` / `ExtractSystem` 等），均继承自 Core 的 `Singleton<T>`。
  - `UI/`、`User/`（SDK 接入）、`Network/`、`Resource/`、`Platform/`、`Hotfix/`、`Utils/`、`VFX/`、`Animation/`、`Editor/` 等。

旧 `HttpNetworkSystem` 和 `DownloadSystem` 通过 GGNetwork Transport 发请求。C# 和 Lua 继续使用原入口；
请求句柄提供状态、响应读取与取消。[旧接口与句柄类型](documents/showcase-guide.md#http-与-sdk-的边界)

## 关于「副本对齐」（ADR-0003）

旧 `GameDebugger` 继续服务启动 Prefab 和 ToLua。旧 `ZipUtil` 保留 C# 和 Lua 方法名，网络文本编解码使用 Core 的 `GZipText`，带密码和进度回调的 ZIP 归档读取由 Demo 的 SharpZipLib 适配负责。

`GameDebugger` 由旧 Prefab 挂载，FPS 计数器和全局日志由宿主自行配置。[旧日志与 ZIP 入口](documents/showcase-guide.md#旧日志与-zip-入口)

## 自动化 Unity 回归与 CI

共享执行器与一次性 runner 启动说明见 [tools/ci/README.md](tools/ci/README.md)，本仓契约为 [ci/unity-regression.json](ci/unity-regression.json)。分支 push 自动创建真实 Unity 回归 job；使用已激活的 Windows Unity 6000.7.0f1 一次性 runner，每轮结束后注销，不安装常驻服务。PR 的 GitHub 托管契约检查与真实 Unity 结果分别显示，未启动 runner 时不能算作 Unity 通过。

Demo CI 的门槛为至少 156 项 Edit Mode 测试和 15 项 Audio Play Mode 测试。Editor 和 Windows Mono Player 冒烟覆盖热更、资源预算、WebSocket、HttpDNS、音频暂停续播和存档冲突。生命周期回归在关闭 Domain Reload 的 Editor 中连续退出两次，并在 Player 中验证清理。artifact 提供准确 SHA、逐项结果和报告摘要；完整授权日志不公开上传。其他模块按固定 Demo SHA 复用脚本，并保持各自运行时依赖。
