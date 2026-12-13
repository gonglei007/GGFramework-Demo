# 新版 GGUI 体验

1. 打开 `unity_project`，运行体验大厅场景 `Assets/FrameworkShowcase/Scenes/FrameworkShowcase.unity`。
2. 在「开始体验」点击「新版 GGUI · UGUI 体验」。也可以直接打开同目录下的 `UguiDemo.unity`。
3. 打开页面所属窗口，再切到详情页。返回首页后试用模态框、加载进度和等待提示。
4. 点击右上角的 **Back to startup** 回到 ClientStartup，可重新选择离线或联机进入大厅。

示例通过 UPM 固定安装 [GGUI UGUI 0.1.0-preview.4](https://github.com/gonglei007/GGFramework-GGUI/tree/ugui-v0.1.0-preview.4/UGUI)。Demo 保留场景和引导脚本，包提供页面、Layer、窗口和通用叠层。引导脚本保留原场景 GUID。主大厅的页面栈和详情窗口同样使用该包。两个场景各自创建 UI 实例和 Canvas，旧业务场景与热更 Prefab 继续使用原有组件。

升级包时更新 `Packages/manifest.json` 中的 Git 提交，再由 UPM 刷新锁文件。Editor 和 Windows Player 的回归会检查包内组件绑定、页面所属窗口、Canvas 排序、模态焦点恢复、加载、等待和返回大厅。

## 旧热更缓存升级

独立包使用上游脚本 GUID。Demo 为冲突的旧 UI 脚本分配了 9 个独立 GUID，并改写 10 个 Prefab 引用，其中 9 个属于热更资源。旧版清单在 `bundles/manifest.dat`，迁移后的构建使用内容版本 `1.1.0`，清单和 Bundle 位于 `bundles/ugui_v1/`。客户端在当前目录下查找缓存与随包清单，旧目录文件保留。

Legacy Bundle 发布目录应与客户端版本配套。更新清单时一并发布完整的 `bundles/ugui_v1/` 与生成的资源索引，旧客户端仍从对应的旧发布目录取包。

在两个独立检出中，用 Unity 批处理分别构建基线与迁移后的 Windows Bundle。基线 `15e191b` 可以临时复制当前的 [构建检查入口](../unity_project/Assets/FrameworkShowcase/Editor/LegacyUiBundleUpgradeTools.cs)，指定新的输出目录与内容版本 `1.0.0`。迁移后的检出传入 `1.1.0`。该入口使用完整的资源标签和依赖生成 Loxodon 清单、资源索引与 SHA-256 文件。

```text
-executeMethod GGFramework.Demo.Editor.LegacyUiBundleUpgradeTools.Build
--legacy-bundle-output <新输出目录> --legacy-bundle-version 1.1.0
```

验证 Windows Player 时，把新版输出的 `release` 内容放进独立验证工程的 `StreamingAssets`，再构建 Player。传入下列参数运行缓存验收。它在报告目录中构造冷缓存和含真实旧 Bundle 的缓存，并验证新版九个 Prefab 均能实例化，以及新版缓存再次启动时可被选中。

```text
--legacy-ui-upgrade --legacy-ui-old <旧版 release 路径> --showcase-output <报告目录>
```
