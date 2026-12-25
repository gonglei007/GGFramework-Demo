# Windows Player 性能与渲染对照

[返回 Demo](../README.md) · [实验代码](../unity_project/Assets/FrameworkShowcase/PlayerPerformance.cs) · [样本检查](../tools/ci/verify_performance.py) · [运行记录](https://github.com/gonglei007/GGFramework-Demo/actions/workflows/unity-regression.yml)

遇到“合并后提交次数少了，玩家真的更流畅吗”这类问题时，先让两种方案输出相同，再分别测脚本工作、渲染提交和帧间隔。这里使用同一 Windows x64 Mono Development Player 内的合成场景，普通启动不加载测量脚本。

## 一次本机实测

2026-12-23，Unity 6000.7.0f1、Windows 11、i5-13400、RTX 4060 Ti、D3D11。在提交前的独立开发构建中，以下工作段 P50 均有下降，帧间隔 P95 仍在 5.63–5.67 ms。不能据此宣称玩家看到的帧率提高。精确复查请使用对应 CI 提交的原始样本，结果会随机器和负载波动。

| 对照 | A 工作段 ms | B 工作段 ms |
|---|---:|---:|
| 命中对象 | 0.3642 | 0.0802 |
| UI 标脏 | 0.3695 | 0.0812 |
| 图标引用 | 0.0586 | 0.0159 |
| 静态网格 | 0.2833 | 0.1277 |

网格绘制调用中位数从 384 降至 1。对象复用前后整帧托管分配中位数为 6,144 B 和 0 B。专门分配 65,536 B 时，线程接口读数仍为 0，整帧计数为 65,568 B。因此本次放弃线程接口数据。隐藏窗口中的 UI 实验只解释主线程刷新与最终组件属性，不推断 GPU 合成成本。

## 进场、透明特效与退场

[房间采集脚本](../unity_project/Assets/FrameworkShowcase/PlayerPerformance.Room.cs) 在原来四组对照之后执行。Windows Showcase 构建单独追加 [PerformanceRoom](../unity_project/Assets/FrameworkShowcase/Scenes/PerformanceRoom.unity)，不改启动顺序和 Android 场景清单。只有带 `--performance-output` 启动时才进入实验。

在 `performance.json` 中按 `transitions` 顺序读四对 AB、BA、AB、BA。每行包含一次独立加法加载和卸载。三个阶段分别对照，不用整轮总耗时归因。

| 问题 | A | B | 验收 |
|---|---|---|---|
| 进场集中创建是否占住主线程 | 一次创建 512 个空对象 | 每次 64 个，跨 8 帧 | 对比每轮最长 `sliceMs` 和从请求到创建完成的 `readyMs`，后者含 `loadMs` 与让帧等待 |
| 叠加亮斑能否少画几次 | 每格 4 层 | 每格 1 层，强度乘 4 | 预热 16 帧后各采 100 帧。每对实际绘制中位数须下降，640×360 线性目标有 131,072 个蓝色像素，八次回读摘要一致 |
| 场景消失是否代表贴图已释放 | 持有到退场采样后再销毁 | 卸载后立即请求销毁 | 两侧均等一帧，检查贴图存活和 Profiler 对该对象的字节计数。再清理并等一帧，检查场景数及所跟踪对象 |

纹理有三次读数。一次本地预跑中，上传后立即查询得到 8,389,400 或 12,583,808 B，退场仍持有时为 4,194,992 B。两者不宜直接相减来估计泄漏。现保留上传后的 `uploadBytes`，绘制及回读后另取 `textureBytes`，退场等一帧再取 `retainedBytes`。存活时至少应有一份 RGBA32 像素负载，释放后须同时满足对象失效和计数归零。

房间只有一个根节点。创建阶段不包含真实地图解压、寻路和首帧呈现。特效使用 [加法混合](../unity_project/Assets/FrameworkShowcase/Resources/PerformanceLayers.shader)，128 个位置的四层完全重合，颜色没有饱和。不能套用到不同运动轨迹或普通 Alpha 混合。绘制调用和 `Camera.Render` 墙钟都不能代替 GPU 计时。纹理由脚本创建，`retainedBytes` 不代表进程或显存总量。共享资源应遵循各自的引用契约。

## 复现

使用 Unity 6000.7.0f1、Windows x64、可用的 D3D11 图形会话、Python 3.11+ 与 PowerShell 7.2+。在干净检出中，按[回归说明](../tools/ci/README.md)导入锁定依赖，用菜单 **GGFramework → Demo → Build Windows Showcase** 重建当前提交。关闭其他高负载任务，保留相同的电源与显示设置。以下命令从仓库根目录运行，每次指定空的新目录。

```powershell
$python = (Get-Command python).Source
$run = Join-Path $PWD ('.ci-output/perf-' + [guid]::NewGuid().ToString('N'))
./tools/ci/Invoke-PlayerPerformance.ps1 -RepositoryRoot $PWD -OutputRoot $run -PythonExecutable $python
& $python tools/ci/verify_performance.py "$run/public/performance.json" --revision (git rev-parse HEAD)
```

脚本启动带图形设备的独立进程，固定 1280 × 720、关闭垂直同步、解除应用帧率上限。不要使用 `-nographics`。本地脚本传入检出版本，复用旧二进制会破坏归因。正式证据使用 CI 在同一作业中重建的可执行文件，核对提交、工作流与产物。

## 读懂一次运行

四组均按 AB、BA、AB、BA 交替运行。每段新建场景，准备后预热 16 帧，再采 100 帧，每组每种方案 400 帧。采样完成后检查输出，卸载场景、释放自建资源并逐项检查 Unity 对象是否已销毁。

| 组别 | A 基线 | B 候选 | 必须满足 |
|---|---|---|---|
| pool | 每帧创建、启停、销毁 128 个空命中对象 | 预建 128 个，更新位置并启停 | 每段 12,800 次处理，计时区 B 无实例化 |
| ui | 每帧主动标脏整个 128 项网格 | 只更新变化的 16 项 | 强制更新 Canvas，最后颜色相同 |
| effects | 每帧为 128 个旋转图标重复查找同一纹理 | 保存一个纹理引用 | 最终均指向同一 Crystal 纹理，B 在热路径中无重复查找 |
| grid | 分开提交 384 块静态网格 | 预合并为一个 Mesh | 640 × 360 离屏图中有 98,304 个着色像素，八段像素摘要相同，每轮实际绘制调用中位数下降 |

图标组另记单次 `Resources.Load` 与 `LoadAsync` 的调用返回和资源就绪时间，加载在预热之前。每段结束卸载纹理，文件系统缓存仍可能命中。特效样本只代表图标引用与变换，不能据此判断粒子系统吞吐或 CDN 下载。网格使用同一专用无光照着色器，关闭自动动态合批。静态合并会改变剔除粒度，移动物体和不同材质需要另测。

## 原始数据与边界

下载对应运行的 `unity-regression-<提交>`，读取 `performance.json`。在本地可检查 `performance-private/player.log`。日志不会进入公共报告。

- `cpuMs` 是主线程调用工作函数的墙钟耗时，包含同步等待。对象销毁可能延后，网格包括 Camera.Render 提交。它不测 GPU 执行时间。
- `intervalMs` 从本次工作开始量到下一次协程恢复，包含引擎调度与等待。它与 `cpuMs` 重叠，不相加。P50 使用中位数，P95 取升序第 ⌈0.95n⌉ 项。
- 在采样前额外申请 65,536 字节做校准。`frameGc` 是 Unity 整帧 GC Allocated In Frame，含测量代码与其他脚本，不能归因到单个函数。`threadProbe` 低于 65,536 时放弃 `allocated` 的当前线程读数。两种计数都不含原生内存。`draws` 读取 ProfilerRecorder 的 Draw Calls Count，包含该帧其他绘制。
- `prepareMs` 单列准备开销，`loadCallMs` 和 `loadReadyMs` 分别是加载调用与可用等待时间。`liveAfterUnload` 检查本次持有的对象，不能代替内存快照或长期泄漏调查。

自动回归检查样本完整性、交替顺序、工作量、画面、提交次数与释放结果。机器负载可影响时间分位数，CI 不要求所有耗时都下降。选型时还应在发布构建和目标设备上用真实玩法复核。
