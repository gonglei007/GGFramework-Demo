# Core v0.4.0-preview.1 升级与体验验证

日期：2026-11-22（Asia/Shanghai）。Windows x64，Unity 6000.3.13f1，Windows Mono Development Player。

- Core 带注释标签 [`v0.4.0-preview.1`](https://github.com/gonglei007/GGFramework-Core/tree/v0.4.0-preview.1) 对应 `4092c6230209a169f398e84927026ba32a8734fd`。
- Demo 受测功能提交为 [`061a3a5b6761c116949dcb3e493bd46d43826b73`](https://github.com/gonglei007/GGFramework-Demo/commit/061a3a5b6761c116949dcb3e493bd46d43826b73)；随后只追加验证文档、画面和徽章语法修正。
- 两个仓库均为 Public。manifest、Unity 生成的锁文件及实际缓存包的 URL / SHA / 包版本一致；不使用本地 Core 依赖。完整来源见 [provenance.json](provenance.json)。

## 独立克隆与完整回归

从公开 Demo origin 克隆，用本地**已提交 Git 对象**加速后 dissociate，再检出精确功能候选；不复制工作树、Library 或本地 Core。验证开始时确认 Library、同级 Core 和 Git alternates 均不存在。Unity 首次解析公开标签、导入全部素材后，使用仓库的 `tools/ci/Invoke-UnityRegression.ps1` 执行七阶段。

| 检查 | 结果 | 证据 |
| --- | --- | --- |
| Core 发布候选 | SDK 契约 38/38、独立 Unity EditMode 104/104 | [来源与 Runtime 树](provenance.json)；日志与 XML 留本机产物目录 |
| 原 Demo 的固定 Git 包 | Core EditMode 104/104 | 本机 `Logs/release-v040-preview1-20261122/demo-core-tests.xml` |
| 独立克隆 Core EditMode | 104/104，无失败 / 跳过 / 不确定结果 | [逐项结果与原始摘要](results.json) |
| 真实示例 Bundle | 构建成功 | 同上，含清单摘要 |
| Editor 冒烟 | 39/39 | [断言](demo-smoke.txt) |
| 无 Domain Reload 连续两轮 | 各 38/38，实际退出两次并恢复设置 | [第一轮](demo-lifecycle-cycle-1.txt)、[第二轮](demo-lifecycle-cycle-2.txt)、[最终设置恢复](demo-lifecycle-final.txt) |
| 三个旧 Prefab 实际导入 | 3/3，无丢失脚本 | [断言](demo-prefabs.txt) |
| Windows Mono Player | 构建成功，冒烟 38/38，生命周期 38/38 | [冒烟](demo-player-smoke.txt)、[生命周期](demo-player-lifecycle.txt) |

七阶段进程退出码均为 0，证据门禁检查每个 NUnit case、文本断言、阶段顺序、时间及产物摘要，并要求新资源功能的具体证据。公开报告为校验器生成的 [results.json](results.json)；完整 Unity 日志与 XML 留在本机私有产物目录。

## 实际窗口与边界

在受测 Player 的交互窗口中点击验证缓存超预算保护、范围切换回收 B、队列同键去重、两个槽位、FIFO 续接、取消后同键新租约及旧回调隔离。1280 × 800 客户区的[窗口画面](../resource-budget-guide.md#windows-player-实际画面)显示真实计数与纹理。隐藏窗口曾产生黑帧，未把这些图片作为视觉证据；最终图片由实际交互窗口捕获。

队列页是受控模拟完成，不代表真实 I/O abort 已验收；缓存权重也不是进程 / GPU 内存测量。未覆盖移动设备、IL2CPP、WebGL、真实渠道支付、公网服务、生产热更，以及所有异步竞争与整机内存泄漏。重跑步骤见[自动验证](../showcase-guide.md#自动验证)。
