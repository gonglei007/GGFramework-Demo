# 新版 GGResource 双组隔离

1. 在 Unity 运行 **GGFramework / Demo / Build Sample Bundles**，再打开体验大厅。使用 **Build Windows Showcase** 构建 Player 时会一起生成示例包。
2. 打开「资源管理」，滚动至「新版 GGResource · 双组隔离」，点击「并行加载两组」。大厅发出两个请求，房间发出一个请求，两组各自显示进度。两组的共享条目指向同一个 Unity 对象。
3. 点击「释放大厅」。大厅缓存和专属对象被清理，房间仍能读取共享对象的文本。
4. 点击「释放房间」。共享对象在最后一组释放后销毁。可再次点击「并行加载两组」复现流程。

示例使用本机 AssetBundle，GGResource 固定到 [868ccfc](https://github.com/gonglei007/GGFramework-GGResource/commit/868ccfc72210b795952dcc61c2e17ff7c61a07fb)。两组从实际 Bundle 加载，释放步骤使用从其内容创建的运行时对象，避免销毁导入资源。源码快照随 Demo 检出，旧资源示例继续使用原有的资源系统。

维护者可用 PowerShell 7 运行 `tools/sync-ggresource-showcase.ps1 -SourceRepository <GGResource检出路径>` 重建快照。同步脚本加入专用命名空间、实例化宿主和后端绑定入口，保留上游的分组加载和释放逻辑。

构建示例包后，可运行 Unity Test Runner 的 `GGFramework.Demo.Tests.UguiShowcaseTests.ResourceGroupsLoadInParallelAndKeepSharedAssetUntilLastRelease`，在 Play Mode 连续验证两轮。
