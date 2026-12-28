# 导入失败后，预制体还能读到旧图吗

[返回 Demo](../README.md) · [Editor 实验](../unity_project/Assets/FrameworkShowcase/Editor/ImportRecovery.cs) · [双进程入口](../tools/ci/import_recovery.py) · [反例](../tools/ci/test_import_recovery.py) · [工具开发与应用](https://github.com/gonglei007/GameDevMind/blob/main/mds/4.生产能力/4.2.2.工具开发与应用.md)

文件恢复了，编辑器里可能还显示刚才的候选图。这个实验用 Unity 6000.7.0f1 的两个 Windows Editor 进程，区分磁盘内容、导入结果与下游引用。

| 进程 | 故意制造的条件 | 必须看到 |
| --- | --- | --- |
| 首次 | 创建 4×4 红图，保存绑定它的 RawImage 预制体 | 读回红色，记录目标 GUID 和 PNG 摘要 |
| 首次 | 单独导入 8×4 绿图 | 拒绝尺寸，目标仍红 |
| 首次 | 覆盖为 4×4 绿图，读回绿色后抛出指定异常 | 恢复原字节并强制重导，恢复原摘要与红色 |
| 重开 | 再次加载同一预制体 | 仍指向同一个 GUID 的红图 |
| 重开 | 用合格绿图重试 | 绿图摘要与第一次覆盖一致，清理临时目录及其 .meta |

## 复现

在一次性检出中按 [Unity 回归准备](../tools/ci/README.md) 初始化 Win64 依赖，关闭占用工程的 Editor。在仓库根目录用 PowerShell 运行，替换编辑器路径并为每次运行选用新输出目录。

```powershell
$env:GGFRAMEWORK_UNITY_EDITOR = 'E:/UnityEditors/6000.7.0f1/Editor/Unity.exe'
python tools/ci/import_recovery.py --output ./output/import-01
python -m unittest discover -s tools/ci -p test_import_recovery.py
```

- `import-private/recover.log` 与 `reopen.log` 分别定位首次写入和重开故障。若中断，先查看该次的 `Assets/ImportProbe_<run>`，不要批量清理其他目录。
- 两进程都通过才发布 `public/import.json`。六个样本的目标尺寸都应为 4×4，颜色应依次为红、红、绿、红、红、绿。每次使用新的临时 GUID，只在同一轮内比较。
- 只写新建的测试目录，覆盖时保留目标 .meta。例子用内存备份恢复单文件写入，注入的是重导后的验收异常。进程突然终止、并发写入、多文件事务、真实美术资产和移动设备需要另测。
