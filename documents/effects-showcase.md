# 命中特效

在 Unity 打开体验大厅，进入 Play Mode 后点击 **渲染 / 特效**。Windows Player 提供相同入口。

1. 点 **播放命中特效**，观察橙色火花和青色粒子。首次播放经 Unity Resources 异步读取 Prefab，再由 GGResource Groups 持有缓存引用。
2. 点 **提前停止**，记录日志中的实例 ID。再次播放会复用已归还实例，加载次数保持为一次。也可等待播放时长结束，让实例自动归池。
3. 播放时点 **卸载特效场景**。体验大厅保持打开，独立预览场景消失，活动实例、空闲实例和 Prefab 租约都被清理。
4. 再次播放会创建新的预览场景并重新获取资源。首次加载尚未完成时也可以卸载，迟到的资源结果不会开始播放。

[GGRendering Effects 安装与 API](https://github.com/gonglei007/GGFramework-GGRendering/blob/v0.1.0-preview.2/Effects/README.md)

Demo 通过 Git 固定 [Effects v0.1.0-preview.2](https://github.com/gonglei007/GGFramework-GGRendering/releases/tag/v0.1.0-preview.2)。Effects 复用 Core 泛型对象池，Demo 使用 GGResource Groups 当前固定版本的 `Listen(..., retain: true)` 提供 Prefab 租约。粒子 Prefab、预览相机和操作记录由 Demo 提供。

Editor 菜单 **GGFramework → Demo → Run Smoke Tests** 和 Windows Player 的 `--showcase-smoke` 共用同一组断言，覆盖异步加载、粒子发射、提前停止、重复播放、过期自动回收、真正的 Unity 场景卸载和加载中的卸载。运行前按 [体验指南](showcase-guide.md) 生成已有的冒烟测试 Bundle。

冲击波、方向火花、摄像机动效和全屏覆盖的操作见 [2D、摄像机与全屏特效](visual-effects-showcase.md)。
