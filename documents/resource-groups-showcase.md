# 新版 GGResource 双组隔离

1. 在 Unity 运行 **GGFramework / Demo / Build Sample Bundles**，再打开体验大厅。使用 **Build Windows Showcase** 构建 Player 时会一起生成示例包。
2. 打开「资源管理」，滚动至「新版 GGResource · 双组隔离」，点击「并行加载两组」。大厅发出两个请求，房间发出一个请求，两组各自显示进度。两组的共享条目指向同一个 Unity 对象。
3. 点击「释放大厅」。大厅缓存和专属对象被清理，房间仍能读取共享对象的文本。
4. 点击「释放房间」。共享对象在最后一组释放后销毁。可再次点击「并行加载两组」复现流程。

分组逻辑的源码快照来自 [GGResource 6a40183](https://github.com/gonglei007/GGFramework-GGResource/commit/6a40183dfc03df1d68ec3062c5123f3fcf441716)。`NativeBundleLoader` 由 UPM 按提交安装，版本是 [Native AssetBundles 0.1.0-preview.1](https://github.com/gonglei007/GGFramework-GGResource/tree/nativebundles-v0.1.0-preview.1/GGResource/Packages/com.gonglei.ggframework.ggresource.nativebundles)。Demo 用它预载依赖与主 Bundle，然后让两组在同一 Unity Bundle 上并行加载。大厅释放后，房间仍能读取共享资源；最后一组释放时，主包和依赖一起卸载。热更示例使用同一包读取远端 Bundle 和校验后的回退版本。

维护者可用 PowerShell 7 运行 `tools/sync-ggresource-showcase.ps1 -SourceRepository <GGResource检出路径>` 重建分组快照。同步脚本加入专用命名空间、实例化宿主和后端绑定入口，保留上游的分组加载和释放逻辑。升级加载器时单独更新 `unity_project/Packages/manifest.json` 中的 Git 提交，并由 UPM 刷新锁文件。

Editor 和 Windows Player 的冒烟测试都运行双组加载及两次释放，并检查热更损坏版本被拒绝、旧版本仍可读取。

构建示例包后，可运行 Unity Test Runner 的 `GGFramework.Demo.Tests.UguiShowcaseTests.ResourceGroupsLoadInParallelAndKeepSharedAssetUntilLastRelease`，在 Play Mode 连续验证两轮。
