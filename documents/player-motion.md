# 撞墙、镜头遮挡与恢复

[返回 Demo](../README.md) · [Player 脚本](../unity_project/Assets/FrameworkShowcase/MotionPlayer.cs) · [验证器](../tools/ci/motion.py) · [错误样本测试](../tools/ci/test_motion.py) · [运行记录](https://github.com/gonglei007/GGFramework-Demo/actions/workflows/unity-regression.yml)

先看第 27 步。挡板从画面侧面进入，相机到角色的中心射线保持畅通。此时直接沿射线放到 4 米，画面边缘会出现红色挡板。用半径 0.25 米的球扫过同一路径，能检测到挡板边缘，镜头应立即收近。这个实验把两次取景都渲染出来，便于发现碰撞返回值正确、相机仍放错位置的问题。

## 两轮终点相同，为什么还会失败

[首次取得轨迹的作业](https://github.com/gonglei007/GGFramework-Demo/actions/runs/51895029937/job/160452017523)在第 1 步失败。挡板在原点创建，等角色移动后才定位，初始胶囊与挡板重叠。两轮第一步都出现侧碰，X 分别为 0 和 0.62 米，最终却都退到约 1.18 米。只比终点会漏报。

修正时先在停用的根节点下摆好所有物件。启用后同步变换，用胶囊查询检查出生点，再隔离角色与挡板的碰撞对。球扫仍能查到挡板。两轮第一步都必须前进至 X 约 0.1 米且无侧碰。

## 如何复跑

在 Windows 上按[回归说明](../tools/ci/README.md)解析锁定依赖，用 Unity 6000.7.0f1 的 **GGFramework → Demo → Build Windows Showcase** 重建 Win64 Mono Development Player。从仓库根目录执行下面的命令。脚本需要可用的 D3D11 设备。

```powershell
$dest = Join-Path $env:TEMP ("gg-motion-" + [guid]::NewGuid().ToString("N"))
python tools/ci/motion.py --output $dest
(Get-Content "$dest/public/motion.json" -Raw | ConvertFrom-Json).samples |
    Where-Object { $_.round -eq 1 -and $_.tick -in 13,22,24,27,31,42,60 } |
    Format-Table tick,x,side,ray,hit,arm,rawBlue,rawRed,blue,red
```

脚本在独立的隐藏窗口传入 `--motion-regression`。请先重建当前提交，避免复用其他版本的可执行文件。可单独运行 `python -m unittest discover -s tools/ci -p test_motion.py` 测试错误样本，只有图形 Player 能生成实测归档。

## 核对步骤

| 步骤 | 输入 | 观察点 |
|---|---|---|
| 1–12 | X 正方向每步走 0.1 米 | 蓝色标记可见，镜头距角色 4 米 |
| 13–23 | 插入正后方挡板，继续推进到墙面 | 原位只见红色。镜头收近后重新看见角色。第 21–30 步持续顶墙，X 应停在 2 米附近 |
| 24–26 | 移开挡板 | 镜头每步拉远 0.2 米 |
| 27–31 | 侧边挡板打断恢复，第 31 步反向移动 | 中心射线未命中，球扫命中。镜头再次收近，角色可以离墙 |
| 32–60 | 移开挡板，角色退满 8 步后停下 | 镜头回到 4 米，角色停在 X 约 1.2 米。销毁本轮对象，重建场景物件再跑一轮 |

每步通过 `CharacterController.Move` 移动，按 20 毫秒计算位移，每渲染帧推进一个脚本步。没有测量实际帧率。相机在两个位置分别渲染 96 × 96 色块，蓝色代表绑定到胶囊的角色标记，红色代表挡板。挡板只参与镜头查询，侧墙只用于阻挡角色。对照画面没有用于移动修正。

通过条件包括两轮轨迹、每步两张图的颜色计数、跟随位置、碰撞标志、回拉速度和延迟销毁后的引用检查。失败时查 `motion-private/player.log` 及本轮原始数据。未测地形、动画根运动、动态刚体、真实美术遮挡、移动设备或主观镜头舒适度。
