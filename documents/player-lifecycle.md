# 回到原房间，复用的角色该恢复谁的状态

[返回 Demo](../README.md) · [场景脚本](../unity_project/Assets/FrameworkShowcase/LifecyclePlayer.cs) · [角色脚本](../unity_project/Assets/FrameworkShowcase/LifecycleActor.cs) · [报告校验](../tools/ci/lifecycle.py) · [反例测试](../tools/ci/test_lifecycle.py) · [Unity 回归](https://github.com/gonglei007/GGFramework-Demo/actions/workflows/unity-regression.yml)

角色离开 A 时有 95 点生命，离开 B 时只剩 90。再次进入 A 应恢复 95。把房间存档放在复用对象上，可能读到 B 的 90，也可能读到回收时清空的 0。

## 复现

在 Windows 上按[构建说明](../tools/ci/README.md)准备 Unity 6000.7.0f1，选择 **GGFramework → Demo → Build Windows Showcase** 重建当前提交的 Win64 Mono Development Player。回到仓库根目录执行以下命令。

```powershell
$dest = Join-Path $env:TEMP ("gg-lifecycle-" + [guid]::NewGuid().ToString("N"))
python tools/ci/lifecycle.py --output $dest
if ($LASTEXITCODE) { throw "请检查 $dest/lifecycle-private/player.log" }
(Get-Content "$dest/public/lifecycle.json" -Raw | ConvertFrom-Json).visits |
    Format-Table round,key,ticket,events,x,hp,savedX,savedHp,restored
python -m unittest discover -s tools/ci -p test_lifecycle.py
```

第一个命令用 `--lifecycle-regression` 单独启动 D3D11 Player，核对本次随机标识及全部断言后才发布报告。最后一个命令只检查门禁能否拒收错误记录。

## 逐次判断

| 轮次 | 房间顺序 | 入场时的 (X, HP) | 离场保存的 (X, HP) |
| --- | --- | --- | --- |
| 1 | A → B → A | (0, 100) → (0, 100) → (1, 95) | (1, 95) → (2, 90) → (4, 80) |
| 2 | B → A → B | (0, 100) → (0, 100) → (4, 80) | (4, 80) → (5, 75) → (10, 50) |

- 每次都以 Additive 加载同一个 PerformanceRoom 模板。检查 `LRHU`，依次代表加载回调、房间成为活动场景、宿主重新成为活动场景和卸载回调。卸载后检查原根对象消失，场景数回到基线。
- 用 Unity ObjectPool 租出同一角色，按轮次和房间读取内存中的 JSON，先还原再激活。第 n 次向右移动 n 个单位、扣 5n 点生命，然后保存。第二轮只清档，池继续复用。
- 归还时禁用、退订、清空数值并移回宿主。每次激活收到一次广播，闲置时收到零次。闲置期重放刚才的命令，下一次租出后再重放一次。前者由激活状态拒绝，后者靠租用序号判定过时。
- 角色生命周期应为一次 Awake、六次 OnEnable、仅首次激活后一次 Start、六次 OnDisable，清池并等待一帧后一次 OnDestroy。若 `created` 增大，先查是否把角色留在被卸载的房间。

该实验覆盖单进程、顺序切场和一个池对象。旧命令由测试主动调用。并行加载、真实异步回包、落盘、重启恢复及手机运行仍需各自验证。
