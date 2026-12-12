# 客户端启动体验

使用 Unity **6000.7.0f1** 打开 `unity_project`。先运行 **GGFramework → Demo → Build Sample Bundles**，再运行 **GGFramework → Demo → Play Client Startup**。Unity 也可直接打开 `Assets/FrameworkShowcase/Scenes/ClientStartup.unity`。

| 操作 | 预期结果 |
| --- | --- |
| **Start normally** | 通过回环 HTTP 下载、校验并激活 v2，读取真实 AssetBundle 数据后进入原体验大厅。 |
| **Reject corrupt update** | 先安装 v1，拒绝与发布摘要不符的 v3，读回仍可用的 v1 并进入大厅。 |
| **Hold a callback → Cancel → Retry from start → Deliver the old callback** | 旧回调显示为已丢弃，重试仍停在当前阶段。点 **Continue the current attempt** 后，新尝试独立完成并进入大厅。 |

Windows x64 Player 通过 **Build Windows Showcase** 构建。在 Windows 终端运行 `GGFrameworkDemo.exe --startup` 打开独立启动场景。默认启动入口继续打开原大厅。

Demo 固定使用 [ClientStartup `v0.1.0-preview.1`](https://github.com/gonglei007/GGFramework-GGClient/releases/tag/v0.1.0-preview.1)。包运行阶段并隔离旧尝试，Demo 提供回环服务、热更适配和大厅跳转。每次尝试使用独立的临时版本目录。

自动验证可运行菜单 **Run Startup Smoke Tests**，或执行 `GGFrameworkDemo.exe --showcase-startup --showcase-output <目录>`。两端都检查真实 v2 激活、v3 校验失败后读取 v1、加载大厅以及取消后旧回调不能推进重试。
