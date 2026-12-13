# Core 0.4 预览：资源预算与请求队列

Demo 固定依赖公开标签 [`v0.4.0-preview.3`](https://github.com/gonglei007/GGFramework-Core/tree/v0.4.0-preview.3)，单独克隆后即可运行。用 Unity 菜单 **GGFramework → Demo → Modules → Play Feature Lobby** 打开大厅，再进入左侧 **资源预算 / 队列**。独立体验无需生成 Bundle 或配置服务端及渠道账号。

## 缓存：预算与保护范围

上半页创建实际的 64 × 64 RGBA32 运行时纹理 A / B / C；每项向缓存声明 16 KiB 权重，初始预算 24 KiB。界面读取的是账本权重，不是 GPU / 进程内存实测。

| 操作 | 预期结果 | 真实 API |
| --- | --- | --- |
| 重置 → 加载 A → 加载 B → Trim 到预算 | 总权重 32 KiB，保护权重 32 KiB；两张都存在，允许超预算 | `Add`、`TrimToBudget` |
| 结束范围，只保留 A | A 继续受保护；空闲 B 被驱逐并销毁原生纹理 | `UnpinAll`、`TryGet`、`TrimToBudget` |
| 再加载 B → 预算 0 | 保护范围内的两张仍然存在 | `BudgetBytes` |
| 结束整个范围 | 预算为 0，A / B 均被释放 | `UnpinAll`、`TrimToBudget` |
| 重置 → 加载 A → B → 再访问 A → 结束整个范围 | 预算仍为 24 KiB；最近访问 A 留下，较旧 B 被释放 | `TryGet` 更新 LRU |
| 解除显示并清空 | 本页显示拥有者不再使用条目，强制释放所有项 | `Clear` |

范围保护是布尔标记，不是逐消费者引用计数。`UnpinAll` 表示旧范围的所有消费者已经解除引用；`Clear` 也可移除受保护条目。真实产品必须先解除消费者，不能仅为满足预算释放仍在使用的对象。本页只创建、拥有并销毁自己的纹理，不触碰导入资源或 GGResource 的共享缓存。

## 队列：去重、FIFO 与过时租约

下半页是**受控模拟完成**：`Pump` 产生逻辑准入，点击按钮代表宿主完成工作。它使用真实队列类，但不发起真实 I/O，也不会自动把结果写入上方缓存。

| 操作 | 预期结果 |
| --- | --- |
| 重置 → 入队 A → 再次 A → B → C | 工厂只创建 3 个请求；A / B 运行，C 排队；上限与峰值为 2 |
| 完成最早运行项 | A 完成、C 按 FIFO 开始；记录启动顺序 A → B → C |
| 取消整个范围 → 重新入队 B → 重放已取消回调 | B / C 的旧租约先失效；同键新 B 拥有新租约，迟到回调不会减少其槽位 |
| 并发 1 / 并发 2 | 降低上限不终止运行项；提升后宿主显式 Pump，准入更多待办 |

`PendingCount` 包含排队和运行请求。`Complete` 不自动 pump，示例宿主完成后显式调用；`CancelAll` 不终止物理 I/O，正式宿主必须随后 abort 并释放迟到结果。请求工厂只创建请求，不能重入修改队列。完整契约见 [Core 资源管理文档](https://github.com/gonglei007/GGFramework-Core/blob/v0.4.0-preview.3/Documentation~/resource-management.md)。

## 清理与自动验证

退出大厅先使队列租约失效，再清理本页拥有的缓存与纹理。销毁后的完成调用不会改变旧状态；同一播放会话重开或关闭 Domain Reload 后再次播放均创建新的空状态。

[自动验证](showcase-guide.md#自动验证)包含 11 项新增冒烟断言，以及纹理销毁、租约清空、重开状态的生命周期检查；Editor 与 Windows Player 共用这些逻辑。`ci/unity-regression.json` 要求 Core 至少 104 项、Editor 冒烟至少 39 项、Player 冒烟至少 38 项，并要求新功能的具体成功证据。

## Windows Player 实际画面

以下两张图来自 2026-11-22 使用 Core `v0.4.0-preview.1` 构建的 Windows Player，保留当时的界面和验证结果。切换使用范围后 A 仍受保护，B 已回收：

![Core preview.1 Windows Player：缓存范围保护与 B 回收](images/resource-cache-preview1.png)

完成 A、取消 B / C、重新入队 B，再重放旧回调后，待办与运行仍为 1，新 B 不受影响：

![Core preview.1 Windows Player：队列取消与旧回调隔离](images/resource-queue-preview1.png)

完整计数、固定版本来源和报告摘要见[本轮验证记录](verification-2026-11-22/README.md)。
