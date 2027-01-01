# Unity 自动化回归与一次性 CI runner

Android 开发包校验通过后，仅清理本次创建的隔离检出目录。若目录仍被占用，间隔 3 秒重试，最多等待 30 次。每次都重新检查父目录、目录名与重解析点。持续占用仍会阻止发布，清理期间不重跑构建或终止其他进程。

## Editor 冒烟计时

`editor-smoke` 与 `editor-startup` 从请求播放到收到 `EnteredPlayMode` 单独限时 600 秒。请求时间保存在 Editor 会话中，域重载不会重置等待上限。`[SmokeInitialization]` 记录进入播放耗时。超时且 `phase=entering-play-mode` 表示尚未执行体验流程。进入播放后沿用 `phase=play-mode` 对应首个业务边界，先检查资产刷新和程序集重载。

完整的 `editor-smoke` 从进入播放模式开始计时。首次等待窗口为 100 秒。切换阶段且累计通过数增加时，下一阶段最多还有 100 秒，普通流程累计最多 200 秒。重复通知、空帧、已超期的回调不能续期。热更新按累计时间补偿一次。两组 50 文件回归中，仅新增接收字节可刷新停滞计时，重复通知不会延长等待。热更新初始预算 100 秒，每项通过增加 5 秒，最多 600 秒。保护场景中，完成一份签名描述符或一次返回 Installed、Current 的更新也算进展。连续 40 秒没有新断言、批量下载新增字节或上述完成信号仍判失败。重复帧、请求开始、失败重试和逾期进度不能续期。保护步骤不计入业务断言，不增加总预算。含补偿的上限为 800 秒。单项超时、独立启动检查和 Player 测试保持原有判定。

排查时先看 `editor-smoke` 的进程起止与退出码，再看 `results.json` 的 `smokeTiming`。每行记录结束阶段、累计与阶段毫秒数、最长 Editor 更新间隔、边界累计通过数及增量、续期前余量和已累计的热更新补偿。最长间隔包含同步工作和系统调度，不能单独证明网络阻塞。失败时 `failure.json` 保留已写入的计时行，原始 `editor-smoke.log` 可按 `[SmokeTiming]` 或 `Smoke watchdog timeout` 查找。中途失败的通过数只统计到上一阶段边界。

## CsAsync 双路径回归

主工程按锁文件安装 CsAsync，先执行原有 11 阶段。随后在独立克隆中移除 `com.gonglei.csasync`，重新导入并运行打包、Editor 冒烟与启动、Windows 构建、Player 冒烟与启动共 6 阶段。两条路径都会核对 Editor 和 Player 的宿主程序集，以及 CsAsync 核心、Unity 适配器和 Demo 适配器是否符合预期。保留旧版 ToLua 兼容程序集。

两种构建各在 [Invoke-UpdateRestart.ps1](Invoke-UpdateRestart.ps1) 中先启动一个 Player 留下半包，等进程退出后再启动第二个 Player 完成续传和大厅交接。这是独立检查，不增加 11 / 6 的阶段计数。随后各启动八个进程验证 [I4-03](../../documents/hot-release.md#i4-03-资源与商店同版)。核对原来的两条 PASS、七条 shop PASS 和一条 `interrupted before v2 commit`。仅 `shop-prepare` 应被脚本强制终止。原始证据分别保存在 `desktop/private/restart`、`fallback/regression/private/restart`。

本地复跑时使用 PowerShell 7，先配置 `GGFRAMEWORK_PYTHON` 与 `GGFRAMEWORK_UNITY_EDITOR`，在已提交的 Demo 根目录执行。工作目录用仓库外的短路径，脚本只在新克隆里修改依赖和验收清单。本地未提交的修改不会进入新克隆。

```powershell
$run = Join-Path $env:TEMP ("gg-" + [guid]::NewGuid().ToString('N').Substring(0,8))
./tools/ci/Initialize-DemoPackages.ps1 -ProjectPath ./unity_project -Target Win64 -LogDirectory "$run/import"
./tools/ci/Invoke-UnityRegression.ps1 -RepositoryRoot . -OutputRoot "$run/desktop"
./tools/ci/Invoke-CoroutineRegression.ps1 -WorkRoot "$run/fallback" -DesktopOutput "$run/desktop"
```

检查 `desktop/public/results.json` 和 `desktop/public/coroutine-results.json`。主工程两端各 196 条启动断言，协程版各 190 条。两组都覆盖 [星轨挑战 16 项和续玩 13 项](../../documents/star-flight.md)。两者都必须通过 [13 条热更新 `Update`](../../documents/client-startup-showcase.md#自动验证)、 12 条大厅 `Preload`、12 条切场 `Room`、[15 条任务预算 `Tasks`](../../documents/cross-module-regression.md#异步任务预算回归)、8 条商店批次断言和[运行诊断](../../documents/runtime-diagnostics.md)的 6 条启动与 8 条冒烟断言，以及 12 条 `Fault panel` 启动断言，调度方式必须与安装状态匹配。发布前另做[开发版与正式版程序集对照](../../documents/runtime-diagnostics.md#正式构建隔离)。无包时仅移除串行启动按钮和编排面板对应的 6 条断言。[大厅](../../documents/client-startup-showcase.md#大厅资源预加载) · [场景切换](../../documents/client-startup-showcase.md#场景资源预加载)

## 星轨挑战跨进程回归

使用独立克隆，先按上文运行 `Invoke-UnityRegression.ps1`，保留生成的资源包与 Windows 开发版，关闭 Editor。在切换协程组合之前执行 [Invoke-StarFlightRegression.ps1](Invoke-StarFlightRegression.ps1)。PowerShell 7.2+，环境变量 `GGFRAMEWORK_UNITY_EDITOR` 指向 Unity 6000.7.0f1。

```powershell
$star = Join-Path $env:TEMP ("star-" + [guid]::NewGuid().ToString('N'))
./tools/ci/Invoke-StarFlightRegression.ps1 -RepositoryRoot . -OutputRoot "$star/normal"
./tools/ci/Invoke-StarFlightRegression.ps1 -RepositoryRoot . -OutputRoot "$star/stripped" -WithoutDiagnostics
```

每种组合各起 3 个 Editor 和 3 个 Windows Player 进程。`write` 从空目录通关第一关，`read` 校验原分数、第二关解锁、超时重试和再次通关，`online` 按默认契约逐条核对 13 条续玩断言。检查 `summary.txt` 中的进程号、分数和关卡数，以及各端报告和 `progress/offline.json`。每次指定全新输出目录。

裁剪组合临时创建 `Assets/csc.rsp` 和对应 meta，传入 `GG_DEMO_NO_DIAGNOSTICS`，单独构建 `output/star-no-diagnostics`。遇到现有响应文件会拒绝覆盖。测试结束清理本次创建的文件。每个进程检查程序集中的诊断类型与组合匹配。专项不替代默认 11 阶段回归。

## HTTP 503 手动重试诊断

Windows Player 可单独运行 `GGFrameworkDemo.exe -batchmode -nographics --showcase-smoke --showcase-http-probe --showcase-output <独立目录> -logFile <日志路径>`。Editor 在构建样例资源后，给 `-executeMethod GGFramework.Demo.Editor.ShowcaseTools.RunSmokeTests` 增加 `--showcase-http-probe`。此模式只跑 100 轮首发、手动重试、取消，每次都校验 HTTP 和 JSON 的 503、弹窗和服务端计数，不能替代完整回归。完整回归保留一轮同样的检查。

按 `[LoopbackHttp]` 的 `port` 和 `id` 配对。时刻是同一服务实例启动后的单调毫秒数，缺失为 `-1`。客户端记录派发、发送、回调及结束，`retry=1` 表示手动重试。服务端记录接入、请求行、头、正文、写入起止和退出。`id=0` 的未关联错误不能直接归因到某次重试。服务端写完不保证客户端收到，需核对 `status` 和 `result`。503 的 `ProtocolError` 符合预期，连接错误会立即报出终态。时序日志不打印请求头内容或正文。回环服务从接入开始，对请求行、请求头与正文共用 10 秒上限，分片不会重新计时。客户端 10 秒与冒烟等待 15 秒不变。

## 执行环境

连续打开同一工程时，先等上个编辑器的导入子进程结束，再按本工程的日志路径等待仍在运行的 Unity Data Store 服务。普通退出预留 3 秒，导入器报告延迟退出时预留 10 秒。服务超过 90 秒仍占用工程则失败，不终止其他工程或回放已失败的测试。若在 PlayMode 启动前退出，先查工程内的 `Logs/Editor-UDS.log` 和 `Logs/UDS-Service.log`，再判断是否执行到了用例。

[Windows Player 性能与渲染对照](../../documents/player-performance.md)使用桌面 11 阶段构建的同一 Player，另行启动 D3D11 进程。独立检查通过后将 performance.json 放入同一份公开归档。

[结算断线联调](../../documents/settlement-recovery.md)随后用同一构建另启无图形 Windows Player，核对两次服务端异常退出和三次账本快照，归档 `settlement.json`。托管作业运行的 Python 客户端只验证剧本，不算 Player 实跑。

[插件初始化与回调隔离](../../documents/player-middleware.md)在资源检查后另启 Player。核验两种退出时点、旧结果重放和宿主清理，发布 `middleware.json`。

[纹理导入与恢复](../../documents/editor-import.md)在插件检查后启动两次 Editor。核对候选尺寸、目标回滚和重开后的预制体引用，发布 `import.json`。

[客户端启动恢复](../../documents/player-boot.md)用独立 Windows Player 验证五次启动。核对九个检查点的调用顺序、晚到结果、广播响应与销毁后存活数，发布 `boot.json`。

[候选图复核](../../documents/editor-candidate.md)在依赖实验后用两次 Editor 启动核对换稿、来源变化、入库与交付隔离。只发布 `candidate.json`。

[数字内容交付](../../documents/editor-delivery.md)在批量改名后启动两次 Editor。从三个预制体反查依赖，分别检查源文件与导入设置变化，拦截漏交和错绑后发布 `delivery.json`。

[批量改名与引用保持](../../documents/editor-rename.md)在作用域检查后、Android 构建前启动三次 Editor。逐槽核对 GUID，检查冲突零移动、故障逆序恢复和重开后的互换结果，发布 `rename.json`。

[实现替换与作用域隔离](../../documents/player-scopes.md)在资源导入检查后另启 Windows Player，核对正常退出和清理异常，发布 `scopes.json`。

[共享资源与异步取消](../../documents/player-leases.md)在场景检查后另启 Player。两种归还顺序和迟到结果均通过后发布 `leases.json`。

[场景生命周期与状态恢复](../../documents/player-lifecycle.md)在声音检查后另启 Player。核验六次卸载、对象复用和两次回访，发布 `lifecycle.json`。

[声音并发与切场释放](../../documents/player-audio.md)在 NPC 追击后启动独立 Player。两轮暂停顺序、四次场景卸载与两种片段归属均通过后发布 `audio.json`。

[NPC 寻路与目标恢复](../../documents/player-pursuit.md)在角色与相机测试之后启动独立 Player。两轮反向追击均通过后发布 `pursuit.json`。

[角色和相机联动](../../documents/player-motion.md)在结算后启动 D3D11 Player，记录两轮共 120 个位置、240 次像素读回和两次清理。逐步检查通过后发布 `motion.json`。

统一契约位于各仓 `ci/unity-regression.json`；本目录是共享执行器的唯一维护来源。其他模块在工作流中按完整 Demo 提交 SHA 检出本目录，不改变模块自己的 Core 运行时依赖。

## 编辑器阶段交接

Windows 回归启动下一个编辑器前，等待本阶段创建的 AssetImportWorker 与 Unity.DataStore 退出。只检查父进程、创建时间和安装路径均匹配的子进程。日志出现导入进程关闭超时或残留会话时，额外等待 10 秒释放共享状态。等待超时会报告错误，不会强制关闭其他编辑器或跳过用例。

## 执行范围

Demo 的 Windows 端 11 个阶段通过后，同一作业还需完成 [Android ARM64 IL2CPP 开发包构建与检查](../../documents/android-regression.md)。工作机须额外安装 Unity Android 模块和 SDK、NDK、OpenJDK。公开产物包含桌面 `results.json` 和构建 `android.json`，不含 APK、设备标识或原始日志。仅本地显式选择 USB 测试才会操作手机。

| 仓库 | 实际执行 | 当前契约 |
|---|---|---|
| Demo | 固定版本包和 Demo 的 Edit Mode、Config 商店与图标隔离、Audio Play Mode、示例 Bundle、Editor 冒烟与关闭 Domain Reload 的双轮生命周期、Prefab 导入、Windows x64 Mono Player 冒烟和生命周期 | [Demo](../../ci/unity-regression.json) |
| Core | 临时 Unity 宿主以绝对 `file:` 路径加载当前检出的包，运行 Edit Mode | [Core](https://github.com/gonglei007/GGFramework-Core/blob/main/ci/unity-regression.json) |
| GGResource | Edit Mode 和真实资源释放的 Play Mode | [GGResource](https://github.com/gonglei007/GGFramework-GGResource/blob/main/ci/unity-regression.json) |
| GGNetwork | Edit Mode，含默认后端和可选依赖诊断 | [GGNetwork](https://github.com/gonglei007/GGFramework-GGNetwork/blob/main/ci/unity-regression.json) |
| GGUI | 模块 Edit Mode | [GGUI](https://github.com/gonglei007/GGFramework-GGUI/blob/main/ci/unity-regression.json) |
| GGUser | Edit Mode 和 Play Mode，使用本地模拟渠道与网关 | [GGUser](https://github.com/gonglei007/GGFramework-GGUser/blob/main/ci/unity-regression.json) |
| GGRendering | Effects 包的 Edit Mode 与 Windows D3D11 Player 像素和相机检查 | [GGRendering](https://github.com/gonglei007/GGFramework-GGRendering/blob/main/ci/unity-regression.json) |
| GGData | Validation 宿主运行 Config、Persistence 与 SecureStorage 共 40 项 Edit Mode，Windows Player 检查配置切换和存档中断恢复等 5 项 | [GGData](https://github.com/gonglei007/GGFramework-GGData/blob/main/ci/unity-regression.json) |
| GGAudio | 独立宿主的 15 项 Play Mode 测试，覆盖音效复用、音乐暂停续播、临时片段和 WAV | [GGAudio](https://github.com/gonglei007/GGFramework-GGAudio/blob/main/ci/unity-regression.json) |

阈值用于防止空跑和整批用例丢失，新用例可增加数量。报告检查同时核对每个 case 的结果，拒绝任何 Failed / Skipped / Inconclusive。Demo 还必须包含 UI 归属、资源与池销毁、事件退订、迟到结果隔离、监听关闭、重开以及“两次实际退出且设置恢复”的证据，不能只统计 PASS 行。

## 本地复现

Windows、PowerShell 7.2+、Python 3.10+、Git、已为当前用户激活的 Unity **6000.7.0f1**，Demo 还需 Windows Mono 构建支持和匹配的 ToLua 插件。Demo 的生命周期 Editor 使用图形设备，Windows Player 冒烟以 `-batchmode -nographics` 验证逻辑。GGRendering 需启用 Windows x64 Mono 构建支持和可运行 D3D11 窗口的桌面会话。

从 Demo 仓库根运行：

```powershell
./tools/ci/Invoke-UnityRegression.ps1 -RepositoryRoot $PWD `
  -OutputRoot 'D:/ggframework-results/demo-new-run' `
  -PythonExecutable 'C:/Python312/python.exe'
```

其他模块把 `-RepositoryRoot` 改为对应仓库根，使用其工作流固定的共享脚本版本。输出目录必须不存在；旧项目报告和旧构建入口文件会先移动到本轮私有目录，不覆盖历史证据。所有进程有超时，退出码非零、报告未新生成、缺少任一阶段或断言都会失败。Core 和 GGAudio 的临时项目位于输出目录，须放在各自包目录外。测试 GGAudio 时请启用音频。

## CI 触发与 runner 启动

`PR CI Contract` 在 GitHub 托管 Ubuntu runner 上检查契约、证据门禁反向测试和 PowerShell 语法，不执行 Unity。`Unity Regression` 在分支 push 或手动触发时先检查契约，再为**仓库拥有者触发的受信任提交**排队一个实际 Unity job；fork PR 不会直接使用工作站。其他作者提交由拥有者审查后在可信分支推送或手动触发。不要把静态契约通过当成 Unity 已运行。

Demo 的 [首次联调](https://github.com/gonglei007/GGFramework-Demo/actions/runs/51855275472/attempts/1)在 Android 构建时达到作业的 60 分钟上限。[第二次](https://github.com/gonglei007/GGFramework-Demo/actions/runs/51855275472/attempts/2)在 Windows 冷导入时超过 12 分钟。两次均不作为通过证据。当前 Demo 完整作业包含两套依赖组合，作业上限为 235 分钟，单次冷导入上限为 55 分钟。一次性 runner 对 Demo 默认等待 240 分钟，其他仓库仍为 75 分钟。显式传入 `-JobTimeoutMinutes` 时以指定值为准。仅对确认的 Git 网络瞬断重试包导入。导入超时、依赖锁变化或测试失败都终止回归。

每次运行和重试都有独立的 runner 标签。没有常驻 runner 时，实际 Unity 作业会一直排队。八个仓库都可以从已审查的 Demo 检出目录启动本机 runner。各仓工作流仍按固定提交加载测试脚本。

### 默认使用 SSD 和短路径

先运行 `./tools/ci/Start-OneShotRunner.ps1 -ShowPaths` 查看本机目录。预览不会创建目录、访问 GitHub 或注册 runner。确认磁盘空间充足后，替换仓库名、提交和 Python 路径执行以下命令。

```powershell
./tools/ci/Start-OneShotRunner.ps1 `
  -Repository gonglei007/GGFramework-Demo `
  -Commit '<本次 push 的完整 40 位 SHA>' `
  -PythonExecutable 'C:/Python312/python.exe'
```

可在用户主目录创建 `.ggci-location.json`，例如 `{"runnerRoot":"E:/GG67CI","cleanupAfterArchive":true}`。准备好真实目录 `E:/GG67CI`、`upm-cache` 和权限受限的 `archives` 子目录后，用 `-ShowPaths` 核对。本机配置优先于显式 `-RunnerRoot` 和 `-UpmCacheRoot`，旧命令也会使用相同的归档目录。配置的磁盘不可用时启动器会报错，不会回退到系统盘。

所有仓库都应从当前 Demo 主线启动一次性 runner，包括按提交、按 RunId、重跑和使用本地种子的情况。旧检出中的启动器可能不认识配置文件。Demo 在 Unity 导入前检查本次运行编号、尝试序号、实际映射、临时目录、UPM、Gradle 和归档路径，发现冲突会停止。不要从历史检出启动 runner。

Gradle 默认使用根目录下的 `gradle`，也可在同一配置文件中添加 `"gradleUserHome":"E:/Cache/gradle"` 复用同盘的现有目录。直接运行本地导入、桌面、协程、Android 和运行时矩阵脚本时，共享缓存和临时目录同样遵循配置，脚本结束后恢复调用进程的环境。Android 临时检出跟随根目录。手动指定的项目和报告位置由调用者管理，请将本地检出和输出放在配置盘。自动拉取 GitHub 证据并清理实例只适用于一次性 runner。

开启清理后，仅在配置的根目录中处理本次启动的实例。一次性 runner 退出、注销并释放盘符，且工作流成功后，启动器从 GitHub 取回对应尝试的原始证据 ZIP，核对大小和 SHA-256。随后压缩工作区，跳过可再生的 runner 工具、Actions 工具、Unity Library 和 Git 对象缓存。归档按文件逐一核验，整包 SHA-256 写入同名 `.sha256` 文件。原始 ZIP 缺失、归档校验失败、目录仍有注册凭据或盘符占用时保留工作区。私有工作区归档可能包含本地路径和诊断信息，不得公开发布。历史迁移使用 `Save-RunnerWorkspace.ps1 -Full` 全量备份，只有显式加上 `-Cleanup` 才移除原目录。

未配置时，启动器优先选择 `%USERPROFILE%\.ggci`，其次是 `%LOCALAPPDATA%\.ggci`。它通过 Windows 存储命令确认所在物理盘为 SSD，跳过有目录联接或符号链接的默认路径。若两个位置都不符合条件或无法识别介质，启动器会在注册前停止，提示用 `-RunnerRoot` 指定可信的本地目录。

| 用途 | 相对 runner 根目录的位置 | 生命周期 |
|---|---|---|
| Actions 检出、Unity 项目和构建 | `<运行号>-<尝试次数>-<随机串>/work` | 每次独立 |
| 子进程的 `TEMP` 和 `TMP` | 同一实例的 `host-temp` | 每次独立 |
| Unity 包缓存 `UPM_CACHE_ROOT` | `upm-cache` | 同一根目录下的多次运行复用 |

Windows 启动器在注册前通过 `subst` 将本次实例映射到空闲盘符（从 Z 到 F）。例如选中 Z 时，Actions 使用 `Z:\work`，子进程临时目录为 `Z:\host-temp`，Android 隔离检出使用 `RUNNER_TEMP` 下的独立目录。并发作业各用一个盘符。正常结束或捕获异常后，启动器只解除指向自己实例的映射。无可用盘符时，启动器会在注册前报错，请先检查本机映射。

`-ShowPaths` 用 `?` 表示尚未分配的盘符。`UnityProbeLength` 以 GGResource 在 Unity API Updater 中曾经出错的 YamlDotNet DLL 为例，包含 Actions 重复的两层仓库名。该路径现为 213 个字符，启动时若超过 240 个字符则终止。Git 的 longpaths 设置无法消除 Unity 内部的路径限制。

### 自定义目录

未配置本机策略时，已有的 `-RunnerRoot` 用法继续生效，缓存默认跟随根目录。传入 `-UpmCacheRoot` 可单独指定缓存，两项也可组合。显式路径由操作者选择，不限制磁盘类型。下例可以在启动命令中复用同一组参数。

```powershell
$paths = @{ RunnerRoot = 'X:/GGCI'; UpmCacheRoot = 'Y:/Unity Cache' }
./tools/ci/Start-OneShotRunner.ps1 -ShowPaths @paths
# 替换 X、Y 和提交后执行
./tools/ci/Start-OneShotRunner.ps1 @paths -Repository gonglei007/GGFramework-Demo -Commit '<完整 SHA>'
```

选择空间充足的短路径。脚本不会搬迁旧缓存或清除历史工作区，变更根目录后首次运行可能需要重新下载包。启动日志会打印工作目录、临时目录和缓存目录。运行结束时恢复调用进程的环境变量，用户和系统设置保持原样。

### 注册与排查

启动器要求 `gh` 已以仓库拥有者登录，精确核对仓库、SHA、触发者、事件、工作流路径、run attempt 和排队标签。只使用官方下载且 SHA-256 校验通过的 runner；只运行一个 job，不安装 Windows 服务，不复制或上传本机 Unity 许可证。结束后注销 runner，即使失败也执行清理。runner 包、工作目录可保留供排查，不等于服务或注册仍存在。

首次远程 Git 对象传输受限时，可加 `-SeedRepository '<同一仓库的本地检出绝对路径>'`。启动器先核对 origin 与完整 SHA，只复制已提交 Git 对象、不复制工作树或 Library；Actions 仍从规范 GitHub origin 检出该精确提交并清理工作区。

首次引入工作流会由分支 push 启动。合并后 main / master 的新 SHA 会启动另一轮，需要再次提供一次性 runner；重跑失败 workflow 也有新的 attempt 标签。`-RunId` 可以明确指定一个已有 run。启动器不会自动合并，合并前仍须核对当前 PR、评论、所有检查和最新头提交。

不要把该启动器改成接收任意 fork 代码的常驻个人工作站 runner。GitHub 关于公共仓库与工作站 runner 的[信任边界](https://docs.github.com/en/actions/reference/security/secure-use#self-hosted-runners)仍适用；持续无人值守运行应另行准备隔离且已授权的专用环境。

## 证据和失败诊断

每次 job 发布 `unity-regression-<SHA>` artifact，保留 14 天。公共 `results.json` 包含准确提交、Unity / OS 环境、阶段时间与退出码、逐项 NUnit 结果、集成断言、原始报告 SHA-256 和构建产物摘要。Step Summary 给出结果；失败发布 `failure.json` 和筛选后的编译 / 断言诊断。完整 Unity 日志及包含机器 / 授权信息的 XML 留在 runner 私有临时目录，**不公开上传**；runner 可能在 job 结束后清理临时目录。

通过以下检查定位结果：

```powershell
gh pr checks <PR号> -R gonglei007/GGFramework-Demo
gh run view <run-id> -R gonglei007/GGFramework-Demo
gh run download <run-id> -R gonglei007/GGFramework-Demo -n unity-regression-<SHA> -D ./ci-evidence
```

本 CI 不验收鼠标 / 键盘逐项操作、视觉、全量 CPU / GPU 内存泄漏、共享同名资产多业务拥有者、所有异步竞态、移动 / IL2CPP / WebGL、真实渠道支付、远程热更新发布。资源 PlayMode 测试不初始化 Loxodon，不把显式独占组清理外推为安全清理其他拥有者。

## 维护契约

新增阶段或必要清理断言时同时改契约与报告检查器，不能为了让失败变绿降低阈值或删除 required evidence。修改共享脚本先在 Demo PR 通过本地与真实 CI，再由各模块的独立 PR 更新固定 SHA；Core 标签及其他运行时依赖保持各自锁定。新工作流名称可供分支保护配置，但本次不改各源仓原有保护策略；知识库原有 17 项必需检查保持不变。

### 跨版本持久化复验

仅使用一次性检出，关闭该副本的 Unity 编辑器。依次切换至 1b265e7、0bd0476、1b265e7、0bd0476 和 695c62e，保留 Library 和专用测试目录。首次按 CI 的 sample-bundles 阶段生成样例包。使用候选版工具路径依次执行下列命令，阶段为 baseline、upgrade、rollback、reupgrade、current，revision 填入对应完整提交。

    python verify_upgrade_state.py --isolated-project <副本/unity_project> --editor <Unity.exe> --storage <专用目录> --phase <阶段> --revision <完整提交>

脚本在隔离工程的下载和保护冒烟场景中插入检查，为重启后的模拟服务器启用首次 Range 应答，运行后恢复三个测试源文件。每阶段启动独立 Editor 进程。首次中断下载并保留未确认的 v2，升级后校验断点续传并另建撤回场景，回退和恢复时验证只允许 v1。目录含临时公开校验配置和测试资源，不能指向真实业务数据。这组补充结果与未插桩的 11 阶段回归分别统计。

### 命中特效冷启动检查

Editor 和 Windows Player 均检查真实 Prefab。ShowcaseHit 在第 0 秒只发射一次，根粒子寿命为 0.5525 至 0.85 秒，默认 1.5 秒后回池。异步加载完成时立即检查播放状态。若引擎尚未模拟首帧，探针对当前实例推进 1/60 秒，不重启、不注入粒子。日志中的 `[Hit probe]` 记录帧号、模拟时间和粒子数，零粒子立即失败。

第二次播放完全由引擎驱动，特意等到实例自动回池后再读粒子数，验证晚到的观察者只能看到已回池实例的空粒子列表。原有的提前停止、过期句柄、并发、卸载、取消和短时播放检查仍启用。排查冷启动时使用独立检出和空 Library，并保留阶段日志与 15 秒等待限制。

批处理冒烟在场景打开前等待编辑器首批 `delayCall`，让菜单注册、索引初始化与 Play Mode 重载分开。`[SmokeEditorReady] pendingMs` 计入原有 600 秒进入预算，`[SmokeInitialization] playModeMs` 已包含这段等待。进入后仍按真实帧和断言计时，不移除 GameView、GPU 或回调检查。交互式菜单继续直接启动。

Windows 的一次性 Runner 与慢盘整包耐久使用同一用户本地目录下的 `GGFramework/unity-endurance.lock`。普通 Runner 共享读句柄，整包耐久独占句柄并跨越包间空档。互斥等待上限两小时，随后仍须重新核对排队作业、提交和权限。退出时系统关闭句柄，保留空文件无需清理。旧脚本、其他用户及直接启动的 Unity 不受此锁保护。可运行 `./tools/ci/Test-UnityBuildSlot.ps1` 检查双向排斥与退出释放。

Win64 与 Android 的 `Initialize-DemoPackages.ps1` 仅对预导入子进程追加 Git 的 `http.postBuffer=1048576`，避免多路 HTTPS 拉取沿用大缓冲。父进程的配置项与数量在成功和启动失败时均还原。没有修改 Git 全局配置、推送或 Player 运行环境。

Win64 预导入和桌面回归仅为 Demo 的 Unity Editor 子进程设置 `UNITY_THISISABUILDMACHINE=1`。Unity Ads 4.16.4 的 `MobileDependencyResolverInstallerUnity` 读取此标记后跳过自动下载与导入，避免在 Play Mode 中重编译并中断协程。启动成功或抛错均恢复原值。其他仓库、Windows Player、交互式 Editor 和独立 Android 构建的环境不变。此项不验证移动广告或渠道 SDK。

Android 耐久调用方可通过 `Invoke-AndroidRegression.ps1 -BeforeBuild` 传入容量检查脚本块。它在包导入结束后、启动 Android 构建进程前运行。检查抛错时停止，保留失败证据。常规 CI 不传此参数。

### 冷导入与下载失败复核

冷导入日志按共享读写方式打开，允许写入方继续工作。独占锁最多尝试 6 次，累计等待 2.25 秒。无法读取时保留 Unity 的退出码与超时状态，按未确认释放处理。只有当前尝试缺少 Git 包且有瞬时网络错误证据时才允许重试导入。不会重跑构建或测试。

慢流用例要求一次传输跨过 5 秒空闲窗口，刻意停滞和总时限用例仍单独断言失败。调查时对照 `[TransferTiming]` 的发送量、客户端进度、最大写间隔和请求次数，区分服务端停顿与客户端进度延迟。

工作流失败时，在 Actions 清理临时目录前生成 `failure-context.json`。该摘要只收录固定日志名、阶段、数字、哈希和预设标记。启用本机归档时，原始日志存入受限的 `<run>-<attempt>-failure.zip`，校验内容和 ZIP 摘要后生成同名 `.sha256`。日志被独占时摘要标记为不可读。原始日志可能含路径和本机信息，不应公开。启动器还会校验并保存 GitHub 发布的证据包，失败作业始终保留工作区和失败状态。若 Runner 断电或被强制终止，失败步骤可能没有机会运行。
