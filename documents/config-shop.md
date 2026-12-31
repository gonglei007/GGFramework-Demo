# GGData · 配置商店

运行 **GGFramework → Demo → Play Showcase**，离线或联机启程后点底栏 **配置商店**。也可从 **Modules → Play Feature Lobby** 直接进入晴空港。

![空港补给站的八件商品与本地试购额度](images/skyport/shop.png)

## 先核对启动交接

用默认回环服务启程，更新成功后先看 V2 的远航护盾，售价 65。用启动页的 **Reject corrupt update** 进入大厅，先看 V1 的星露药剂，售价 20。两次都在切换货架之前检查。独立模块入口未接收启动交接，默认展示本地 V1。

商店和奖励表来自[同一次发布](hot-release.md#i4-03-资源与商店同版)。在商店手动切表只改变当前展示，重开时仍按活动发布集加载。

## 在补给站试购

1. 打开 **日常补给**（V1），等图标就绪，选择星露药剂并点 **试购**。额度从 200 降到 180，药剂持有数为 1。
2. 切到 **远航精选**（V2）。护盾和药剂都使用 ID `kit`，但名称不同，护盾持有数仍为 0。切到 **空港集市**（Market）可以看到原来的药剂。
3. 试购星图罗盘后剩余 30。额度不足时无法重复试购。点 **打开背包 → 重置行囊** 清空试购物品并恢复 200。试购按商品 ID 和名称累计数量，限本次大厅的当前会话使用。切换账号清空试购物品。背包只在打开时借用图标，不改大厅金币、存档或支付状态。
4. 上架过程中可取消加载，点击 **重新加载** 恢复。缺图或加载未完成的商品暂时不能试购。

在背包点击物品可查看属性、装备或卸下。点 **去训练** 体验[三发挑战](showcase-guide.md#装备与三发挑战)。

点击 **开发者工具** 或从 **全部模块 → 配置 / 商店** 打开下方的配置操作。**体验视图** 可切回同一批商品。[补给站源码](../unity_project/Assets/FrameworkShowcase/FrameworkShowcase.Outfitter.cs)

## 从一件商品看更新结果

| 操作 | 观察 ID 为 kit 的商品 | 额外检查 |
| --- | --- | --- |
| 载入 [V1](../unity_project/Assets/FrameworkShowcase/Resources/FrameworkShowcase/Shop/V1.json) | 星露药剂，20 金币 | 推荐潮汐水晶，异步显示两个图标 |
| 更新 [V2](../unity_project/Assets/FrameworkShowcase/Resources/FrameworkShowcase/Shop/V2.json) | 远航护盾，65 金币 | 推荐晨星徽记，旧水晶从索引移除 |
| 重复 ID、缺少价格、引用不存在 | 继续显示远航护盾 | 显示失败原因，上一版图标和句柄不变 |
| 快速 V1 → V2 | 最终显示护盾图标 | 忽略旧回调计数增加，最终等待 0、持有 2 |
| 换表后立即切走，再打开商店 | 显示最后一次成功的配置 | 旧图标释放，新页面重新持有 |

## 图标批次

点击 **8 件集市** 打开 [Market.json](../unity_project/Assets/FrameworkShowcase/Resources/FrameworkShowcase/Shop/Market.json)。同一张源图可用于多个商品，每个商品 ID 都有自己的运行时纹理副本和持有句柄。并发上限默认为 2，选择 1、2 或 4 会重新加载当前表。

| 操作 | 预期结果 |
| --- | --- |
| 选择并发 2，点击 **暂留首批** | 重新开始一批，2 项加载中、6 项排队、持有 0。选择 **继续交付** 后完成 8/8，持有 8。 |
| 选择并发 1 或 4 | 完成数逐步增加，峰值不超过所选上限。为便于观察，每次读取后至少保留名额 0.25 秒。 |
| 点击 **模拟首图缺失** | 首件商品显示「缺图」，其余商品继续加载。完成 8/8，其中失败 1、持有 7。点击 **重新加载** 恢复为持有 8。 |
| 加载中点击 **取消批次** | 停止排队，归还已加载的副本，保留商品和价格。点 **重新加载** 可以重新开始。 |
| 暂留首批，待加载数到达上限后切到其他标签，再返回 | 旧请求可以结束，迟到回调计数增加。新批次只持有本次的图标。 |

[CsAsync 适配器](../unity_project/Assets/FrameworkShowcase/Async/Package/CsAsyncDemo.cs)用 `ParallelOptions.MaxConcurrency` 限制并发数，通过 `UnityFlow.InvokeAsync` 在主线程发起读取，直到图标交付或失败才归还名额。进度条的青色部分表示已持有图标，橙色表示缺图，两者合计为完成数。暂留期间占用名额，排队项尚未订阅资源。缺图只撤销该商品的等待，配置校验失败则保留整个现有批次。

Demo 默认安装 [CsAsync unity-v0.1.0-preview.1](https://github.com/gonglei007/CsAsync/releases/tag/unity-v0.1.0-preview.1)。按[移除与恢复步骤](client-startup-showcase.md#csasync-异步编排)卸载后，商店仍可使用，面板显示「协程」。两种调度方式共用主线程读取、图标发布和清理代码。

## 修改配置

打开 [Shop](../unity_project/Assets/FrameworkShowcase/Resources/FrameworkShowcase/Shop) 下的 V2.json。将 kit 的 price 改为 75，保存并等待 Unity 重新导入，再点「更新 V2」。Windows Player 需要重新构建以打包修改后的 Resources。图标使用本目录下开启 Read/Write 的 64×64 PNG，以便创建独立的运行时副本。提交体验数据前还原 65，自动回归以原始示例为基准。

- version 是展示标签。items 至少包含一行，id 区分大小写，name 不得为空，price 为正整数，icon 使用 Tonic、Crystal、Shield 或 Star。related 可省略，填写时必须指向本次候选表中的 ID。
- [商店接入](../unity_project/Assets/FrameworkShowcase/FrameworkShowcase.Shop.cs)使用 [Config `config-v0.1.0-preview.1`](https://github.com/gonglei007/GGFramework-GGData/releases/tag/config-v0.1.0-preview.1)，UPM 固定到 [`594e914`](https://github.com/gonglei007/GGFramework-GGData/commit/594e914e028749bb8a80cf11234a88ebeee1644b)。商品用只读属性和 JSON 必填标记描述，调用 TryReplace 后仅在成功时替换图标。失败保留内存中的上一版，重启默认载入 V1。
- 图标由 Demo 异步读取。商品开始读取时用 [Groups preview.5](resource-groups-showcase.md) 的 `AcquireAsset` 订阅，`RegisterAsset` 发布时才持有副本。等待中的订阅不计入已持有数量。缺图时撤销该项等待。换表、取消或退出时先使旧批次失效，再取消调度、归还句柄并清理商店专属分组。组只拥有运行时纹理副本。主包无需加载器，可直接[从本地文本读取](https://github.com/gonglei007/GGFramework-GGData/blob/594e914e028749bb8a80cf11234a88ebeee1644b/Config/README.md#从本地文本读取)。
- 原 [StartupSettings.json](../unity_project/Assets/FrameworkShowcase/Resources/FrameworkShowcase/StartupSettings.json) 继续配置启动流程，[EffectRecipes.json](../unity_project/Assets/FrameworkShowcase/Resources/FrameworkShowcase/EffectRecipes.json) 继续配置特效，[Config.json](../unity_project/Assets/FrameworkShowcase/Resources/FrameworkShowcase/Config.json) 是资源缓存和打包的演示文件，不随商店切表改变。

## 检查与回退

[41fa7ff 远端验收](showcase-verification.md#41fa7ff-远端验收)中，Editor 和 Windows Player 的商店检查各通过 19/19。复核图标批次时，在两份冒烟报告中查看第 30～37 项。

[装包与无包的双端验收记录](showcase-verification.md#商店图标批次验收)

[双端冒烟](../unity_project/Assets/FrameworkShowcase/ShowcaseSmoke.Shop.cs)用真实异步请求覆盖三张有效表、三种错误表、快速换表、并发上限、部分失败、取消清理和重开。Editor 和 Windows Player 报告各应出现 8 条 `PASS: Shop batch`。完整 CI 要求使用 CsAsync，移除包后的独立复验应看到 `coroutine fallback`。[生命周期检查](../unity_project/Assets/FrameworkShowcase/ShowcaseLifecycleChecks.cs)验证大厅退出销毁商店图标。升级回退时成组还原 [上一版 Demo](https://github.com/gonglei007/GGFramework-Demo/tree/aaf2e45b09cf3832322e4a8f4f13c50d6a9b0fd3) 的消费代码、资源、manifest、锁文件和回归契约。历史存档与音频包无需变更。
