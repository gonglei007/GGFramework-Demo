# 关掉地图，任务栏还能读到共享配置吗

[返回 Demo](../README.md) · [Player 脚本](../unity_project/Assets/FrameworkShowcase/LeasePlayer.cs) · [报告校验](../tools/ci/leases.py) · [反例](../tools/ci/test_leases.py) · [主线回归](https://github.com/gonglei007/GGFramework-Demo/actions/workflows/unity-regression.yml)

地图和任务栏分别取得同一份配置。第三位使用方在交付前关闭。先关地图两次，任务栏仍要能读到正确文本。第二轮对调两者。若只看退出时缓存是否为空，提前销毁也能得到零。

## 复现

在 Windows 按[构建说明](../tools/ci/README.md)准备 Unity 6000.7.0f1。先选 **GGFramework → Demo → Build Sample Bundles**，再选 **GGFramework → Demo → Build Windows Showcase**。在当前提交重建 Win64 Mono Development Player 后，从仓库根目录执行以下命令。

```powershell
$dest = Join-Path $env:TEMP ("gg-leases-" + [guid]::NewGuid().ToString("N"))
python tools/ci/leases.py --output $dest
if ($LASTEXITCODE) { throw "请检查 $dest/leases-private/player.log" }
(Get-Content "$dest/public/leases.json" -Raw | ConvertFrom-Json).trials |
    Format-Table first,order,reads,cancelled,obsolete,holds,remaining,finalHolds,survivor,unloaded
python -m unittest discover -s tools/ci -p test_leases.py
```

首条 Python 命令通过 `--leases-regression` 另启 Windows Player。最后一条只验证门禁能否拒收错误报告。

## 读懂一次交付

使用 [NativeBundleLoader](https://github.com/gonglei007/GGFramework-GGResource/blob/666856737c5a4653ebd8dcea181aae4edcd69c79/GGResource/Packages/com.gonglei.ggframework.ggresource.nativebundles/Runtime/NativeBundleLoader.cs) 加载本地主包和依赖包，调用 `LoadAssetAsync<TextAsset>` 读取[共享配置](../unity_project/Assets/FrameworkShowcase/ResourceGroups/Fixtures/group-shared.txt)。每次读取单独创建同名副本，交给 [ResourceGroups](https://github.com/gonglei007/GGFramework-GGResource/blob/0265c13c0452558528062a124bb1bd9d6a4c137c/GGResource/Packages/com.gonglei.ggframework.ggresource.groups/Runtime/ResourceGroups.cs) 管理。只有副本由分组拥有，包内原件由加载器管理。

| 顺序 | 操作 | 观察 |
| --- | --- | --- |
| R → C | 第一批读完暂缓交付，清掉旧组 | 旧组的等待回调和批次完成回调都应为零 |
| X → N | 同名重开，三个等待者中一人取消，再交付 | 地图与任务栏各收到一次，指向同一副本，持有数为 2 |
| L | 放行旧批次的迟到副本 | 等一帧后旧副本销毁，新缓存不变 |
| 归还 | 先后归还两个有效句柄，第一个重复归还 | 持有数 2 → 1 → 0，中途另一方仍能读出完整配置 |
| 卸载 | 最后归还后等一帧，再释放加载器 | 先销毁副本且原件仍可读，再确认原件和两个包均失效 |

两批各发起一次读取。由脚本控制旧结果交付顺序，取消等待不会中断物理 I/O。这里用两个逻辑使用方验证持有关系，未渲染界面，也未测远端下载、低内存回收、移动真机或实际磁盘读取次数。
