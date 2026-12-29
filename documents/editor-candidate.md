# 候选图复核与交付隔离

[返回 Demo](../README.md) · [Editor 实验](../unity_project/Assets/FrameworkShowcase/Editor/CandidateArtReviewProbe.cs) · [双进程入口](../tools/ci/candidate_probe.py) · [反例测试](../tools/ci/test_candidate_probe.py) · [AI 助力游戏生产](https://github.com/gonglei007/GameDevMind/blob/main/mds/4.生产能力/4.1.2.AI助力游戏生产.md)

**图没变，能沿用旧审批吗？** 把同一张图的来源从 A 换成 B，旧审批对应的内容摘要仍然正确，但它只覆盖来源 A。这个实验将候选图、审批结果、入库图和玩家能拿到的包分开核对。

## 十次观测

| 操作 | 对临时项目的影响 | 生效包 |
|---|---|---|
| A 待审 | 不创建图标 | 无 |
| A 获批 | 以固定路径导入 A | 只含 A |
| 只改图为 B，沿用 A 审批 | 拦截内容变化 | 仍为 A |
| 图 A 不变，只换来源 | 拦截来源变化 | 仍为 A |
| 来源为空 | 拒绝入库 | 仍为 A |
| B 的复核人是空白 | 拒绝入库 | 仍为 A |
| B 仍在待审 | 拒绝入库 | 仍为 A |
| B 已复核，故意把模拟备注打进包 | B 已入库，枚举到两个资源，阻止替换 | 仍为 A |
| 用同一份 B 审批重新打包 | 只允许图标，核对全部像素 | 只含 B |
| 退出后再次启动 Editor | 重开生效包，比对 GUID 与像素，再清理临时资产 | 仍为 B |

## 复现

在独立检出中按 [Unity 回归准备](../tools/ci/README.md) 配置 Python、Windows 构建支持和 `GGFRAMEWORK_UNITY_EDITOR`。关闭占用该项目的 Editor，从仓库根目录执行以下命令，输出目录每次换新。

```powershell
python -m unittest discover -s tools/ci -p test_candidate_probe.py
python tools/ci/candidate_probe.py --output output/candidate-01
```

脚本在项目外用固定像素生成两个 8×8 PNG 和模拟的审批输入，使用随机的 `Assets/CandidateProbe_<run>` 路径。第一次打开 Unity 导入获批的 PNG，构建三个 Windows AssetBundle，检查清单和包内纹理。第二次启动直接读回最后一次生效的包。完成后项目内的临时目录和 .meta 必须消失。

打开 `public/candidate.json`，对比 `edited` 和 `reused` 的两对摘要，再看 `leak` 行。此时 `imported` 已变，`live` 必须保留旧值。`fixed` 和 `reopen` 的 `live`、`pixels`、`entries` 必须相同。只有脱敏报告随 CI 归档。原图、审批输入、日志、故意污染的包和生效包都留在本次输出的 `candidate-private` 中。

## 验证范围

样本复现 AI 辅助生产中的换稿与换来源，未调用生成模型。测试输入模拟独立复核结果，未接入真实审批服务，也无法核实授权、审核人身份、审美或生成效率。只读回 Win64 单图包，未发布 CDN、构建完整游戏内容或验证手机。多入口交付另见[共享资源依赖与交付](editor-delivery.md)。
