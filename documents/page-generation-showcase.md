# 切页与代次令牌

1. 在 Unity 打开体验大厅，进入「UI 导航」。
2. 点击「启动加载并切页」。当前页启动加载，随后切到另一页并加载它自己的资料。
3. 新页先显示自己的文本。旧页结果随后交付，「已忽略旧回调」加一，文本保持为新页内容。
4. 再点击一次，反向返回原页并验证同样的结果。

示例使用真实的 `Resources.LoadAsync<TextAsset>`。为让竞态可复现，Demo 固定在新页应用结果后才交付旧页结果，磁盘速度不会影响演示顺序。切页推进 Core 的 `GenerationScope`，提交结果前在主线程检查代次令牌。旧请求允许完成，它的结果会被丢弃。

Demo 固定引用 [Core v0.4.0-preview.3](https://github.com/gonglei007/GGFramework-Core/tree/v0.4.0-preview.3)。可在 Unity Test Runner 运行 `PageGenerationDropsLateLoadsAfterSwitchingInBothDirections`，验证主页到背包和背包到主页都只应用新页结果。
