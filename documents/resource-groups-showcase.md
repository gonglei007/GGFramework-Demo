# 新版 GGResource 双组隔离

1. 在 Unity 运行 **GGFramework / Demo / Build Sample Bundles**，再打开体验大厅。使用 **Build Windows Showcase** 构建 Player 时会一起生成示例包。
2. 打开「资源管理」，滚动至「新版 GGResource · 双组隔离」，点击「并行加载两组」。大厅发出两个请求，房间发出一个请求，两组各自显示进度和共享持有数，加载完成后各为 1。两组的共享条目指向同一个 Unity 对象。
3. 点击「释放大厅」。大厅缓存和专属对象被清理，房间仍能读取共享对象的文本。
4. 点击「释放房间」。共享对象在最后一组释放后销毁。可再次点击「并行加载两组」复现流程。

## 借用与持有

[Groups preview.2](https://github.com/gonglei007/GGFramework-GGResource/releases/tag/groups-v0.1.0-preview.2) 已在 [manifest](../unity_project/Packages/manifest.json) 固定到 `groups-v0.1.0-preview.2`，[Unity 锁文件](../unity_project/Packages/packages-lock.json) 解析为 [`0050ea6`](https://github.com/gonglei007/GGFramework-GGResource/commit/0050ea65f884653c3aaff5157ebef7075a422f11)。[Native AssetBundles](https://github.com/gonglei007/GGFramework-GGResource/tree/nativebundles-v0.1.0-preview.1/GGResource/Packages/com.gonglei.ggframework.ggresource.nativebundles) 仍负责读取主包与依赖，热更示例沿用原来的版本回退逻辑。

| 入口 | 什么时候持有 | 什么时候归还 |
| --- | --- | --- |
| [本地缓存](../unity_project/Assets/FrameworkShowcase/ResourceGroups/FrameworkShowcase.LocalResources.cs) | 首次读取成功后或缓存命中时，每次获取一个独立句柄。GUI 用 `FindAsset` 借用文本，`Find` 保留条目计数。 | 每次弹出一个句柄，引用数按 1 → 2 → 1 → 0 变化。缺失请求不消耗原持有。退出时归还所有剩余句柄。 |
| [大厅与房间](../unity_project/Assets/FrameworkShowcase/ResourceGroups/FrameworkShowcase.ResourceGroups.cs) | 导入对象由 Bundle 持有。先借用并核对两个条目，再为运行时共享副本各取一个句柄，大厅另持有专属副本。 | 先归还对应句柄，再清组。释放大厅后房间仍可读，房间退出后才销毁共享副本并卸载两个 Bundle。 |
| [商店](config-shop.md) | 获得并发名额后才订阅，等待时不持有对象。缺图只取消该项，错误表保留原句柄。 | 换表、取消或关页先使批次失效，取消等待或归还持有，再清组。迟到结果不能写回。 |
| [特效](effects-showcase.md) | 读取前订阅，成功后把句柄交给 Prefab 租约。同一特效的多个实例共享这一份持有。 | 加载失败或提前卸场时撤销等待，已交付的租约随播放器清理。 |

`AcquireAsset` 只负责订阅与持有。缓存命中可以在函数返回前同步交付，所以 `HoldCached` 只用于已发布的对象，意外未命中时立即撤销等待。异步消费者要在启动读取之前保存好句柄。取消一个句柄不影响其他等待者，也不会停止底层 I/O。组退出后不要再借用旧对象。

## 谁负责归还句柄

在[四类资源作用域](client-startup-showcase.md#四类资源作用域)中，Demo 把每份 Groups 句柄登记到 GGClient 对应的 `ClientScope`。离开 GGUI 页面、取消候选场景或切换账号时，所属作用域归还自己的句柄。其他持有者继续使用同一对象。这里的作用域决定何时释放，双组示例中的分组决定缓存和请求如何隔离。

## 验证与回退

- [I1 验收记录](showcase-verification.md#i1-06-资源生命周期验收)对照包级和集成测试。复测时，同名页面需先交付新请求，再交付旧请求。检查同名资源替换时，保留旧场景的最后一份句柄，切场成功后跨帧检查旧对象只销毁一次且新对象可用。
- Editor 和 Windows Player 的 [冒烟用例](../unity_project/Assets/FrameworkShowcase/ShowcaseSmoke.cs) 同时验证四个入口，以及 `Listen`、`Retain`、`Release` 与新句柄混用时的引用保护。旧接口仍支持需要条目元数据的使用场景。
- 构建示例包后，可在 Unity Test Runner 中运行 `GGFramework.Demo.Tests.UguiShowcaseTests.ResourceGroupsLoadInParallelAndKeepSharedAssetUntilLastRelease`，连续验证两轮。包级测试由 manifest 的 `testables` 启用。
- 回退到 [Demo 1e2bd5d](https://github.com/gonglei007/GGFramework-Demo/tree/1e2bd5db7ec4d8ec441646ac5b40fa1c0960bc1c) 时，成组恢复消费代码、测试、CI 清单、manifest 和锁。旧提交 `747d8a0` 不提供 `FindAsset` 和 `AcquireAsset`。
