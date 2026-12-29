# 改一张共享贴图，哪些预制体需要重验

[返回 Demo](../README.md) · [Editor 实验](../unity_project/Assets/FrameworkShowcase/Editor/DeliveryProbe.cs) · [双进程入口](../tools/ci/delivery_probe.py) · [反例](../tools/ci/test_delivery_probe.py) · [知识库数字内容生产](https://github.com/gonglei007/GameDevMind/blob/main/mds/4.生产能力/4.1.1.数字内容生产.md)

技能 A 和 B 分别用自己的材质，间接引用同一张 Shared.png。C 使用 Solo.png，Draft.png 是同目录中无人引用的草稿。三个预制体都只有一个 MeshRenderer。实验先用 AssetDatabase.GetDependencies 递归列出临时目录内的依赖，再沿 sharedMaterial.mainTexture 核对实际绑定。

| 改动 | 与上次观测相比 | 验收要求 |
| --- | --- | --- |
| 草稿改色 | 无入口变化 | 不扩大重验范围 |
| A 材质调色 | A | B、C 保持不变 |
| 共享图由红改绿 | A、B | 重读像素和源文件 |
| 只改环绕模式 | A、B | PNG 未变，.meta 变化 |
| 交付清单漏掉共享图 | 无入口变化 | 指出缺件，不能发布 |
| B 错用 Solo.png | B | 资源都存在，仍须拒绝 |
| 恢复 B，再重开 | B，随后无变化 | 新清单落盘，重开一致 |

## 复现

按 [Unity 回归准备](../tools/ci/README.md) 初始化独立检出的 Win64 依赖，关闭占用工程的编辑器。在 Windows 使用 Unity 6000.7.0f1 和 Python 3.10+。从仓库根目录运行，编辑器路径按实际安装位置修改。

```powershell
$env:GGFRAMEWORK_UNITY_EDITOR = 'E:/UnityEditors/6000.7.0f1/Editor/Unity.exe'
$out = Join-Path $env:TEMP ("delivery-" + [guid]::NewGuid().ToString("N"))
python tools/ci/delivery_probe.py --output $out
if ($LASTEXITCODE) { throw "检查 $out/delivery-private 下的分阶段日志" }
(Get-Content "$out/public/delivery.json" -Raw | ConvertFrom-Json).samples |
    Format-Table stage, changed, missing, verdict, pixel
```

第一次打开工程创建随机临时目录，记录八次观测。只有基线和修正后的候选允许写入清单。第二次打开重新解析预制体，核对验收文件后清理临时目录和 .meta。私有目录保留分阶段日志和验收文件，CI 仅上传通过验证的 delivery.json。

## 如何读记录

- 每次按 A、B、C 预制体，再按 A、B、C 材质，最后按 Shared、Solo、Draft 贴图的顺序，用 versions 下标查询 stamps。每项保存文件名、GUID、源文件和 .meta 的 SHA-256。
- paths 包括入口自身和临时目录内的间接依赖。slots 保存每个入口实际绑定的贴图 GUID。逐项重算 fingerprints，再与上一行比较得到 changed。
- live 是磁盘验收文件摘要。漏交或错绑时应与基线相同。重开后应与修复时相同。若只看 changed，会把清单漏项误判为可交付。

本实验只验同一工程、固定入口与临时清单。漏交由候选文件集合模拟，贴图仍在工程内。没有打包或上传这些临时资产，也没有验证外部路径、动态下载、Shader 变体、视觉质量或生产发布。
