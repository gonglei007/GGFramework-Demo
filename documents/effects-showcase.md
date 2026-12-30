# 命中特效

从晴空港底栏进入 **渲染特效**，点击靶心播放命中火花。选择 **2D 冲击波** 后再次点击靶心可重播，查看下方的资源读取、播放中和可复用数量。镜头震动与推近仅影响靶场相机，闪光、暗角和淡入淡出会覆盖整个窗口。

![星辉试射场播放冲击波](images/skyport/range.png)

[试射场](../unity_project/Assets/FrameworkShowcase/FrameworkShowcase.Range.cs) 按需创建特效场景。切换 **开发者工具** 与 **体验视图** 可保留当前预览。离开模块时释放由试射场创建的场景。若场景由外部调用提前创建，沿用原调用方的清理方式。

## 查看实例复用与资源释放

点击 **开发者工具**，或从 **全部模块 → 渲染 / 特效** 进入。Windows Player 提供相同入口。

1. 点 **命中火花**，观察橙色火花和青色粒子。首次播放经 Unity Resources 异步读取 Prefab，再由 GGResource Groups 持有缓存引用。
2. 点 **提前停止**，记录日志中的实例 ID。再次播放会复用已归还实例，加载次数保持为一次。也可等待播放时长结束，让实例自动归池。
3. 播放时点 **卸载特效场景**。体验大厅保持打开，独立预览场景消失，活动实例、空闲实例和 Prefab 租约都被清理。
4. 再次播放会创建新的预览场景并重新获取资源。首次加载尚未完成时也可以卸载，迟到的资源结果不会开始播放。

[GGRendering Effects 安装与 API](https://github.com/gonglei007/GGFramework-GGRendering/blob/1d0365a98800b71782f2237b720e64a0d61dd93b/Effects/README.md)

Demo 通过 Git 固定到 [Effects 清理修复 `1d0365a`](https://github.com/gonglei007/GGFramework-GGRendering/commit/1d0365a98800b71782f2237b720e64a0d61dd93b)。该提交包含 [Effects v0.1.0-preview.2](https://github.com/gonglei007/GGFramework-GGRendering/releases/tag/v0.1.0-preview.2) 发布后的异常处理更新。Effects 复用 Core 泛型对象池，Demo 使用 [Groups preview.2](resource-groups-showcase.md) 的 `AcquireAsset` 取得 Prefab 句柄并交给 `EffectPrefabLease`。同一键的并发播放与复用共享一份持有，停止某个实例不会提前释放 Prefab。失败或取消时归还等待句柄，重试会重置该键的请求列表。粒子 Prefab、预览相机和操作记录由 Demo 提供。

预览场景关闭时，未完成的加载会取消，预览材质和纹理各自清理。播放器会尝试释放全部 Prefab 租约，某个释放器抛错也会继续处理其他池。场景卸载完成后，资源组与取消令牌源分别释放。可用[大厅退出故障用例](client-startup-showcase.md#大厅退出时的异常处理)验证启动交接资源抛错后预览场景仍会关闭。

Editor 菜单 **GGFramework → Demo → Run Smoke Tests** 和 Windows Player 的 `--showcase-smoke` 共用同一组断言，覆盖异步加载、粒子发射、提前停止、重复播放、过期自动回收、真正的 Unity 场景卸载和加载中的卸载。运行前按 [体验指南](showcase-guide.md) 生成已有的冒烟测试 Bundle。

冲击波、方向火花、摄像机动效和全屏覆盖的操作见 [2D、摄像机与全屏特效](visual-effects-showcase.md)。
