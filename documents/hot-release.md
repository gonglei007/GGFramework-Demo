# 在 Demo 验证分组热更和 Lua 补丁

[热更新交互架构图](https://gonglei007.github.io/GGFramework-Docs/architecture/hot-update-architecture.html) · [v1 切换到 v2](https://gonglei007.github.io/GGFramework-Docs/architecture/hot-update-architecture.html#upgrade) · [v3 校验失败](https://gonglei007.github.io/GGFramework-Docs/architecture/hot-update-architecture.html#digest) · [Lua 语法错误](https://gonglei007.github.io/GGFramework-Docs/architecture/hot-update-architecture.html#syntax)

## UPM 安装来源

[manifest](../unity_project/Packages/manifest.json) 通过 UPM 直接引用已发布的 Git 标签。[锁文件](../unity_project/Packages/packages-lock.json) 将两个新版包固定到同一份提交 [9c97061](https://github.com/gonglei007/GGFramework-GGResource/commit/9c9706162f67120bb43974de5874d8323a509e0d)。独立检出 Demo 后可直接用 Unity 6000.7.0f1 打开，首次解析需要 Git 和网络连接。无需同级框架仓库或手工导入附件。

| 包 | GitHub 预发布 | 用途 |
| --- | --- | --- |
| GGHotUpdate | [hotupdate-v0.1.0-preview.2](https://github.com/gonglei007/GGFramework-GGResource/releases/tag/hotupdate-v0.1.0-preview.2) | 准备、统一激活、离线恢复和整套回滚 |
| GGHotUpdate.Editor | [hotupdate-editor-v0.1.0-preview.2](https://github.com/gonglei007/GGFramework-GGResource/releases/tag/hotupdate-editor-v0.1.0-preview.2) | 版本集构建及发布端回滚 |
| GGLua | [lua-v0.1.0-preview.1](https://github.com/gonglei007/GGFramework-GGResource/releases/tag/lua-v0.1.0-preview.1) | 由 Demo 的 ToLua 插件提供解释器 |

## 跨分组验收

[构建脚本](../unity_project/Assets/FrameworkShowcase/Editor/BuildHotReleases.cs) 生成版本集。分组名沿用 `asset` 表示 Lua，`bundle` 表示真实 AssetBundle，`table` 表示配置。默认启动从回环 HTTP 服务安装 v1 后尝试 v2，向大厅交付同一版本的表值、资源文本和 Lua 计算结果。显式配置旧版外部 Bundle 入口时仍走原协议。

[场景脚本](../unity_project/Assets/FrameworkShowcase/HotUpdate/ReleaseExercise.Sets.cs) 在独立临时目录中检查整套切换。为便于重复演示，每次启动创建新目录。离线恢复测试会释放并重新创建管理器，复用同一磁盘目录。

| 场景 | 应读到的内容 |
| --- | --- |
| 初次安装和升级 | v1 读取 10、Bundle v1、Grant(7) 返回 7。三组准备完毕后同时切换到 20、Bundle v2、14 |
| 相同版本 | 校验通过后继续使用同一个运行时 |
| 表结构错误、Bundle 清单损坏、脚本损坏或语法错误 | 即便前两组准备成功，仍读取整套 v2 |
| 提交前取消 | 关闭候选 VM，保留旧运行时，离线重开仍为 v2 |
| 显式回滚 | 不请求服务器即可切回整套 v1，再切回 v2 |
| 同尺寸损坏 | 将 v2 配置的 20 改成 99，重开时校验失败，三组共同恢复到 v1 |

编辑器和 Windows Player 的冒烟报告需同时满足 [CI 合约](../ci/unity-regression.json) 中的 11 条 `Release set` 断言。Android APK 检查验证版本集和分组文件已打包。设备运行是单独步骤。

## 体验步骤

1. 用 Unity 6000.7.0f1 打开 `unity_project`。运行 **GGFramework → Demo → Build Sample Bundles**。除了真实 AssetBundle，这一步还会调用 GGHotUpdate.Editor，在 `Assets/StreamingAssets/ShowcaseBundles/Releases/` 构建 table、bundle、asset 各组内容、版本集、故障样本和一份旧清单。
2. 运行 **GGFramework → Demo → Modules → Play Feature Lobby**。在资源页点「验证热更切换与回退」。等 Bundle 验证结束后，查看表格、Lua 和旧格式验证结果。服务仅监听本机回环地址，安装在本次体验的临时目录。
3. 重跑菜单 **Run Smoke Tests**，或 **Build Windows Showcase** 后以 `--showcase-smoke --showcase-output <独立输出目录>` 启动开发版。按 `ci/unity-regression.json` 检查报告中的必需项。

| 场景 | 验收条件 |
| --- | --- |
| 客户端兼容 | 1.3.0 不匹配 1.2.*，无版本激活 |
| 旧接口 POST | 1.2.3 的 table 请求取得 v1，直接从 ZIP 安装并读取初始值 10 |
| 表格补齐 | v2 ZIP 被故意破坏，只下载一张变化的表，复用 shared.txt，读到 20 |
| Lua 初版 | 在独立 ToLua VM 中加载 Reward_HF.Grant，传入 7 返回 7 |
| Lua 换版 | 换成 v2 后同一调用返回 14，旧文件只保留于 v1 目录 |
| 重复运行 | 相同版本和内容保持原目录 |
| 主动拒绝与修复 | 损坏同尺寸的 shared.txt，拒绝下载后保留原选择，再次同意只补一个文件 |
| 校验失败 | v3 Lua 与 SHA-256 不匹配，继续使用 v2，调用返回 14 |
| Lua 编译失败 | 对独立候选脚本注入语法错误，旧 VM 实例保留，调用仍返回 14 |
| 重新加载 | 重新打开安装目录，确认 v2 无需下载，在新 VM 中调用返回 14 |
| 业务校验 | 宿主拒绝表结构，激活前退出，保留 v2 |
| 取消 | 选定版本前取消，表格仍为 v2 |
| 迁移 | 读取带前导斜线的旧两列 MD5 清单，本地登记 SHA-256 |

[Android 真机验证](android-regression.md) · [构建样例](../unity_project/Assets/FrameworkShowcase/Editor/BuildHotReleases.cs) · [执行更新](../unity_project/Assets/FrameworkShowcase/HotUpdate/ReleaseExercise.cs) · [旧版 LuaInject 适配器](../unity_project/Assets/ggsource/Scripts/Hotfix/LuaInject.cs) · [EditMode 专项](../unity_project/Assets/FrameworkShowcase/Tests/Editor/HotReleaseTests.cs)

## 2026-12-23 跨组本地验收

Unity 6000.7.0f1 在隔离目录中运行。两个测试副本的 Demo Git 树均为 `c8c46fe9145d87e436b512dc0fd3d301e8eff112`，构建时逐文件比对本地 UPM 包。版本集的四个失败样本用于演示，实际发布只选择通过验证的正常版本。

| 环境 | 结果 |
| --- | --- |
| 发布工具 | 用真实构建产物运行 `Tools/HotUpdate/verify_origin.py`。模拟 Bundle 上传中断后旧入口不变，续传只替换总入口，重复发布零写入，整体回滚通过 |
| CI 脚本 | 24 项测试通过，含缺少版本集入口和跨组回退证据的拒绝测试 |
| Unity 回归 | `Invoke-UnityRegression.ps1` 的 11 个阶段全部通过，EditMode 280/280，PlayMode 15/15，HotReleaseTests 19 项包含在 EditMode 中 |
| 编辑器与 Windows x64 | 冒烟分别通过 165 和 164 项，均含 11 条跨组检查。两端启动各通过 82 项，涵盖大厅 v2 数据交接和 v1 整套回退 |
| Android ARM64 IL2CPP | APK 签名、元数据、libtolua.so 和 84 个索引条目通过检查。另从 APK 内逐个核对 6 套清单及各组文件长度和 SHA-256。未执行真机测试 |

APK SHA-256 为 `57af701b89c6972cd0ea73df856b9858f933f67cf67dab962494f50758827321`。独立试跑时编辑器搜索索引初始化曾报错并触发冒烟超时。正式回归使用现有合约指定的图形模式、超时和断言，完整通过。验证仅使用本地回环服务，未发布至线上源站。

## 2026-12-22 首次本地压缩包验收

基于 Demo `31760b0`、GGResource `0050ea6` 的本地变更，对照 WJSanGuo2 客户端 `841920c59`。包版本均为 `0.1.0-preview.1`，[当时的本地打包脚本](https://github.com/gonglei007/GGFramework-Demo/blob/399c643141ff49fe3afc4f535ce57c6e4fbfeefb/tools/pack-hot-update.py) 后由 [manifest](../unity_project/Packages/manifest.json) 和 [锁文件](../unity_project/Packages/packages-lock.json) 解析。已逐份核对压缩包、Unity PackageCache 与资源仓库中的 C# 和程序集定义。

| 运行项 | 本机结果 |
| --- | --- |
| Build Sample Bundles、Build Windows Showcase | 成功 |
| EditMode | 267/267，含 HotReleaseTests 17/17 |
| Editor 冒烟 | 151 项通过，129 项必需检查齐全 |
| Windows x64 开发版冒烟 | 150 项通过，129 项必需检查齐全 |
| GGResource 的 Tools/HotUpdate/verify_origin.py | 真实构建产物上传、回读、中断、续传、重复执行、回滚及 Lua 文件验证通过 |

本次运行覆盖本地 HTTP 和 Windows 测试环境。原项目的业务补丁、线上渠道、移动设备、IL2CPP、公网 CDN 及发布凭据均未参与。编辑器首次初始化搜索索引时记录过 UnityEditor.Search.SearchDatabase 异常，冒烟运行仍正常结束，热更新检查均通过。
