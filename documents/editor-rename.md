# 两个材质互换文件名后，预制体还认得它们吗

[返回 Demo](../README.md) · [Editor 实验](../unity_project/Assets/FrameworkShowcase/Editor/RenameProbe.cs) · [三进程入口](../tools/ci/rename_probe.py) · [反例](../tools/ci/test_rename_probe.py) · [知识库编辑器开发](https://github.com/gonglei007/GameDevMind/blob/main/mds/4.生产能力/4.2.1.编辑器开发.md)

把 A.mat 与 B.mat 互换后，两个文件仍存在。只按文件名检查会漏掉错绑。实验先保存带两个材质槽的 MeshRenderer 预制体，记下每个槽的原始 GUID，再通过 AssetDatabase.MoveAsset 改名。每次观测都强制重新导入预制体，按槽读取 sharedMaterials，并核对原资源的新路径。

| 进程 | 操作 | 预期 |
| --- | --- | --- |
| fault | 先试 New / new，再试 New / Held | 两次都零移动，Held 保留 |
| fault | 经 T0、T1 暂存，在 T0 改为 B 后抛出指定异常 | 留下半完成快照，倒序恢复 3 步 |
| retry | 重开后核对 A、B 与两个引用，再互换 | 4 步完成，原 A 在 B，原 B 在 A |
| verify | 第三次打开工程 | 文件和 .meta 配对，两个槽的 GUID 顺序不变，清理成功 |

## 复现

在一次性检出中按 [Unity 回归准备](../tools/ci/README.md) 初始化 Win64 依赖，关闭占用工程的 Editor。使用 Windows、Unity 6000.7.0f1 和 Python 3.10+，在仓库根目录执行。编辑器路径按安装位置调整。

```powershell
$env:GGFRAMEWORK_UNITY_EDITOR = 'E:/UnityEditors/6000.7.0f1/Editor/Unity.exe'
$out = Join-Path $env:TEMP ("rename-" + [guid]::NewGuid().ToString("N"))
python tools/ci/rename_probe.py --output $out
if ($LASTEXITCODE) { throw "检查 $out/rename-private 下的分阶段日志" }
(Get-Content "$out/public/rename.json" -Raw | ConvertFrom-Json).samples | Format-Table
```

八次观测的累计移动数为 0、0、0、3、6、6、10、10，包含逆操作。核对 steps 记录的方向和每次 slot0、slot1、occupied 对应的原始 GUID。回归只接受同一临时目录和同一份观测前缀。CI 在作用域实验之后、Android 构建之前发布同轮 rename.json。

## 失败处理与边界

只操作本轮 Assets/RenameProbe_ 加随机标识创建的目录，不接收外部资产清单。异常退出若留下目录，先用私有报告中的 run 和 folderGuid 定位本轮临时资产，核查 .meta 和版本控制差异。逆向移动遇到新占用会中止，不覆盖已有资源。保留失败日志，换新检出重试。

本实验覆盖可捕获异常、同目录材质和序列化引用。没有测试断电、强杀、并发写入、版本控制锁、字符串路径和子资源。脚本不提供通用批量改名窗口或持久化事务。
