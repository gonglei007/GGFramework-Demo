# NPC 绕障后为什么还追着旧目标

[返回 Demo](../README.md) · [Player 脚本](../unity_project/Assets/FrameworkShowcase/PursuitPlayer.cs) · [轨迹校验](../tools/ci/pursuit.py) · [反例测试](../tools/ci/test_pursuit.py) · [回归作业](https://github.com/gonglei007/GGFramework-Demo/actions/workflows/unity-regression.yml)

当目标消失时，先看角色的路径，再看状态名。只切为待机，角色可能继续沿旧路径走。只设置 `isStopped`，恢复时也可能继续追上一个目标。这里采用立即停追的规则。目标 A 失效时同时停步和 `ResetPath()`，确认路径已空。目标 B 出现后，只有完整路径提交成功才能恢复移动。

本机首跑先设置 `isStopped` 再调用 `ResetPath()`。记录里 `hasPath` 已为假，`isStopped` 也变回假。两个方向的角色都在丢失目标后又滑行约 0.30 米。现改为先清路径、把速度归零、最后设置停止标志，无目标时维持停步。实跑中空路径也可能读到一个位置点，校验同时要求路径长度为零、无活动路径并且没有累积漂移。

## 看四段轨迹

| 阶段 | 场景输入 | 验收依据 |
|---|---|---|
| direct → approach | 运行时构建 18 × 14 米导航面，起终点相距 12 米 | 直线路径两端点，角色实际走出约 2 米 |
| carve → detour → around | 在中线激活 2 × 4 米障碍，暂停并等待挖洞生效 | 固定起终点的导航射线受阻。重算路径变长，角色实际绕过侧边 |
| lost → idle | 停用目标 A，再撤掉障碍 | 立即清空路径，至少等 12 帧，位置保持，原通道重新连通 |
| reacquired → return → arrived | 激活起点处的目标 B | 路径终点反向，角色穿过原障碍区，停在 B 周围 0.25 米内 |

同一进程销毁场景对象和导航数据后，交换左右再跑一次。每轮记录角色位置、目标编号、实际路径终点、拐点数和剩余折线长度。切换状态时会在同一帧再次采样，不能把记录条数当帧数。比较绕行距离时，要从停步位置量到 A，不能直接减去最初的 12 米。

## 复跑

按[回归说明](../tools/ci/README.md)解析锁定依赖，在 Unity 6000.7.0f1 中选择 **GGFramework → Demo → Build Windows Showcase** 重建当前提交的 Win64 Mono Development Player。使用 Windows 和 D3D11，从仓库根目录运行。

```powershell
$dest = Join-Path $env:TEMP ("gg-pursuit-" + [guid]::NewGuid().ToString("N"))
python tools/ci/pursuit.py --output $dest
(Get-Content "$dest/public/pursuit.json" -Raw | ConvertFrom-Json).samples |
    Where-Object { $_.phase -in 'direct','detour','lost','reacquired','arrived' } |
    Format-Table round,tick,phase,x,z,target,goalX,corners,length,blocked,active,stopped
```

脚本以 `--pursuit-regression` 单独启动 Player。失败时查同一目录下的 `pursuit-private/player.log` 和已落盘的原始记录。仅校验通过才发布 `public/pursuit.json`。用 `python -m unittest discover -s tools/ci -p test_pursuit.py` 可单测判定规则。

## 适用边界

适合单个 NPC 在平地追击，障碍放下后静止，等待重算期间允许角色短暂停步。感知由切换目标对象的激活状态模拟。使用同步算路、显式重算和固定模拟步长，关闭局部避让与自动重算。场景不测感知视野、追击记忆、移动人群、动画根运动、寻路预算或手机表现。
