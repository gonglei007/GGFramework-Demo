# 新版 GGUI 体验

1. 打开 `unity_project`，运行体验大厅场景 `Assets/FrameworkShowcase/Scenes/FrameworkShowcase.unity`。
2. 在「开始体验」点击「新版 GGUI · UGUI 体验」。也可以直接打开同目录下的 `UguiDemo.unity`。
3. 打开页面所属窗口，再切到详情页。返回首页后试用模态框、加载进度和等待提示。
4. 点击右上角的 **Back to showcase** 回到大厅。

示例固定使用 [GGFramework-GGUI a26b8e6](https://github.com/gonglei007/GGFramework-GGUI/commit/a26b8e63f01710ac43f424b040204269bd4d14a3)。
运行所需的 GGUI 源码随 Demo 一起检出。旧大厅的 UI 导航示例仍使用原有 API。
新版场景通过命名空间区分两套 UI 类。导入脚本为新版源码分配独立 Unity GUID，
并给上游示例补上命名空间。场景和示例脚本共用上游序列化引用。

维护者可使用 `tools/sync-ggui-showcase.ps1 -SourceRepository <GGUI检出路径>` 复现当前快照。
更新时先调整脚本中的固定提交，再运行 `GGFramework.Demo.Tests.UguiShowcaseTests`。
该测试进入 Play Mode 并检查页面归属、对话框、Canvas 排序、加载进度与等待流程。
