# GGData · 配置商店

在 **GGFramework → Demo → Play Showcase** 选择离线或联机进入大厅，点击首页的 **GGData · 配置商店**。也可以通过 **Modules → Play Feature Lobby** 直接进入大厅，滚动左侧菜单选择 **配置 / 商店**。示例只读本地 JSON，不会扣款或调用渠道 SDK。

## 从一件商品看更新结果

| 操作 | 观察 ID 为 kit 的商品 | 额外检查 |
| --- | --- | --- |
| 载入 [V1](../unity_project/Assets/FrameworkShowcase/Resources/FrameworkShowcase/Shop/V1.json) | 星露药剂，20 金币 | 推荐潮汐水晶，异步显示两个图标 |
| 更新 [V2](../unity_project/Assets/FrameworkShowcase/Resources/FrameworkShowcase/Shop/V2.json) | 远航护盾，65 金币 | 推荐晨星徽记，旧水晶从索引移除 |
| 重复 ID、缺少价格、引用不存在 | 继续显示远航护盾 | 显示失败原因，上一版图标和句柄不变 |
| 快速 V1 → V2 | 最终显示护盾图标 | 忽略旧回调计数增加，最终等待 0、持有 2 |
| 换表后立即切走，再打开商店 | 显示最后一次成功的配置 | 旧图标释放，新页面重新持有 |

## 修改配置

打开 [Shop](../unity_project/Assets/FrameworkShowcase/Resources/FrameworkShowcase/Shop) 下的 V2.json。将 kit 的 price 改为 75，保存并等待 Unity 重新导入，再点「更新 V2」。Windows Player 需要重新构建以打包修改后的 Resources。图标使用本目录下开启 Read/Write 的 64×64 PNG，以便创建独立的运行时副本。提交体验数据前还原 65，自动回归以原始示例为基准。

- version 是展示标签。items 至少包含一行，id 区分大小写，name 不得为空，price 为正整数，icon 使用 Tonic、Crystal、Shield 或 Star。related 可省略，填写时必须指向本次候选表中的 ID。
- [商店接入](../unity_project/Assets/FrameworkShowcase/FrameworkShowcase.Shop.cs)使用 [Config `config-v0.1.0-preview.1`](https://github.com/gonglei007/GGFramework-GGData/releases/tag/config-v0.1.0-preview.1)，UPM 固定到 [`594e914`](https://github.com/gonglei007/GGFramework-GGData/commit/594e914e028749bb8a80cf11234a88ebeee1644b)。商品用只读属性和 JSON 必填标记描述，调用 TryReplace 后仅在成功时替换图标。失败保留内存中的上一版，重启默认载入 V1。
- 图标由 Demo 异步读取。每件商品先用 [Groups preview.2](resource-groups-showcase.md) 的 `AcquireAsset` 订阅，`Put` 发布时才持有副本。等待中的订阅不计入已持有数量。缺图时撤销该项等待。切表或退出时推进 Core 代次，归还图标句柄并清理商店专属分组。组只拥有运行时纹理副本。主包无需加载器，可直接[从本地文本读取](https://github.com/gonglei007/GGFramework-GGData/blob/594e914e028749bb8a80cf11234a88ebeee1644b/Config/README.md#从本地文本读取)。
- 原 [StartupSettings.json](../unity_project/Assets/FrameworkShowcase/Resources/FrameworkShowcase/StartupSettings.json) 继续配置启动流程，[EffectRecipes.json](../unity_project/Assets/FrameworkShowcase/Resources/FrameworkShowcase/EffectRecipes.json) 继续配置特效，[Config.json](../unity_project/Assets/FrameworkShowcase/Resources/FrameworkShowcase/Config.json) 是资源缓存和打包的演示文件，不随商店切表改变。

## 检查与回退

[双端冒烟](../unity_project/Assets/FrameworkShowcase/ShowcaseSmoke.Shop.cs)用真实异步请求覆盖两张有效表、三种失败、快速换表和关闭后重开。[生命周期检查](../unity_project/Assets/FrameworkShowcase/ShowcaseLifecycleChecks.cs)验证大厅退出销毁商店图标。升级回退时成组还原 [上一版 Demo](https://github.com/gonglei007/GGFramework-Demo/tree/aaf2e45b09cf3832322e4a8f4f13c50d6a9b0fd3) 的消费代码、资源、manifest、锁文件和回归契约。历史存档与音频包无需变更。
