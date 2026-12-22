# 在 Demo 验证分组热更和 Lua 补丁

[热更新交互架构图](https://gonglei007.github.io/GGFramework-Docs/architecture/hot-update-architecture.html) · [v1 切换到 v2](https://gonglei007.github.io/GGFramework-Docs/architecture/hot-update-architecture.html#upgrade) · [v3 校验失败](https://gonglei007.github.io/GGFramework-Docs/architecture/hot-update-architecture.html#digest) · [Lua 语法错误](https://gonglei007.github.io/GGFramework-Docs/architecture/hot-update-architecture.html#syntax)

## UPM 安装来源

Demo 的 [manifest](../unity_project/Packages/manifest.json) 直接引用 GGResource 仓库中的三个 Git 标签。[锁文件](../unity_project/Packages/packages-lock.json) 将三者固定到同一份 [源码](https://github.com/gonglei007/GGFramework-GGResource/commit/d97ea7c9b07ff9c4986b860cd9be0573340a65f5)。独立检出后首次启动需要 Git 和网络访问。无需下载 Release 附件。

| 包 | 子目录 | GitHub 预发布 |
| --- | --- | --- |
| GGHotUpdate | `/HotUpdate` | [hotupdate-v0.1.0-preview.1](https://github.com/gonglei007/GGFramework-GGResource/releases/tag/hotupdate-v0.1.0-preview.1) |
| GGLua | `/Lua` | [lua-v0.1.0-preview.1](https://github.com/gonglei007/GGFramework-GGResource/releases/tag/lua-v0.1.0-preview.1) |
| GGHotUpdate.Editor | `/HotUpdate.Editor` | [hotupdate-editor-v0.1.0-preview.1](https://github.com/gonglei007/GGFramework-GGResource/releases/tag/hotupdate-editor-v0.1.0-preview.1) |

GGHotUpdate 依赖宿主已固定的 GGNetwork Transport 和 GGResource Versioning。GGHotUpdate.Editor 依赖 GGHotUpdate。GGLua 的解释器由 Demo 的 ToLua 插件提供。恢复旧版时同时还原 Demo 399c643 的 manifest、锁文件及 Previews 目录。

## 体验步骤

1. 用 Unity 6000.7.0f1 打开 `unity_project`。运行 **GGFramework → Demo → Build Sample Bundles**。除了真实 AssetBundle，这一步还会调用 GGHotUpdate.Editor，在 `Assets/StreamingAssets/ShowcaseBundles/Releases/` 构建 table、asset 三版数据和一份旧清单。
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
