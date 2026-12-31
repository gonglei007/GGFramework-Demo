# 体验大厅验收记录

2026-12-22 [热更新本地预览回归](hot-release.md) 通过 EditMode 267 项、Editor 冒烟 151 项和 Windows Player 冒烟 150 项。两个冒烟报告均含 11 项新增检查。

## I6-02 星轨续玩

2026-12-31，Unity 6000.7.0f1，[Demo 8f43401](https://github.com/gonglei007/GGFramework-Demo/commit/8f434014530a2a41257b7bf2a98fbf505fe91270)。使用独立克隆，从默认启动场景交接到晴空港。Git 包按锁文件核对对象后通过本机镜像导入，包清单和锁文件未变。[操作指南](star-flight.md#断线续玩与换号) · [续玩测试](../unity_project/Assets/FrameworkShowcase/StarContinuityVerification.cs) · [跨进程脚本](../tools/ci/Invoke-StarFlightRegression.ps1)

### 默认桌面回归

修正换号界面异常类型引用后，首次完整运行在 Editor 热更新冒烟的表格 ZIP 安装阶段超时。当时尚未执行闯关测试。相同提交保留原看门狗阈值重新执行，ZIP 安装及 132 项热更新检查通过，超时未复现，根因未确定。

复跑 11/11 阶段通过。Edit Mode 351/351，Play Mode 15/15，工具测试 105/105。Editor 生命周期 3 轮各 44 项，Windows 开发版生命周期 44 项、UGUI 14 项。原有模块冒烟入口保留。

| 报告 | Editor | Windows 开发版 |
| --- | ---: | ---: |
| 冒烟 | 297 | 296 |
| 启动与运行期 | 196/196 | 196/196 |
| 其中 `Star flight` | 16/16 | 16/16 |
| 其中 `Star continuity` | 13/13 | 13/13 |

| 新增断言 | 验证内容 |
| --- | --- |
| 1–4 | 大厅持有 5 个预加载资源和 1 份有效订阅。真实回环断线后资料请求返回一次 503，等待期间不计时、不接受点击、保留目标。验证会话、重新订阅并补拉后继续同一局。新连接一次推送不改变本局命中。 |
| 5–6 | 续玩胜利保存 A 的成绩并释放目标。连续 8 轮第二关超时、重试、获胜、回大厅，核对原图标副本、音频与反馈组件释放，结算窗口关闭，目标持有 0，共享徽标 3，账号卡与页面卡各 1，预加载 5，金币订阅和有效网络订阅各 1，订阅请求数不增加。 |
| 7–10 | 在第一次重试等待时切到 B，交付旧连接迟到的状态与推送。旧订阅归零，B 保持单订阅、初始无解锁，独立写档，未生成离线档。 |
| 11–13 | 结算时换回 A，窗口关闭，A 保留最高分与第三关入口，中途退出的一局未写入胜利。销毁大厅后事件与网络订阅清零，资源组释放。 |

### 独立进程与诊断裁剪

[复验命令](../tools/ci/README.md#星轨挑战跨进程回归)在默认与裁剪组合分别运行。每行三个不同进程依次写入第一关成绩、重启读取并重试第二关、执行联机测试，共 12/12 个进程正常退出。四组均从独立空目录开始，第一关写入 1050 分，重开后第一关仍为 1050 分，第二关超时重试后为 1630 分。联机操作没有改写离线成绩。

| 组合 | 写档 PID | 重开 PID | 联机 PID | 联机断言 |
| --- | ---: | ---: | ---: | ---: |
| Editor 默认 | 60004 | 37368 | 59768 | 13/13 |
| Windows 默认 | 56872 | 64256 | 65548 | 13/13 |
| Editor 无诊断 | 47228 | 21968 | 63936 | 13/13 |
| Windows 无诊断 | 57484 | 7768 | 56384 | 13/13 |

每个进程核对诊断类型。另读取两份 Windows `Assembly-CSharp.dll` 元数据，定义 `GG_DEMO_NO_DIAGNOSTICS` 后未编入 RuntimePanel、RuntimeSnapshot 和 RuntimeFault，仍包含 StarRound、StarProgress 和 StarResultWindow。裁剪组合只执行闯关专项。以上为本地回环与批处理验证，未执行真机切网、远端 Actions 或无 CsAsync 组合，未复核可见画面与听感。

## I6-01 星轨挑战

2026-12-31，Unity 6000.7.0f1，[Demo fff7587](https://github.com/gonglei007/GGFramework-Demo/commit/fff7587ea07eae74e34a87c67a628ac0a8bead22)。从独立克隆测试默认离线启动，按锁文件核对 Git 对象后通过本机镜像导入，包清单和锁文件未变。[玩法和配置](star-flight.md) · [断言代码](../unity_project/Assets/FrameworkShowcase/StarFlightVerification.cs)

本地桌面回归通过 11/11 阶段，Edit Mode 351/351、Play Mode 15/15，工具测试 105/105。Editor 生命周期 3 轮各 44 项，Windows 开发版生命周期 44 项、UGUI 14 项。

| 报告 | Editor | Windows 开发版 |
| --- | ---: | ---: |
| 冒烟 | 297 | 296 |
| 启动与运行期 | 183/183 | 183/183 |
| 其中 `Star flight` | 16/16 | 16/16 |

两端分别按断言名称核对。以下 16 项均计入启动报告。

| 序号 | 通过条件 |
| --- | --- |
| 1–4 | 默认大厅显示三关且锁住未达成的关卡。拒绝非法目标数。取消后迟到加载不能覆盖新一局或多持有目标。打开诊断暂停计时、阻止点击且持有数不变。 |
| 5–8 | 点空扣 1 秒且不得分。超时显示当前页面所属的 GGUI 结算，不写档且持有归零。重试关闭结算并重置本局。命中圆心得 150 分，GGRendering 脉冲生效且 GGAudio 接受播放请求。 |
| 9–12 | 胜利只结算一次并释放图标与音频。重新读取存档只解锁下一关。第二关载入正确的目标与规则。第三关达标后有成绩和结算。 |
| 13–16 | 返回晴空港关闭窗口并清空持有。低分重玩保留最高分和后续关卡记录。中途退出释放作用域且无结算。损坏的存档保留原文并阻止开局。 |

Windows 启动阶段使用 `-nographics`。同一构建另跑 D3D11 的 `--showcase-skyport --showcase-route-only`，闯关 16 项和原有航标顺序、模块往返、单次奖励检查均通过。隐藏窗口和批处理取图在启动页检测到空白帧，未采纳截图。回归驱动同一命中判定，未验证实际鼠标操作、可见画面或扬声器输出。

本轮使用临时存档完成同进程重读，I6-02 的跨进程读档、联机中断续玩、换号与多轮清理仍待验。未运行 Android、无 CsAsync 组合或远端 Actions。

## I5-02 故障注入

2026-12-31，Unity 6000.7.0f1，[Demo 116e17a](https://github.com/gonglei007/GGFramework-Demo/commit/116e17a80d552b38a30cf730529a0e6c40a9c570)，独立克隆。依照 UPM 锁文件核对 Git 对象，使用进程内配置的本机镜像导入。包清单和锁文件未变。[面板操作](runtime-diagnostics.md#开发版故障演练) · [测试代码](../unity_project/Assets/FrameworkShowcase/RuntimeFaultVerification.cs)

独立克隆桌面回归 11/11 阶段通过。Edit Mode 351/351、Play Mode 15/15。Editor 生命周期 3 轮各 44 项，Player 生命周期 44 项，UGUI 14 项。工具测试 105/105。以下诊断项已计入总数。

| 报告 | Editor | Windows 开发版 |
| --- | ---: | ---: |
| 冒烟（含 8 条只读诊断） | 297 | 296 |
| 启动与运行期（含 6 条只读诊断） | 167/167 | 167/167 |
| 其中 `Fault panel` | 12/12 | 12/12 |

首次 Editor 冒烟在首个业务检查之前超时，播放模式切换期间出现约 258 秒的更新间隔。单独复测启动时同一阶段又超时。已把域重载与播放准备单独限时 600 秒，业务首段仍为 100 秒，后续进度续期和热更上限不变。新增 Edit Mode 测试覆盖慢启动、等待到期和迟到进度。第一次分段计时后，证据校验器拒绝了更名的首段。恢复 `play-mode → core` 字段后重新跑完所有阶段，23 条计时记录通过原有校验。最终 Editor 冒烟、启动分别等待 5.16 秒、10.94 秒进入播放，启动业务耗时 73.16 秒。

| 启动报告中的 `Fault panel` | 复测内容 |
| --- | --- |
| 1–2 | 离线时拒绝联机操作，冻结时不能发起演练 |
| 3–4 | 正在演练时拒绝第二项。关闭后归还名额，重新打开不回填旧结果 |
| 5–6 | 超时一次、迟到一次，重读成功。缺失重试使用独立组，原配置引用仍为 1，释放后旧副本销毁 |
| 7–8 | 一次 503 对应两次读取、一次恢复重试。随后凭据过期触发一次 401 和一次刷新，不额外登录，恢复重试归零 |
| 9–10 | 断线后补回两条共 5 分，仅一个有效订阅。检查消息与演练结果中无凭据、票据和轮换后的旧授权值 |
| 11–12 | 刷新中关闭面板，再打开看不到旧结果。大厅恢复继续，推送只加 1 分，关闭状态拒绝注入 |

[正式构建隔离](runtime-diagnostics.md#正式构建隔离)单独核对 Windows Mono 的两份 `Assembly-CSharp.dll`。[构建检查](../tools/ci/check_fault_build.py)核对了 34 个方法、类型、操作文本及启动参数标记。开发版全有，非开发版全无，两版均保留只读面板。此项验证编译产物，不代表正式版联机或真机验收。

本次为本机桌面验证，未执行远端 CI、无 CsAsync 的 Unity 组合、Android APK 或真机验证。

## I5-01 运行诊断

2026-12-31，Unity 6000.7.0f1，在独立克隆中验证 [Demo d035bba](https://github.com/gonglei007/GGFramework-Demo/commit/d035bbaef01078d3883eba824062308bb522b653)。使用进程级 Git 镜像按锁文件解析全部 27 个 Git 依赖。原 UPM 版本未变。[体验步骤与计数说明](runtime-diagnostics.md)

| 检查 | Editor | Windows Player |
| --- | ---: | ---: |
| 冒烟总数 | 297 | 296 |
| 其中运行诊断 | 8/8 | 8/8 |
| 启动与运行期 | 155/155 | 155/155 |
| 其中运行诊断 | 6/6 | 6/6 |

本地桌面共 11/11 阶段。Edit Mode 350/350、Play Mode 15/15。Editor 生命周期三轮各 44 项，Player 生命周期 44 项、独立 UGUI 14 项。工具测试 105/105，含带包与协程回退两份断言合约的核对。以下 14 项已计入上表。

| 断言所在报告 | 验证内容 |
| --- | --- |
| 冒烟 1–2 | 检查快照字段类型，连续读取 32 次仍只有两份配置持有。冻结后释放最后一份，旧快照保留数字 2，当前读数归零，实际对象销毁 |
| 冒烟 3–4 | 双组先释放 lobby，room 独立持有共享资源。退出商店后图标持有归零，原副本销毁 |
| 冒烟 5–6 | GGUI 显示 Home → Inventory，Details 归属 Inventory。返回后只剩 Home，旧页面卡片销毁，共享徽标仍有三份持有 |
| 冒烟 7–8 | 503 手动重试一次，状态码和业务码均为 503。下一次独立请求成功，重试次数归零 |
| 启动 1–2 | 暂停预加载时持有数为 2。冻结后触发已知的交接释放异常，退出仍清空快照和资源 |
| 运行期 3–4 | 挂起时仍可读三模块和五份交接资源。取消候选后已进入的场景保留五份持有，候选两份归零 |
| 运行期 5–6 | 瞬时 503 触发一次资料重试。切换账号清除冻结快照、窗口和场景，新会话从 Home 开始 |

Windows 专项另在第二个克隆中验证。[云海航线脚本](../unity_project/Assets/FrameworkShowcase/SkyportVerification.cs)先检查商店交接 V2，再切换到 V1 试购。试射场改在进入时预选已装备的特效。隐藏窗口会跳过 `OnGUI`，首次截图检查在启动页拒绝空白帧。D3D11 路径测试使用 `--showcase-skyport --showcase-route-only`，在无重绘时显式采样，核对启动状态、装备详情窗口、切场持有、取消时的冻结快照和恢复刷新。诊断、航行、整备和大厅交接四组检查均通过。该专项不计入 11 阶段，实际画面与点击交互仍待可见窗口复核。

本次未执行远端 CI、无 CsAsync 的 Unity 构建、Android APK 或真机检查。Editor 日志沿用此前记录的 `UnityEditor.Search.SearchDatabase` 索引异常，未阻断回归。

## I4-03 资源与商店同版

2026-12-31，Windows / Unity 6000.7.0f1，独立克隆 [Demo 7f98102](https://github.com/gonglei007/GGFramework-Demo/commit/7f9810249fe79022d4b4b102a3eb87d725d977a2)。沿用 [preview.13 标签依赖](https://github.com/gonglei007/GGFramework-Demo/blob/1953d9bc0dc58f18b8ec80686123ce23576f7bba/unity_project/Packages/packages-lock.json)，用进程级 Git 镜像按锁定提交解析 27 个依赖。锁文件未变。以下记录本地桌面回归。

| 检查 | 结果 |
| --- | --- |
| 工具与发布配置 | 105/105。v1 和 v2 的 `shop.json` 与 I2 源文件逐字节一致，清单长度、摘要均匹配 |
| 完整桌面回归 | 11/11 阶段，Edit Mode 350/350、Play Mode 15/15 |
| 冒烟 | Editor 289 项、Windows Player 288 项，各含 126 条 `Release` 断言，新增 `Release shop` 各 8/8 |
| 启动与运行期 | 两端各 149/149，含更新编排 13 项。正常交接 V2，拒绝损坏 v3 后交接 V1。跳过可选预加载后打开商店仍读 V2 |
| Windows 续传 | 首进程留下 262144 字节，第二进程按 `bytes=262144-` 取剩余部分，核对交接的 V2 商品 |
| Windows 激活中断 | 另起八个进程。七个正常退出，`shop-prepare` 在候选完整、旧指针仍有效时由父脚本强制结束。后继进程先离线读回 v1，确认残留候选清除后再升级 |

[八步检查](hot-release.md#i4-03-资源与商店同版)覆盖零可用空间、传输时篡改商店文件、清单正确但商店版本错误、商品引用无效、准备后中断、恢复并完成 v2、重开 v2 后移走商店文件、离线恢复 v1。每次核对真实 Bundle 文本、奖励表、Lua 调用及 `kit` 价格。v1 对应 10、7、20，v2 对应 20、14、65。普通冒烟用取消模拟中断，强退单独由 [PowerShell 脚本](../tools/ci/Invoke-UpdateRestart.ps1)验证，不累加阶段数。

Editor 日志仍出现 [I4-01](#i4-01-下载计划与空间预算) 同样的 `UnityEditor.Search.SearchDatabase` 启动索引异常，未阻断验收。空间不足通过注入余量模拟。此次未跑 Android APK、Android 真机低存储与强杀、无 CsAsync 组合或独立 HybridCLR 矩阵。

## I4-01 下载计划与空间预算

2026-12-31，Windows / Unity 6000.7.0f1，独立克隆 [Demo a913cf0](https://github.com/gonglei007/GGFramework-Demo/commit/a913cf027e555b963a0c38f3e320af4166bd4ac3) 和 [GGResource 4330403](https://github.com/gonglei007/GGFramework-GGResource/commit/433040337f372fe7bf672358ac9ce472fbc7a6da)。发布前用临时 Git 镜像按完整提交解析依赖，未改成工程路径。以下为本地完整桌面回归，保留下方 preview.12 的远端历史记录。

| 项目 | 结果 |
| --- | --- |
| 工具测试 | GGResource 44/44，Demo 103/103 |
| Unity 桌面 | 11/11 阶段通过。Edit Mode 350 项（含 3 项计划测试），Play Mode 15 项 |
| 冒烟 | Editor 280 项、Windows Player 279 项，两端各含 117 条 `Release` 断言 |
| 启动与运行期 | 两端各 149/149，含 13 条 `Update` 断言，确认计划摘要随成功交接传入大厅 |

[回环测试](../unity_project/Assets/FrameworkShowcase/HotUpdate/ReleaseExercise.Downloads.cs)在两端各新增 8 条断言。

1. 按清单识别新增、修改、移除和未变，修改也可以命中已校验缓存。
2. 两个别名只传 24 字节，新目录计 128 字节，加暂存和 8 字节测试预留共需 160 字节。
3. 拒绝计划后不清理旧目录，也不请求新载荷。
4. 只清理自有退役目录。清理后若实测仍差 1 字节，保留 v1、v2 和外部目录，停止传输。
5. 确认期间可用空间下降，复查后阻止下载。
6. 空间恰好够用时提交 v3。新目录移除旧路径，回滚 v2 后原文件仍在。
7. 续传只预算剩余前缀增长，安装副本仍按全长计算。
8. 差分压缩包单列下载量，暂存计入压缩包与解压对象。

本轮未跑 Android、无 CsAsync 组合和独立 HybridCLR 矩阵。模拟余量不代替真机低存储与强杀测试。跨进程故障后资源与 I2 配置同版检查留给 I4-03。[体验入口](hot-release.md#i4-01-下载前计划)

## f6bb8c9 远端验收

2026-12-30，[Unity Regression · main · f6bb8c9](https://github.com/gonglei007/GGFramework-Demo/actions/runs/52763531967) 在 Windows / Unity 6000.7.0f1 通过。热更新依赖沿用 [cd13166 的锁文件](https://github.com/gonglei007/GGFramework-Demo/blob/cd13166904894c29d53fd588a9c4919b4b09fb41/unity_project/Packages/packages-lock.json)，对应 [GGResource 26d6029](https://github.com/gonglei007/GGFramework-GGResource/commit/26d6029806ea2dcaa7d2e594a51c9f4e64e882c0) 的 preview.12。前一次 [cd13166 工作流](https://github.com/gonglei007/GGFramework-Demo/actions/runs/52762963126)已取消，以下只统计 f6bb8c9。

| CI 报告 | 阶段 | Editor 冒烟 | Windows Player 冒烟 | 启动与运行期（Editor / Player） |
| --- | ---: | ---: | ---: | --- |
| `results.json` · 安装 CsAsync | 11/11 | 272/272 | 271/271 | 148/148 · 148/148 |
| `coroutine-results.json` · 移除 CsAsync | 6/6 | 272/272 | 271/271 | 142/142 · 142/142 |

主流程另通过 Edit Mode 347 项、Play Mode 15 项。两种组合的四份冒烟报告各含 109 条 `Release` 断言，已计入冒烟总数。工具测试通过 102 项。[运行时矩阵](../tools/runtime-matrix/README.md#f6bb8c9-远端运行时矩阵)另验纯资源与 HybridCLR 的独立进程，未计入上述阶段数。

两种后端各通过一次双进程续传。首进程中断时保留 v1 和 262144 字节，次进程发出 `Range: bytes=262144-`，只接收余下 262144 字节并激活 v2。四份启动报告各含 12 条 `Update` 断言，覆盖已校验文件复用、摘要变化或源站忽略 Range 时重下、取消和立即重试等。

### f6bb8c9 云海航线启动

**远端自动化**　默认入口先进入 ClientStartup。离线跳过认证，更新失败可用 v1 进入大厅。联机正常激活 v2 后，大厅接收预加载资源和 GGUser 会话，随后卸载启动场景。D3D11 Player 的 `boot.json` 另记录 9 个检查点。

| 检查点 | 观察结果 |
| --- | --- |
| `invalid`、`rollback` | 无效配置在第一步停止。大厅初始化失败时依次释放大厅、会话、配置。 |
| `waiting`、`cancel`、`ready`、`late` | 等待会话时取消并重试，只有新尝试交接一次。旧会话迟到后释放，不覆盖大厅。 |
| `exit`、`closing`、`closed` | 正常离开和启动中关闭两条路径最终都没有残留对象或监听。 |

**同构建补验**　另取本次 runner 的 Windows Player 副本，核对可执行文件、`UnityPlayer.dll` 和 `Assembly-CSharp.dll` 的哈希一致后，用可见 D3D11 窗口（1280 × 720）运行 [`--showcase-skyport`](https://github.com/gonglei007/GGFramework-Demo/blob/f6bb8c93580f860068c8794789a9f5b84b61a239/unity_project/Assets/FrameworkShowcase/SkyportVerification.cs)。共保存 13 张非空画面，`Skyport`、`Outfitter`、`Voyage` 三组检查均通过。这次补验独立于 Actions 计数。

从出发页离线进入晴空港（v2，0/3），乱序或重复点亮信标不推进进度。进入商店、背包和装备，再验证航行取消与失败回滚。完成航线后往返模块仍为 3/3，奖励只发一次（金币 +1），结束会话后清理完成。

### f6bb8c9 Android APK 检查

`android.json` 记录 ARM64 IL2CPP 开发包签名通过，大小 52,130,808 字节。核对了 96 项测试资源、元数据和 `libtolua.so`、`libggreward.so`。另两个独立 APK 通过原生库隔离检查，见[三包摘要](../tools/runtime-matrix/README.md#f6bb8c9-远端运行时矩阵)。

`deviceRun.result = NotRun`。仍需在真机上安装、冷启动云海航线并验证热更新代码执行、离线重启、强杀后恢复及回滚。另按[真机步骤](android-regression.md#i3-03-真机切后台与切网)分别验证切后台和切网，记录设备及网络证据。

## 启动热更新双路径与跨进程验收

2026-12-30 在两个独立克隆中以 `9023cce` 加本批改动运行 Unity 6000.7.0f1。本次本地专项选取样例资源打包、Editor 启动、Windows Player 构建和 Player 启动四个阶段。两组都另外执行了[双进程续传](../tools/ci/Invoke-UpdateRestart.ps1)，并核对 Editor 和 Player 程序集。完整桌面 CI 与 Android 真机结果另记。

| 组合 | 专项阶段 | Editor 启动与运行期 | Windows Player 启动与运行期 | 断流退出 → 重开续传 |
|---|---|---|---|---|
| CsAsync `unity-v0.1.0-preview.1` | 4/4 | 148/148 | 148/148 | v1 → v2 通过 |
| 移除包后使用 Unity 协程 | 4/4 | 142/142 | 142/142 | v1 → v2 通过 |

四份报告各含 [12 项更新编排断言](client-startup-showcase.md#自动验证)，每项恰好一次。统一调度器名称后，142 条公共断言一致。损坏候选版本仍回滚到可读的 v1。两组各启动两个独立 Player，首进程保留 262144 字节和 v1，次进程请求 `bytes=262144-`，只接收剩余 262144 字节，复用已校验的表文件并将 v2 交给大厅。

## 异步任务管理双路径验收

2026-12-29 在两个独立克隆中，以 `2d6d6a3` 加本批改动运行 Unity 6000.7.0f1 [桌面回归](../tools/ci/README.md#csasync-双路径回归)。一份保留 CsAsync `unity-v0.1.0-preview.1`，另一份在首次导入前移除该包并生成协程清单。核对了两端实际程序集和源码，协程工程没有 CsAsync 及其适配程序集。[监控面板与手动步骤](client-startup-showcase.md#异步任务监控)

| 本地组合 | 阶段 | Editor 冒烟 | Windows Player 冒烟 | Editor 启动与运行期 | Windows Player 启动与运行期 |
|---|---|---|---|---|---|
| CsAsync | 11/11 | 271 | 270 | 136/136 | 136/136 |
| Unity 协程 | 6/6 | 271 | 270 | 130/130 | 130/130 |

四份启动报告各含 [15 条任务管理断言](cross-module-regression.md#异步任务预算回归)、12 条大厅预加载和 12 条切场断言，每条都恰好通过一次。统一调度器名称后，130 条公共断言一致。带包多出的 6 条验证串行启动与专用编排页面。

- 三个批次用真实纹理读取竞争 4 个名额。已开始的任务继续运行，放行一个名额后关键任务先执行。取消排队批次不影响另外两批完成。
- 商店部分图标交付后超时，已持有的资源和等待中的句柄全部归还。执行中取消、超时重试和销毁宿主后，旧结果不会写入新批次。
- 每端每种组合跑 32 轮混合并发，每轮三批共 15 项，累计 480 次模拟读取。每轮结束时活动批次、占用和等待均归零，历史限制为 24 批。

首轮使用未暂存的候选代码，触发回归脚本末尾的 Git 差异检查。核对源码指纹后，在两个验收克隆内分别记录候选快照并重新执行全部阶段，上表取自复跑结果。Editor 日志仍有旧版也出现过的 `UnityEditor.Search.SearchDatabase` 索引异常，未阻断回归。本次范围为本地桌面验证，未运行 Android 真机。

### e34e735 远端验收

2026-12-29（北京时间），`main` 上的 [Demo e34e735](https://github.com/gonglei007/GGFramework-Demo/commit/e34e735d4865d585f87482974d6fd1e5d5986435) 在 Unity 6000.7.0f1 上通过 [GitHub Actions 第 2 次运行](https://github.com/gonglei007/GGFramework-Demo/actions/runs/52512691365/attempts/2)。第 1 次运行在等待同分支并发名额时被取消，尚未创建 Unity 作业。下表取自第 2 次运行的 [Windows 作业](https://github.com/gonglei007/GGFramework-Demo/actions/runs/52512691365/job/162516730077)上传的[验收包](https://github.com/gonglei007/GGFramework-Demo/actions/runs/52512691365/artifacts/18150324340)。

| 远端组合 | 桌面阶段 | Editor 冒烟 | Windows Player 冒烟 | Editor 启动与运行期 | Windows Player 启动与运行期 |
|---|---|---|---|---|---|
| CsAsync `unity-v0.1.0-preview.1` | 11/11 | 271 | 270 | 136/136 | 136/136 |
| 无包 · Unity 协程 | 6/6 | 271 | 270 | 130/130 | 130/130 |

带包组合另通过 Edit Mode 331/331、音频 Play Mode 15/15。按[完整清单](https://github.com/gonglei007/GGFramework-Demo/blob/e34e735d4865d585f87482974d6fd1e5d5986435/ci/unity-regression.json)和[协程清单生成规则](https://github.com/gonglei007/GGFramework-Demo/blob/e34e735d4865d585f87482974d6fd1e5d5986435/tools/ci/csasync_profile.py)核对 `results.json` 与 `coroutine-results.json`，统一调度器名称后，四份启动报告的 130 条公共断言一致。带包多出的 6 条只验证 CsAsync 专用串行启动和编排页面。

#### e34e735 任务管理断言

四份报告中的 [15 条 `Tasks` 断言](https://github.com/gonglei007/GGFramework-Demo/blob/e34e735d4865d585f87482974d6fd1e5d5986435/unity_project/Assets/FrameworkShowcase/FrameworkShowcase.TaskVerification.cs#L38-L168)均为 **15/15**，每条恰好通过一次。下表按源码顺序列出结果。[监控面板复现步骤](client-startup-showcase.md#异步任务监控)

| 序号 | 检查项 | 通过时的观察结果 |
|---|---|---|
| 1 | 全局预算 | 三批真实纹理读取共享 4 个名额。后台图标先占满 4 个，余下 2 项排队，页面和切场尚未开始。 |
| 2 | 关键任务优先 | 放行 1 项图标后，关键切场先于普通页面获得空位。其余读取继续执行，全局占用仍为 4。 |
| 3 | 取消排队批次 | 普通页面启动 0 项，图标和切场分别完成 6 项和 2 项。 |
| 4 | 退出监控面板 | 离开页面后演练整体取消，活动批次、占用和等待均归零。 |
| 5 | 同步重复回调 | 8 项各完成一次，另记 8 次重复回调，并发峰值不超过 2。 |
| 6 | 读取抛出异常 | 串行批次只启动首项，保留原始异常，后续项停止排队。 |
| 7 | 提前取消 | 提交前已取消的令牌使批次直接结束，未发出读取。 |
| 8 | 排队超时 | 等待全局名额的批次超时，启动 0 项，原批次仍占用 4 个名额。 |
| 9 | 同级顺序 | 同优先级的两项按申请顺序 1、2 执行。 |
| 10 | 执行中取消 | 已完成 1 项，后续 3 次迟到回调均被忽略，名额只归还一次。 |
| 11 | 超时后重试 | 新旧批次编号不同。旧批次记录 1 次迟到、完成 0 项，新批次完成 1 项。 |
| 12 | 商店超时释放 | 交付首个图标后暂留至超时，图标、已持有及等待中的句柄全部清空，首项引用计数归零。 |
| 13 | 销毁宿主 | 首项运行时销毁宿主，其余两项未启动，预算恢复空闲。 |
| 14 | 混合并发压力 | 每份报告完成 32 轮、480 次模拟读取，未超出全局或批次上限。 |
| 15 | 历史记录上限 | 仅保留最近 24 批，最早的演练记录已淘汰，保留的历史记录已结束。 |

**[32 轮压力测试](https://github.com/gonglei007/GGFramework-Demo/blob/e34e735d4865d585f87482974d6fd1e5d5986435/unity_project/Assets/FrameworkShowcase/FrameworkShowcase.TaskVerification.cs#L139-L168)** 在每种组合的 Editor 和 Windows Player 中各执行一次。每轮同时提交三批，批次并发上限分别为 1、2、4，每批 5 项。每次启动读取时检查全局占用与批次并发，每轮结束时检查活动批次、已占名额和等待队列均为 0。每次测试共 `32 × 3 × 5 = 480` 次模拟读取，[共享预算](https://github.com/gonglei007/GGFramework-Demo/blob/e34e735d4865d585f87482974d6fd1e5d5986435/unity_project/Assets/FrameworkShowcase/BatchBudget.cs)记录的全局峰值为 4。

#### e34e735 Android APK 检查

`android.json` 记录的 Android ARM64（`arm64-v8a`）IL2CPP 开发包构建成功。96 项测试资源、IL2CPP 元数据、ToLua 与 `libggreward.so` 原生库导出和 APK 签名均通过[构建检查](https://github.com/gonglei007/GGFramework-Demo/blob/e34e735d4865d585f87482974d6fd1e5d5986435/tools/ci/android_regression.py)。APK 共 44,406,052 字节，SHA-256 为 `16f602d8c8a37032ace00d9ce94b6566f65731589eab758268db4ac3cb02ddd4`。

`deviceRun.result` 为 `NotRun`。本次未在 Android 真机运行任务管理或压力测试，[切后台和切网](android-regression.md#i3-03-真机切后台与切网)仍待验。

## 场景资源预加载双路径验收

2026-12-29 在两个独立克隆上使用 Unity 6000.7.0f1 运行[桌面回归](../tools/ci/README.md#csasync-双路径回归)。验证基线为 `fe0f5c6` 加本批改动。带包工程固定 CsAsync `unity-v0.1.0-preview.1`，另一个工程在首次导入前移除包，并使用协程清单。两个克隆的运行时代码、场景资源和测试源码一致。[手动体验](client-startup-showcase.md#场景资源预加载)

| 本地组合 | 阶段 | Editor 冒烟 | Windows Player 冒烟 | Editor 启动与运行期 | Windows Player 启动与运行期 |
|---|---|---|---|---|---|
| CsAsync | 11/11 | 269 | 268 | 121/121 | 121/121 |
| Unity 协程 | 6/6 | 269 | 268 | 115/115 | 115/115 |

四份启动报告各含 12 条 `Room` 和 12 条 `Preload` 断言，每条均通过一次。统一调度器名称后，115 条公共断言一致。另 6 条只覆盖 CsAsync 专用串行启动和编排面板。Editor 和 Player 均已核对程序集，协程工程没有 CsAsync 及其适配程序集。

| 新增切场断言 | 观察结果 |
|---|---|
| 1–2　正常交接 | 并发 1 完成 5 项读取，场景内激活的 Prefab 使用已准备的配置、图标、星标和音效。 |
| 3–4　必要项失败 | 第 3 项缺失，停止后续 2 项。回收候选的部分持有，原训练场、盾牌和共享模板保留。 |
| 5–6　暂留和取消 | 并发 2 时，已交付 2 项，另有 2 项占用名额、1 项排队。取消后不再启动排队项，候选持有清零。 |
| 7–9　降级、重试和迟到交付 | 并发峰值 4，继续交付后补给站缺星标仍成功，持有 4 项。共享模板沿用同一条目，旧纹理副本销毁。此时放行取消批次的 2 个旧结果，补给站不变。 |
| 10–12　账号切换 | 在 2/5 暂留时换号，当前与候选场景均卸载，模板最后一份持有归还，导入资源仍有效。旧账号的 2 个迟到结果无法恢复场景。 |

完整组合另通过 Edit Mode 331/331 和 Audio Play Mode 15/15。以上为本地桌面自动化结果。本批未执行 Android 构建或真机测试。

### 4af05c3 远端验收

2026-12-29（北京时间），`main` 上的 [Demo 4af05c3](https://github.com/gonglei007/GGFramework-Demo/commit/4af05c33f7fc07c2c1237366a93ed3c8f72487b9) 在 Unity 6000.7.0f1 上通过 [GitHub Actions 第 3 次运行](https://github.com/gonglei007/GGFramework-Demo/actions/runs/52465221726/attempts/3)。下表取自同一 [Windows 作业](https://github.com/gonglei007/GGFramework-Demo/actions/runs/52465221726/job/162349009743)上传的[验收包](https://github.com/gonglei007/GGFramework-Demo/actions/runs/52465221726/artifacts/18130038698)。

| 依赖组合与报告 | 桌面阶段 | Editor 启动与运行期 | Windows Player 启动与运行期 | 每端切场 |
|---|---|---|---|---|
| 安装 CsAsync · `results.json` | 11/11 | 121/121 | 121/121 | 12/12 |
| 移除 CsAsync，使用协程 · `coroutine-results.json` | 6/6 | 115/115 | 115/115 | 12/12 |

两种组合的 Editor 冒烟各通过 269 项，Windows Player 各通过 268 项。带包组合另通过 Edit Mode 331/331 和 Audio Play Mode 15/15。按[完整清单](https://github.com/gonglei007/GGFramework-Demo/blob/4af05c33f7fc07c2c1237366a93ed3c8f72487b9/ci/unity-regression.json)和[协程清单生成规则](https://github.com/gonglei007/GGFramework-Demo/blob/4af05c33f7fc07c2c1237366a93ed3c8f72487b9/tools/ci/csasync_profile.py)核对，统一调度器名称后，四份启动报告的 115 条公共断言一致。带包组合多出的 6 条覆盖串行启动按钮和 CsAsync 编排面板。

#### 4af05c3 切场断言

在 `editor-startup` 和 `player-startup` 的 `assertions` 中查找 `PASS: Room`。下表序号从完整列表的第 1 条算起，同一组合的两端序号相同。[12 项切场检查](https://github.com/gonglei007/GGFramework-Demo/blob/4af05c33f7fc07c2c1237366a93ed3c8f72487b9/unity_project/Assets/FrameworkShowcase/FrameworkShowcase.ClientRuntime.cs#L240-L373)在四份报告中均各通过一次。

| 带包序号 | 无包序号 | 验证结果 |
|---:|---:|---|
| 97 | 91 | 并发上限为 1 时，训练场串行交付并持有全部 5 项资源，进度达到 100%。 |
| 98 | 92 | 提交后，训练场内激活的卡片 Prefab 使用预加载的配置、盾牌、星标和入场音效。 |
| 100 | 94 | 第 3 项必要资源缺失后，候选场景归还已持有的资源，剩余 2 项未启动。 |
| 101 | 95 | 回滚后训练场仍持有 5 项资源，原卡片、盾牌和共享模板继续可用。 |
| 104 | 98 | 并发上限为 2 时暂留在 2/5，已交付并持有 2 项，另有 2 项占用名额、1 项排队。 |
| 106 | 100 | 取消后候选持有数归零，第 5 项未启动。训练场保留星标和共享模板的 1 份引用。 |
| 107 | 101 | 重试进入补给站时并发峰值达到 4。星标缺失时仍完成 5 项处理，降级 1 项，交接 4 项，音效可用。 |
| 110 | 104 | 补给站复用同一模板条目，只保留 1 份引用。训练场的盾牌和星标纹理副本已销毁。 |
| 111 | 105 | 放行已取消批次的 2 个迟到结果后，同名重试成功的补给站仍持有 4 项，旧结果未补回星标。 |
| 115 | 109 | 换号时取消正在准备的切场，卸载当前和候选场景，归还两批资源并销毁晶石纹理副本。 |
| 116 | 110 | 最后一个持有者退出后，共享模板引用归零，Groups 移除条目，Unity 导入的 Prefab 仍有效。 |
| 117 | 111 | 放行旧账号的 2 个迟到结果后，新会话仍未进入练习场景，模板引用保持为 0，共享徽标持有数保持为 3。 |

#### 7225af4 时序修复独立复测

[第 1 次运行](https://github.com/gonglei007/GGFramework-Demo/actions/runs/52465221726/attempts/1)在拉取 GGUI 时连接中断。[第 2 次运行](https://github.com/gonglei007/GGFramework-Demo/actions/runs/52465221726/attempts/2)的带包 Windows Player 在第 107 条断言失败，用同一构建复跑到第 2 轮时再次出现。**第 3 次远端运行仍使用 `4af05c3`**，下面单独记录后续修复的本地验证。

缓存命中时，部分任务可能在第 4 个任务到达 Unity 主线程前就交付，导致实测峰值低于 4。[7225af4 的切场修复](https://github.com/gonglei007/GGFramework-Demo/blob/7225af46ca15a2ebe6928c16a57e990c4aae046e/unity_project/Assets/FrameworkShowcase/FrameworkShowcase.RoomLoad.cs#L85-L96)仅在启用暂留时，等首批任务占满可用名额再开始交付。普通切场没有新增等待，峰值等于 4 的断言保持不变。

在原有两个隔离克隆中只加入上述 4 行改动，重建 Windows Player 并复跑启动与运行期检查。以下 11 份报告均包含切场 12/12。

| 组合 | Editor | Windows Player |
|---|---|---|
| CsAsync | 1 轮，121/121 | 连续 6 轮，每轮 121/121 |
| Unity 协程 | 1 轮，115/115 | 连续 3 轮，每轮 115/115 |

#### 4af05c3 Android APK 检查

第 3 次远端运行的 `android.json` 记录了 Android ARM64（`arm64-v8a`）IL2CPP 开发包。96 项测试资源、IL2CPP 元数据、ToLua 与 `libggreward.so` 原生库导出及 APK 签名检查均通过。APK 共 44,282,392 字节，SHA-256 为 `fbdd315a5fd526bd4749c5b3ba721754d2d2ded80f37868a66e56d92d0f18eb3`。

`deviceRun.result` 为 `NotRun`。本次未在 Android 真机上运行切场用例，[切后台和切网](android-regression.md#i3-03-真机切后台与切网)仍待验。

## 大厅预加载双路径验收

2026-12-29 使用 Unity 6000.7.0f1 在两个独立克隆上验证基于 `626811a` 的候选改动。两个克隆的运行时代码逐文件比对一致。主工程保留 CsAsync `unity-v0.1.0-preview.1`（`ea1a653`），另一个克隆仅移除该依赖并使用[协程验收清单](../tools/ci/README.md#csasync-双路径回归)。[复现步骤](client-startup-showcase.md#大厅资源预加载)

| 本地组合 | 阶段 | Editor / Windows Player 冒烟 | Editor / Windows Player 启动与运行期 | 每端预加载 |
|---|---|---|---|---|
| CsAsync | 11/11 | 269 / 268 | 109/109、109/109 | 12/12 |
| 协程 | 6/6 | 269 / 268 | 103/103、103/103 | 12/12 |

完整组合另含 Edit Mode 330/330、Audio Play Mode 15/15。核对两端程序集和商店调度断言后，将调度器名称归一化，四份启动报告的 103 条公共断言一致。完整组合额外执行 6 条专用编排示例断言。

| `PASS: Preload` 检查 | 项数 | 核对内容 |
|---|---|---|
| 交付与复用 | 3 | 5 项交付，首页、商店和特效目录复用，背包借用已加载资料。 |
| 失败和重试 | 3 | 并发 1 时首页失败并清理，重试并发 4 时商店缺失仍进大厅，打开商店恢复 V1。 |
| 取消和迟到回调 | 3 | 并发 2 时暂留在 2/5，取消释放副本，2 个旧回调不能推进新批次，第 5 项未启动。 |
| 交接与结束 | 3 | 仅重试批次成功交接一次，退出大厅销毁副本，联机会话和预加载资源同时可用。 |

首次从 GitHub 拉取 GGUI 失败，本机导入通过 Git 读取同一个锁定提交 `12fa7c7`，未改主工程依赖。带包首次冒烟与另一份冷导入重叠，热更新超过 240 秒。改用 SSD 临时目录并串行复跑，保留原有超时。无包首次源码检查因候选文件未暂存而失败，核对两份克隆和候选源码后建立比较基线，以上只统计完整复跑。两个 Editor 冒烟日志均出现既有的 `UnityEditor.Search.SearchDatabase` 索引异常，运行和断言完成。此次未验证 Android 真机。

### 20627fe 远端验收

2026-12-29（北京时间），[Demo 20627fe](https://github.com/gonglei007/GGFramework-Demo/commit/20627fe603f0b3ea4e7aaec9f2c41bd807a00e57) 在 Unity 6000.7.0f1 上通过 [GitHub Actions 第 3 次运行](https://github.com/gonglei007/GGFramework-Demo/actions/runs/52442267715/attempts/3)。以下结果均来自[同一次 Windows 作业](https://github.com/gonglei007/GGFramework-Demo/actions/runs/52442267715/job/162252844766)的[验收包](https://github.com/gonglei007/GGFramework-Demo/actions/runs/52442267715/artifacts/18115944011)。

| 依赖组合与报告 | 桌面阶段 | Editor 启动与运行期 | Windows Player 启动与运行期 | 每端预加载 |
|---|---|---|---|---|
| 安装 CsAsync · `results.json` | 11/11 | 109/109 | 109/109 | 12/12 |
| 移除 CsAsync，使用协程 · `coroutine-results.json` | 6/6 | 103/103 | 103/103 | 12/12 |

两套组合的 Editor 冒烟各通过 269 项，Windows Player 各通过 268 项。带包组合另通过 Edit Mode 330/330 和 Audio Play Mode 15/15。按[完整清单](https://github.com/gonglei007/GGFramework-Demo/blob/20627fe603f0b3ea4e7aaec9f2c41bd807a00e57/ci/unity-regression.json)和[协程清单生成规则](https://github.com/gonglei007/GGFramework-Demo/blob/20627fe603f0b3ea4e7aaec9f2c41bd807a00e57/tools/ci/csasync_profile.py)核对，除调度器名称外，四份启动报告的 103 条公共断言一致。带包组合多出的 6 条覆盖串行启动按钮和专用编排面板。

#### 20627fe 预加载断言

在 `editor-startup` 和 `player-startup` 的 `assertions` 中查找 `PASS: Preload`。下表按完整启动报告从 1 开始计数，同一组合的两端序号相同。每项在四份报告中均恰好通过一次。

| 带包序号 | 无包序号 | 验证结果 |
|---:|---:|---|
| 5 | 5 | CsAsync 和协程分别交付全部 5 项资源，完成进度 100%，持有 5 项，并发峰值不超过 2。 |
| 6 | 6 | 大厅复用交接的首页资料、商店配置表和特效目录，无需再次读取。 |
| 7 | 7 | 打开背包时借用本次预加载的页面资料。 |
| 26 | 20 | 并发上限为 1 时，必要的首页资料缺失。启动停止，释放已持有资源和准备好的数据，不产生交接。 |
| 27 | 21 | 重试时并发峰值达到 4。可选商店表缺失，5 项处理完毕、持有 4 项，仍可进入首页。 |
| 28 | 22 | 打开商店后按需恢复 V1 配置，预加载持有数仍为 4。 |
| 29 | 23 | 并发上限为 2 时暂留交付，进度为 2/5。已持有 2 项，另有 2 项占用名额。 |
| 30 | 24 | 取消后释放全部句柄和准备好的数据，第 5 项未启动，取消结果不能交接。 |
| 31 | 25 | 旧副本已销毁，两个迟到回调均被忽略。重试仍停在 2/5，未提前发布资源。 |
| 32 | 26 | 恢复交付后，只有新尝试能将 5 项资源交给大厅，第二次领取失败。 |
| 33 | 27 | 卸载大厅后，批次已释放，持有数归零，首页副本已销毁。 |
| 41 | 35 | 联机大厅接收同一批 5 项资源，并用交接的认证会话完成一次受保护的资料请求。 |

[第 1 次运行](https://github.com/gonglei007/GGFramework-Demo/actions/runs/52442267715/attempts/1)在 Editor 启动读取 v2 时失败，原工程复测通过，未确认根因。[第 2 次运行](https://github.com/gonglei007/GGFramework-Demo/actions/runs/52442267715/attempts/2)在 Editor 冒烟的 Core 阶段因约 105 秒的更新间隔触发 100 秒超时。第 3 次使用同一提交和原有超时设置完整通过。

#### 20627fe Android APK 检查

同一作业单独构建了 Android ARM64（`arm64-v8a`）IL2CPP 开发包。`android.json` 记录了 96 项测试资源，ToLua 与 `libggreward.so` 原生库导出及 APK 签名检查均通过。APK 共 44,262,053 字节，SHA-256 为 `6be0f0f9b1758fed61af35bcd6cd2c8c0d08664ad6c11c6bab023d8895f76138`。

设备运行状态为 `NotRun`。本次未在 Android 真机上运行预加载用例，[切后台和切网](android-regression.md#i3-03-真机切后台与切网)仍待验。

## CsAsync 可选编排

2026-12-28 在独立克隆中使用 Unity 6000.7.0f1 和仓库的 CI 启动环境，按[体验步骤](client-startup-showcase.md#csasync-异步编排)验证启动与运行期。UPM 将 [unity-v0.1.0-preview.1](https://github.com/gonglei007/CsAsync/releases/tag/unity-v0.1.0-preview.1) 解析为 `ea1a653`。

| 环境 | 启动与运行期 | CsAsync |
| --- | --- | --- |
| Editor · D3D11 | 97/97 | 6/6 |
| Windows Player · Mono，无图形设备 | 97/97 | 6/6 |
| Windows Player · Mono，D3D11 | 97/97 | 6/6 |
| 移除包后的 Editor · D3D11 | 91/91 | 采用接入前的断言清单，启用回调兼容程序集 |

1. 串行读取 Config、校验初始金币 128、生成摘要并交给大厅，自动选中编排面板。
2. 暂留首批回调时，4 项任务中恰有 2 项占用名额。
3. 从主页切到背包后，旧页面的 2 项排队任务未启动，2 个迟到结果没有写入 UI。
4. 新页面加载 4 项真实文本资源，并按输入顺序交付结果。
5. 新批次只写入一次 UI，更新线程与 Unity 主线程一致。
6. 离开体验标签也会取消批次，释放任务槽，迟到结果不会更新面板。

安装和移除包时，Editor 启动日志均出现 `UnityEditor.Search.SearchDatabase` 的 `ArgumentOutOfRangeException`，两次均完成检查。此记录仅覆盖本地启动与运行期回归。

### 70c0c9a 远端验收

2026-12-28（北京时间），[Demo 70c0c9a](https://github.com/gonglei007/GGFramework-Demo/commit/70c0c9a92bdc5985938bddecbef84650eb84819b) 在 `main` 上的 [GitHub Actions 第 2 次运行](https://github.com/gonglei007/GGFramework-Demo/actions/runs/52277331504/attempts/2)通过。[Windows 上的 Unity 作业](https://github.com/gonglei007/GGFramework-Demo/actions/runs/52277331504/job/161678638577)使用 Unity 6000.7.0f1，桌面回归 **11/11 阶段通过**。Editor 启动与运行期 **97/97**，Windows x64 Mono Player 启动与运行期 **97/97**，两端新增的 CsAsync 断言各 **6/6**。

[首次运行](https://github.com/gonglei007/GGFramework-Demo/actions/runs/52277331504/attempts/1)在 `editor-lifecycle` 启动时遇到 Unity Data Store 共享内存初始化异常，尚未执行生命周期用例。换用新的独立工作目录后，原提交完整重跑通过。

对照[该提交的 CI 清单](https://github.com/gonglei007/GGFramework-Demo/blob/70c0c9a92bdc5985938bddecbef84650eb84819b/ci/unity-regression.json)和 `results.json`，两端原有 91 项全部保留，97 项顺序一致。下表序号从 1 开始，对应 `editor-startup` 和 `player-startup` 中的[六项编排检查](https://github.com/gonglei007/GGFramework-Demo/blob/70c0c9a92bdc5985938bddecbef84650eb84819b/unity_project/Assets/FrameworkShowcase/FrameworkShowcase.Async.cs)，每项在每端恰好通过一次。

| 序号 | 验证结果 | Editor | Windows Player |
| --- | --- | --- | --- |
| 8 | 串行读取 Config、校验初始金币 128、生成摘要。大厅收到摘要并自动选中编排面板。 | 通过 | 通过 |
| 9 | 暂留首批回调时，4 项资源任务只启动 2 项，并发峰值为 2。 | 通过 | 通过 |
| 10 | GGUI 从主页切到背包后，旧页 2 项排队任务未启动，2 个迟到结果均未写入 UI。 | 通过 | 通过 |
| 11 | 背包页加载 4 项真实文本资源，按输入顺序交付背包清单、Config、StartupSettings 和 EffectRecipes。 | 通过 | 通过 |
| 12 | 新批次仅更新一次 UI，更新线程与 Unity 主线程一致。 | 通过 | 通过 |
| 13 | 离开体验标签后取消批次并释放任务槽，2 个迟到结果均未写入 UI。 | 通过 | 通过 |

#### 70c0c9a Android APK 检查

同一作业在桌面回归后单独构建 Android ARM64（`arm64-v8a`）IL2CPP 开发包。`android.json` 确认 96 项测试资源、ToLua 和 `libggreward.so` 原生库导出、APK 签名检查均通过。APK 共 44,209,219 字节，SHA-256 为 `60d1c8517587dfa3b0ba10f26819dd2585ce1e5062f26466b5c3d80220aceb53`。

设备运行状态为 `NotRun`。本次未在手机上运行 CsAsync 示例，[真机切后台和切网](android-regression.md#i3-03-真机切后台与切网)仍待验。

## I3-03 重连中结束会话

[复现入口与通过条件](cross-module-regression.md#i3-03-重连中结束会话)在[重试等待的 10 条检查](#i3-03-重连等待与旧回调隔离)之外，新增 8 条重连成功后等待补拉的检查。两端启动契约各 82 条，下方保留 [53d2de2 的 74 项远端验收](#53d2de2-远端验收)和当时的独立克隆记录。重点复核旧等待是否结束、迟到回复能否通过原分发队列、换号后旧资源是否释放。测试范围为桌面，移动设备切网、后台与系统杀进程待验。

### ab1a179 远端验收

2026-12-23（北京时间）· [Demo ab1a179](https://github.com/gonglei007/GGFramework-Demo/commit/ab1a1791ede179f01b1f2b8a57ed0b873512b978) 在 `main` 上的 [GitHub Actions](https://github.com/gonglei007/GGFramework-Demo/actions/runs/51258942925) 首次运行通过。[实际 Unity 作业](https://github.com/gonglei007/GGFramework-Demo/actions/runs/51258942925/job/158336338757)使用 Windows 和 Unity 6000.7.0f1，桌面回归 **11/11 阶段通过**。Editor 和 Windows x64 Mono Player 启动与运行期各 **82/82**，其中重连等待各 **10/10**、补拉交接各 **8/8**。

按[该提交的 CI 清单](https://github.com/gonglei007/GGFramework-Demo/blob/ab1a1791ede179f01b1f2b8a57ed0b873512b978/ci/unity-regression.json)逐条核对 `results.json`，两端 82 项断言一致。下列序号从 1 开始，对应 `editor-startup` 和 `player-startup` 的断言数组。18 项在每端各通过一次。

#### ab1a179 重连等待 10 项

[重连等待测试](https://github.com/gonglei007/GGFramework-Demo/blob/ab1a1791ede179f01b1f2b8a57ed0b873512b978/unity_project/Assets/FrameworkShowcase/WebSocket/FrameworkShowcase.ReconnectVerification.cs)让 WebSocket 断开、资料请求返回 503，在首次重试前执行操作。之后投递迟到的旧连接状态和真实积分推送，等待超过重试间隔再检查。

| 场景 | 报告序号与验证结果 | Editor | Windows Player |
| --- | --- | ---: | ---: |
| 登出后重登 | 42 确认进入首次重试等待。43 登出撤销会话并取消重试。44 主动重登后忽略旧状态和积分推送。45 仅保留一份订阅，首条新推送只加 1 分。 | 4/4 | 4/4 |
| 退出大厅 | 50 确认在等待期间退出。51 卸载大厅后恢复停止，旧回调无法重新建连。 | 2/2 | 2/2 |
| 切换联机账号 | 58 确认在等待期间换号。59 旧会话释放，全局服务保留。60 新账号忽略旧连接回调和推送。61 只有新连接收到首条有效更新。 | 4/4 | 4/4 |

#### ab1a179 补拉交接 8 项

[补拉交接测试](https://github.com/gonglei007/GGFramework-Demo/blob/ab1a1791ede179f01b1f2b8a57ed0b873512b978/unity_project/Assets/FrameworkShowcase/WebSocket/FrameworkShowcase.RecoveryBoundaries.cs)在重新订阅后、游标推进前暂扣真实的 `score.changes` 回复。会话结束后按原连接代次放回主线程队列。

| 场景 | 报告序号与验证结果 | Editor | Windows Player |
| --- | --- | ---: | ---: |
| 登出后重登 | 46 撤销会话和订阅。47 结束等待并丢弃旧回复。48 同一账号重登后积分和游标从 0 开始。49 首条新推送只生效一次。 | 4/4 | 4/4 |
| 重复关闭大厅 | 62 结束等待并丢弃旧回复。63 连续关闭两次后，启动数据释放，共享徽标引用归零。 | 2/2 | 2/2 |
| [切换到本地会话](https://github.com/gonglei007/GGFramework-Demo/blob/ab1a1791ede179f01b1f2b8a57ed0b873512b978/unity_project/Assets/FrameworkShowcase/FrameworkShowcase.ClientRuntime.cs) | 77 换号结束旧等待并丢弃补拉回复。78 旧账号和页面资源已清理，新本地会话保持离线。 | 2/2 | 2/2 |

#### ab1a179 Android APK 检查

Android 首次拉取 GGRendering 时连接被重置。依赖导入自动重试后，23 个 Git 包全部就绪，锁文件未变。同一作业的 `android.json` 确认 ARM64（`arm64-v8a`）IL2CPP 开发包构建成功，ToLua 原生库导出、53 项测试资源和签名检查均通过。

APK 共 43,471,778 字节，SHA-256 为 `97c637a1d6f60db0aedc08e5a1ea059d7543c2aa26fa7206025cd695d3f150b0`。设备运行状态为 `NotRun`。[真机切后台、切网](android-regression.md#i3-03-真机切后台与切网)仍分别待验。重复关闭大厅只覆盖应用内清理，系统杀进程仍待验。

### c3eb8f4 远端验收

2026-12-23（北京时间）· [Demo c3eb8f4](https://github.com/gonglei007/GGFramework-Demo/commit/c3eb8f48a61caed139932073ba51cc1b4c7201d2) 在 `main` 上的 [GitHub Actions](https://github.com/gonglei007/GGFramework-Demo/actions/runs/51249858397) 首次运行通过。[实际 Unity 作业](https://github.com/gonglei007/GGFramework-Demo/actions/runs/51249858397/job/158311870477)使用 Windows 和 Unity 6000.7.0f1，桌面回归 **11/11 阶段通过**。Editor 与 Windows x64 Mono Player 启动与运行期各 **82/82**，其中重连等待各 **10/10**、补拉交接各 **8/8**。

按[本次 CI 清单](https://github.com/gonglei007/GGFramework-Demo/blob/c3eb8f48a61caed139932073ba51cc1b4c7201d2/ci/unity-regression.json)逐条核对 `results.json`，两端 82 项断言一致。下表序号对应 `editor-startup` 和 `player-startup` 的断言数组，从 1 开始。每项在每端各通过一次。

#### c3eb8f4 重连等待 10 项

[等待测试](https://github.com/gonglei007/GGFramework-Demo/blob/c3eb8f48a61caed139932073ba51cc1b4c7201d2/unity_project/Assets/FrameworkShowcase/WebSocket/FrameworkShowcase.ReconnectVerification.cs)在回环服务断线、资料请求返回 503 后中断首次重试等待。随后投递旧连接状态和截留的真实积分推送，等过重试间隔再检查。

| 场景 | 两端报告序号与结果 | Editor | Windows Player |
| --- | --- | ---: | ---: |
| 登出与重登 | 42 确认已进入重试等待。43 登出撤销会话并取消重试。44 主动重登后忽略旧状态和积分。45 新连接只保留一份订阅，首次推送只加 1 分。 | 4/4 | 4/4 |
| 退出大厅 | 50 确认在首次重试前退出。51 卸载大厅后恢复停止，迟到回调无法重开连接。 | 2/2 | 2/2 |
| 切换联机账号 | 58 确认换号发生在等待期间。59 旧会话释放，全局服务保留。60 新账号忽略旧回调和积分。61 只有新连接收到第一条有效更新。 | 4/4 | 4/4 |

#### c3eb8f4 补拉交接 8 项

[补拉测试](https://github.com/gonglei007/GGFramework-Demo/blob/c3eb8f48a61caed139932073ba51cc1b4c7201d2/unity_project/Assets/FrameworkShowcase/WebSocket/FrameworkShowcase.RecoveryBoundaries.cs)在重新订阅后、游标推进前暂扣真实的 `score.changes` 回复。会话结束后按原连接代次放回主线程队列，检查等待任务是否结束、旧回复是否被丢弃。

| 场景 | 两端报告序号与结果 | Editor | Windows Player |
| --- | --- | ---: | ---: |
| 登出与重登 | 46 撤销会话和订阅。47 结束等待，丢弃旧回复。48 同一账号重登后积分和游标从 0 开始。49 首条新推送只生效一次。 | 4/4 | 4/4 |
| 重复关闭大厅 | 62 结束等待，丢弃旧回复。63 连续关闭两次后启动数据已释放，共享徽标引用归零。 | 2/2 | 2/2 |
| [切换到本地会话](https://github.com/gonglei007/GGFramework-Demo/blob/c3eb8f48a61caed139932073ba51cc1b4c7201d2/unity_project/Assets/FrameworkShowcase/FrameworkShowcase.ClientRuntime.cs) | 77 结束旧会话的等待，丢弃补拉回复。78 旧账号和页面资源已清理，新会话保持离线。 | 2/2 | 2/2 |

#### c3eb8f4 Android APK 检查

同一作业的 `android.json` 确认 ARM64（`arm64-v8a`）IL2CPP 开发包构建成功，ToLua 原生库导出、53 项测试资源及签名检查通过。APK 共 43,471,782 字节，SHA-256 为 `5dc11efd7cb6436e5ec3b1c74f35e23ef7f4587f12a2865ab8a737ac56b4ac83`。设备运行状态为 `NotRun`。[真机切后台与切网](android-regression.md#i3-03-真机切后台与切网)仍分别待验。重复关闭大厅只覆盖应用内清理，系统杀进程仍待验。

### 7da04fa 远端验收

2026-12-23（北京时间）· [Demo 7da04fa](https://github.com/gonglei007/GGFramework-Demo/commit/7da04fa2cc3a9b7a28f3193340b33fc951fb6caa) 在 `main` 上的 [GitHub Actions](https://github.com/gonglei007/GGFramework-Demo/actions/runs/51244664774) 首次运行通过。[实际 Unity 作业](https://github.com/gonglei007/GGFramework-Demo/actions/runs/51244664774/job/158289517895)使用 Windows 和 Unity 6000.7.0f1，桌面回归 **11/11 阶段通过**。Editor 和 Windows x64 Mono Player 启动与运行期各 **82/82**，其中重连等待各 **10/10**，补拉交接各 **8/8**。

已按[该提交的 CI 清单](https://github.com/gonglei007/GGFramework-Demo/blob/7da04fa2cc3a9b7a28f3193340b33fc951fb6caa/ci/unity-regression.json)核对 `results.json`。两端的 82 项断言一致，以下 18 项在每端各通过一次。序号从 1 开始，对应 `editor-startup` 和 `player-startup` 的断言数组，仅适用于本次报告。

#### 重连等待 10 项

[重连等待测试](https://github.com/gonglei007/GGFramework-Demo/blob/7da04fa2cc3a9b7a28f3193340b33fc951fb6caa/unity_project/Assets/FrameworkShowcase/WebSocket/FrameworkShowcase.ReconnectVerification.cs)在断线且资料请求返回 503 后、首次重试前执行操作。随后投递旧连接的状态通知和截留的真实积分推送，等过重试间隔再检查结果。

| 报告序号 | 操作 | 两端验证结果 |
| ---: | --- | --- |
| 42 | 登出前 | 回环服务断开连接，资料请求收到一次 503，恢复进入首次重试等待。 |
| 43 | 登出 | 服务端撤销会话。超过重试间隔仍未自动登录或重发资料请求。 |
| 44 | 主动重登 | 同一账号取得新会话，旧连接通知和旧积分推送未改变新会话，积分和游标均为 0。 |
| 45 | 重登后推送 | 仅有一份有效订阅，首条新推送只加 1 分。 |
| 50 | 退出前 | 确认真实断线和 503 已发生，在首次重试前卸载大厅。 |
| 51 | 退出大厅 | 恢复停止，会话退出。迟到通知不能重开连接或触发资料请求。 |
| 58 | 换号前 | 旧连接已失效，资料请求收到 503，换号发生在首次重试前。 |
| 59 | 切换账号 | 旧会话和账号作用域失效，全局服务继续运行，新账号使用新的会话。 |
| 60 | 投递旧消息 | 新账号忽略旧连接状态和积分推送，积分、游标与推送数均为 0。 |
| 61 | 新账号收分 | 只有新连接收到首条推送，积分和游标变为 1，订阅峰值为 1。 |

#### 补拉交接 8 项

[补拉交接测试](https://github.com/gonglei007/GGFramework-Demo/blob/7da04fa2cc3a9b7a28f3193340b33fc951fb6caa/unity_project/Assets/FrameworkShowcase/WebSocket/FrameworkShowcase.RecoveryBoundaries.cs)在重新订阅后、游标推进前暂扣真实的 `score.changes` 回复。会话结束后按原连接代次将回复放回主线程队列，核对旧等待是否结束、回复是否被丢弃。[三种交接的复现条件](cross-module-regression.md#i3-03-重连中结束会话)

| 报告序号 | 操作 | 两端验证结果 |
| ---: | --- | --- |
| 46 | 登出 | 服务端会话已撤销，旧订阅和连接已关闭。 |
| 47 | 放回旧回复 | 登出结束了旧恢复等待，迟到的补拉回复未应用。 |
| 48 | 同一账号重登 | 新连接保留一份有效订阅，积分和游标从 0 开始。 |
| 49 | 重登后推送 | 新推送只生效一次，积分变为 1，旧变更没有重放。 |
| 62 | 关闭大厅 | 关闭结束了旧恢复等待，迟到的补拉回复被丢弃。 |
| 63 | 重复关闭 | 连续两次关闭后，根和会话作用域失效，启动数据已释放，共享徽标引用归零。 |
| 77 | 换号 | 切换会话结束了旧恢复等待，旧连接的补拉回复未应用。 |
| 78 | [进入本地会话](https://github.com/gonglei007/GGFramework-Demo/blob/7da04fa2cc3a9b7a28f3193340b33fc951fb6caa/unity_project/Assets/FrameworkShowcase/FrameworkShowcase.ClientRuntime.cs) | 旧账号和页面资源已清理，共享徽标保留，新会话保持离线。 |

#### 7da04fa Android APK 检查

同一作业的 `android.json` 确认 ARM64（`arm64-v8a`）IL2CPP 开发包构建成功，ToLua 原生库导出、53 项测试资源和签名检查通过。APK 共 43,471,798 字节，SHA-256 为 `3842e8ec4753902d97c102ee632158a5f5fa5aab529648f34358d08bc8605dc1`。设备运行状态为 `NotRun`，[真机切后台和切网](android-regression.md#i3-03-真机切后台与切网)仍分别待验。重复关闭大厅只覆盖应用内清理，系统杀进程仍待验。

## 如何核对回归

[I1-06 补测源码](https://github.com/gonglei007/GGFramework-Demo/commit/4416f0baf4b4e90646ffb2f69621fdee83a5c409)与[远端作业](https://github.com/gonglei007/GGFramework-Demo/actions/runs/50647533782)对应。下表分别列出本地记录和历史远端结果。复现时检出对应宿主提交，核对同一提交下的锁和 `ci/unity-regression.json`。最后一次锁变更与宿主补测分开追踪，见 [Docs 锁快照](https://github.com/gonglei007/GGFramework-Docs/blob/main/architecture/demo-dependencies.json)。

关闭 Domain Reload 后，[Editor 工具](../unity_project/Assets/FrameworkShowcase/Editor/ShowcaseLifecycleTools.cs)连续播放两轮。两份 cycle 报告分别计数，`showcase-lifecycle-results.txt` 复写末轮并附加设置恢复信息。Windows Mono Player 单独运行一轮。三份 Editor 报告不能计为三轮播放。范围仅限所列环境，未覆盖移动真机、IL2CPP 运行时和生产服务。

## I3-03 重连等待与旧回调隔离

### 53d2de2 远端验收

2026-12-23（北京时间）· [Demo 53d2de2](https://github.com/gonglei007/GGFramework-Demo/commit/53d2de22c78bb150b42582d5202a8e440506d917) 在 `main` 上的 [GitHub Actions 第 2 次运行](https://github.com/gonglei007/GGFramework-Demo/actions/runs/51204849183/attempts/2)通过。[实际 Unity 作业](https://github.com/gonglei007/GGFramework-Demo/actions/runs/51204849183/job/158213099651)使用 Windows 和 Unity 6000.7.0f1，桌面 **11/11 阶段通过**。Editor 与 Windows x64 Mono Player 启动与运行期各 **74/74**，含 I3-01 联机恢复各 12/12、I3-02 故障注入各 10/10 和 I3-03 重连等待各 **10/10**。后续提交的[补拉交接](#i3-03-重连中结束会话)另增 8 项，分开计数。

按该提交的 [CI 清单](https://github.com/gonglei007/GGFramework-Demo/blob/53d2de22c78bb150b42582d5202a8e440506d917/ci/unity-regression.json)和[测试源码](https://github.com/gonglei007/GGFramework-Demo/blob/53d2de22c78bb150b42582d5202a8e440506d917/unity_project/Assets/FrameworkShowcase/WebSocket/FrameworkShowcase.ReconnectVerification.cs)核对 `results.json`。两端的 74 项断言一致。下表按 `editor-startup` 和 `player-startup` 的断言顺序从 1 编号，对应[逐项验证结果](#重连等待的-10-项断言)。每项在每端恰好通过一次。

| 场景 | 报告位置 | 对应断言 | Editor | Windows Player |
| --- | --- | --- | ---: | ---: |
| 登出与主动重登 | 42–45 | 1–4。断线且资料请求返回 503 后，在首次重试前登出。会话撤销且重试取消。主动重登后忽略旧状态与旧积分，只有一份订阅，首次推送只加 1 分。 | 4/4 | 4/4 |
| 退出大厅 | 46–47 | 5–6。在同一等待窗口卸载大厅。恢复任务停止，迟到通知不能重开连接或触发资料请求。 | 2/2 | 2/2 |
| 切换账号 | 54–57 | 7–10。在首次重试前换号，旧会话释放，全局服务保留。新账号忽略旧连接状态和积分推送，只有新连接收到第一条有效更新。 | 4/4 | 4/4 |

**Android APK 构建检查**　同一作业的 `android.json` 确认 ARM64（`arm64-v8a`）IL2CPP 开发包构建成功。ToLua 原生库导出、53 项测试资源和签名检查均通过。APK 共 43,452,766 字节，SHA-256 为 `3cd3253599cbc3b1e017e6ef299f051d95aa8f041d42e7cfe2326b77093fe04b`。真机运行状态为 `NotRun`，[切后台与切网](android-regression.md#i3-03-真机切后台与切网)仍分别待验。

### 重连等待独立克隆验收

2026-12-23 · Windows / Unity 6000.7.0f1。在 [Demo 7c93893](https://github.com/gonglei007/GGFramework-Demo/tree/7c938937ff2b11a008dbc3865b488ac755e10204) 的独立克隆上应用本轮代码、测试和 [CI 清单](../ci/unity-regression.json)，沿用原 UPM 依赖。本地回归 **11/11 阶段通过**。[面板操作](client-startup-showcase.md#重连等待时退出或换号) · [断言源码](../unity_project/Assets/FrameworkShowcase/WebSocket/FrameworkShowcase.ReconnectVerification.cs) · [Android 真机记录](android-regression.md#i3-03-真机切后台与切网)

| 验收项 | Editor | Windows x64 Mono Player |
| --- | ---: | ---: |
| 启动与运行期 | 74/74 | 74/74 |
| 其中 I3-01 联机恢复 | 12/12 | 12/12 |
| 其中 I3-02 故障注入 | 10/10 | 10/10 |
| 其中 I3-03 重连等待 | 10/10 | 10/10 |
| 大厅冒烟 | 153 | 152 |

Edit Mode 278/278，Audio Play Mode 15/15，Windows UGUI 14/14。关闭 Domain Reload 后，Editor 两轮各通过 44 项，设置恢复通过 3 项。Windows Player 生命周期通过 44 项。

### 重连等待的 10 项断言

每个场景先截留一条真实的积分推送，让回环服务断开 WebSocket，再让资料请求收到 HTTP 503。确认 ClientRecovery 正在等待首次重试后才中断。操作完成后，通过同一主线程队列依次投递模拟的旧连接成功通知、截留的推送和模拟的旧断线通知。等待配置间隔再加 150 毫秒，检查旧作用域、连接次数、积分和订阅。以下断言在两端均各通过一次。

| 序号 | 场景 | 验证结果 |
| ---: | --- | --- |
| 1 | 登出前 | 旧订阅归零，资料校验收到一次 503，恢复只尝试一次。 |
| 2 | 登出 | 服务端确认撤销会话。超过重试间隔仍未登录，没有新资料请求或自动登录。 |
| 3 | 主动重登 | 同一账号取得新会话，迟到的连接状态和积分推送未改写新会话，积分和序号均为 0。 |
| 4 | 重登后推送 | 只订阅一次，第一条新推送只加 1 分。 |
| 5 | 退出前 | 确认断线及 503 已发生，在第一次重试前开始卸载大厅场景。 |
| 6 | 退出大厅 | 卸载后会话已退出，客户端和回环连接服务已释放，迟到通知不能重新建连或发起资料请求。 |
| 7 | 换号前 | 旧连接已失效，503 后的恢复仍在首次重试等待中。 |
| 8 | 账号交接 | 旧账号作用域失效，启动交接的会话已释放。全局服务继续运行，新账号拥有独立作用域。 |
| 9 | 新账号隔离 | `local-player-b` 只保留一份有效订阅。投递旧回调后，积分、序号和推送数均为 0。 |
| 10 | 新账号推送 | 新连接只收到一次有效更新，积分和序号都变为 1，订阅峰值为 1。 |

退出用例实际卸载大厅场景，验证应用内清理。系统杀进程、Android 真机切后台和真实切网不在这轮桌面验收范围内。

## I3-02 联机故障注入

### 远端 Unity Regression

2026-12-23（北京时间）· [Demo 2e358e6](https://github.com/gonglei007/GGFramework-Demo/commit/2e358e6d9c459e89c8763ac56dadbce2eab36f44) 在 `main` 上的 [GitHub Actions](https://github.com/gonglei007/GGFramework-Demo/actions/runs/51102824866) 首次运行通过。[实际 Unity 作业](https://github.com/gonglei007/GGFramework-Demo/actions/runs/51102824866/job/157812613142)使用 Windows 和 Unity 6000.7.0f1，桌面回归 **11/11 阶段通过**。Editor 与 Windows x64 Mono Player 启动与运行期各 **64/64**，其中 I3-01 联机恢复各 12/12，I3-02 新增故障注入各 **10/10**。

按该提交的 [CI 必测清单](https://github.com/gonglei007/GGFramework-Demo/blob/2e358e6d9c459e89c8763ac56dadbce2eab36f44/ci/unity-regression.json)和[测试代码](https://github.com/gonglei007/GGFramework-Demo/blob/2e358e6d9c459e89c8763ac56dadbce2eab36f44/unity_project/Assets/FrameworkShowcase/WebSocket/FrameworkShowcase.RecoveryVerification.cs)逐条比对 `results.json` 中的 `editor-startup` 和 `player-startup`。两端的 64 项断言与独立克隆一致，下面列出的 10 项在每端各通过一次，无遗漏、无重复。

### Android APK 构建检查

同一作业在桌面回归后单独构建 Android ARM64（`arm64-v8a`）IL2CPP 开发版 APK。[检查脚本](https://github.com/gonglei007/GGFramework-Demo/blob/2e358e6d9c459e89c8763ac56dadbce2eab36f44/tools/ci/android_regression.py)核对了提交号、包名、启动入口、原生库架构、IL2CPP 元数据和 53 项测试资源，签名验证通过。产物 `android.json` 记录 `deviceRun.result = NotRun`，未在真机安装或运行。这项构建检查单独计数，64/64 仅指 Editor 和 Windows Player。

### 本地独立克隆

2026-12-22 · Windows / Unity 6000.7.0f1。独立 GitHub 克隆以 [Demo 1eca736](https://github.com/gonglei007/GGFramework-Demo/tree/1eca736ca20e755ff4bca524fc6b0f151b74244c) 为基线，应用本轮代码与 [CI 清单](../ci/unity-regression.json)后完成本地回归，**11/11 阶段通过**。沿用该提交的 UPM 清单和锁文件。[操作步骤与重放边界](client-startup-showcase.md#联机故障注入) · [双端断言](../unity_project/Assets/FrameworkShowcase/WebSocket/FrameworkShowcase.RecoveryVerification.cs)

| 验证内容 | Editor | Windows x64 Mono Player |
| --- | --- | --- |
| 启动与运行期 | 64/64 | 64/64 |
| 其中 I3-01 联机恢复 | 12/12 | 12/12 |
| 其中 I3-02 故障注入 | 10/10 | 10/10 |
| 综合冒烟 | 151/151 | 150/150 |
| 退出重开 | 关闭 Domain Reload 两轮各 44/44，另有 3 项检查 | 44/44 |
| 图形 UGUI | — | 14/14 |

示例资源包和 Windows Player 均构建成功。Edit Mode 278/278，含 [11 个重放边界用例](../unity_project/Assets/FrameworkShowcase/Tests/Editor/ShowcaseRecoveryPolicyTests.cs)。Audio Play Mode 15/15。

### 本地与远端共同通过的 10 项断言

在 Editor 和 Windows Player 启动与运行期报告中，按 `PASS: Recovery faults` 查找下列检查。

| 序号 | 故障与实测结果 |
| ---: | --- |
| 1 | 服务端先断开旧连接，再在新连接订阅完成、补拉响应发出前断开。一轮恢复共尝试 3 次，第二次断线加入同一任务，未启动独立重连计时器。 |
| 2 | 并发读取产生 2 个 401，只刷新 1 次。刷新后两次重发中有 1 个 503。随后两轮各校验 1 次，服务端共收到 6 次资料请求，未自动登录。 |
| 3 | 两条新连接各订阅 1 次，服务端有效订阅峰值为 1。最终订阅属于当前连接，按序号补回 4 条变更，积分为 10。 |
| 4 | 再推送 1 条，序号和积分分别为 5 和 11，客户端只处理 1 次。 |
| 5 | 连续 503 时，首次请求加 3 次重试后停止。再等超过一个重试间隔，仍保持登录，无有效订阅，未追加请求或连接。 |
| 6 | 手动恢复从第 1 次尝试开始，建立 1 份订阅，保留序号 5 和积分 11。 |
| 7 | 模拟支付分别收到 401 和 503，服务端每次只收到 1 个请求，没有触发刷新或登录。 |
| 8 | 两次资料读取均收到 401，刷新只被拒 1 次。无资料重发或重连，旧作用域失效，订阅清零，等待登录。 |
| 9 | 登录分别收到 401 和 503，每次只送达 1 次，失败后保持未登录。 |
| 10 | 主动登录后仅有 1 份新订阅，序号和积分从 0 开始，未补发支付。 |

**本地复跑记录**　首次导入遇到 GitHub 拉包中断，使用共享 UPM 缓存重试成功。早期基线上的两次回归分别在 Editor 命中粒子检查和 Player 下载重开检查超时，后者日志显示本机连接失败。切到新锁文件后，第一次双端检查全部通过，但未暂存的候选代码触发了运行后的源码差异检查。核对并暂存候选文件后，使用原脚本重新验证。保留原有断言与超时时间，以上只统计最终完整通过的一轮。使用本机 HTTP 与 WebSocket 回环服务，未接入真实支付或生产服务，未验证移动真机切网。

## I3-01 联机恢复

### 远端回归与 12 项联机恢复断言

2026-12-22 · [Demo 4729637](https://github.com/gonglei007/GGFramework-Demo/commit/47296372546d7825a0252a8b9f8ba48a555a7d85) 在 `main` 上的 [GitHub Actions](https://github.com/gonglei007/GGFramework-Demo/actions/runs/51083158782) 首次运行通过。[实际 Unity 作业](https://github.com/gonglei007/GGFramework-Demo/actions/runs/51083158782/job/157733565318)使用 Windows 和 Unity 6000.7.0f1，**11/11 阶段通过**。Editor 与 Windows x64 Mono Player 的启动与运行期各 **54/54**，其中联机恢复各 **12/12**。

对照该提交的 [CI 必测清单](https://github.com/gonglei007/GGFramework-Demo/blob/47296372546d7825a0252a8b9f8ba48a555a7d85/ci/unity-regression.json)和[测试代码](https://github.com/gonglei007/GGFramework-Demo/blob/47296372546d7825a0252a8b9f8ba48a555a7d85/unity_project/Assets/FrameworkShowcase/WebSocket/FrameworkShowcase.RecoveryVerification.cs)，核对产物 `results.json` 中的 `editor-startup` 和 `player-startup`。两端的 54 项断言一致，以下每项在两端各有一条 `PASS: Online recovery` 记录。

| 序号 | 场景 | 两端实测结果 |
| ---: | --- | --- |
| 1 | 离线回到前台 | 大厅恢复运行，不创建认证会话或长连接，也不读取在线资料。 |
| 2 | 联机进入大厅 | 复用启动交接的会话，首次连接先订阅再同步。连接、订阅、拉取各一次，序号为 0。 |
| 3 | 首次实时推送 | 收到一条推送，序号和积分均为 1，未补拉历史记录。 |
| 4 | 连接健康时回到前台 | 校验会话并再次同步，连接编号不变，订阅仍为一份，积分仍为 1。 |
| 5 | 后台断线 | 服务端序号推进到 3，客户端保持暂停，序号停在 1，暂不发起恢复。 |
| 6 | 凭据过期时回到前台 | 前台事件与积压的断线通知合并。只发起一轮恢复，校验一次，成功刷新一次 Token。 |
| 7 | 重连并补拉 | 新连接只订阅一次，补回第 2、3 条记录，积分从 1 增至 6。 |
| 8 | 重复同步后再收推送 | 已补回的两条记录没有重复计分，原订阅继续收到第 4 条记录，积分变为 7。 |
| 9 | 前台断线 | 同一恢复流程重连并补到序号 6、积分 12，独立重连计时器未启动。 |
| 10 | 积压超出历史窗口 | 积压 33 条，超过服务端保留的 32 条。应用一次快照后序号为 39、积分为 45。 |
| 11 | 刷新被拒 | 结束旧会话的恢复，连接数不再增加，断开后等待重新登录。 |
| 12 | 重新登录 | 创建新的恢复上下文，只有一份新订阅，序号和积分均从 0 开始。 |

前后台切换通过桌面调用 `OnApplicationPause` 模拟，回环服务实际断开 WebSocket。移动设备切后台、切网和生产服务仍待验证。

### 本地独立克隆记录

2026-12-22 · Windows / Unity 6000.7.0f1。在 [Demo 8de2f16](https://github.com/gonglei007/GGFramework-Demo/tree/8de2f16411e299903c898bc01b2e49e4ec0aaa1a) 的独立 GitHub 克隆中应用本轮代码与 [CI 必测清单](../ci/unity-regression.json)，完成本地回归 **11/11 阶段**。UPM 清单和锁未变。[体验步骤和时序图](client-startup-showcase.md#联机恢复) · [双端测试代码](../unity_project/Assets/FrameworkShowcase/WebSocket/FrameworkShowcase.RecoveryVerification.cs)

示例 Bundle 与 Windows x64 Mono Player 构建成功，Edit Mode 250/250，Audio Play Mode 15/15。

| 结果 | Editor | Windows Player |
| --- | --- | --- |
| 启动与运行期 | 54/54 | 54/54 |
| 其中联机恢复 | 12/12 | 12/12 |
| 综合冒烟 | 140/140 | 139/139 |
| 退出重开 | 关闭 Domain Reload，两轮各 44/44，另有 3 项检查 | 44/44 |
| 图形 UGUI | — | 14/14 |

- 离线回到前台不创建认证会话或长连接。联机复用启动交接的会话，首次订阅收到积分推送。连接健康时回到前台仍使用原连接和订阅。
- 桌面调用暂停入口，回环服务实际断开 WebSocket。让访问凭据过期，再恢复前台。积压的断线通知与前台事件合并，新增一轮恢复、一次校验和一次刷新。新连接确认一次订阅，补回第 2、3 条记录，积分从 1 变为 6。
- 重复同步不重复加分，下一条推送使积分变为 7。在线断线也走相同流程，补拉后积分为 12。积压 33 条超过保留范围后只应用一次快照，最终序号 39、积分 45。
- 刷新被拒后关闭连接，等待用户重新登录。重新登录后从零开始，只有一个有效订阅。

首次启动专项遇到同步重编译期间的播放超时，同一克隆复跑通过。首轮完整回归在 16 MB 回环下载时连接中止并超时，保持超时、下载代码和断言不变，从头复跑通过。上述数据来自完整通过的运行。这里验证了桌面事件模拟与本机回环通信，移动真机切后台、切网及生产服务待验。

## I1-06 资源生命周期验收

2026-12-21 · Windows / Unity 6000.7.0f1。**7 项通过条件全部满足**，包括 3 项包级行为和 4 项集成行为。适用范围为 Editor 与 Windows x64 Mono Player。未验证移动设备或 WebGL，本轮不改变包的预览状态。[四类资源操作步骤](client-startup-showcase.md#四类资源作用域) · [四处资源归属与回退](resource-groups-showcase.md#验证与回退)

### 从包到大厅

- **I1-01**　[调用审查](https://github.com/gonglei007/GGFramework-GGResource/blob/0050ea65f884653c3aaff5157ebef7075a422f11/documents/groups-lifetime.md)逐项核对加载者、借用者和持有者。取消订阅只撤销当前等待，宿主仍负责启动读取和处理迟到结果。
- **I1-02**　[边界测试](https://github.com/gonglei007/GGFramework-GGResource/blob/0050ea65f884653c3aaff5157ebef7075a422f11/GGResource/Packages/com.gonglei.ggframework.ggresource.groups/Tests/Editor) 16/16，全部在 Demo Edit Mode 中复跑。旧 `Listen`、`Retain`、`Release` 与新句柄可混用。完整 GGResource 工程另有 Edit Mode 51/51、Play Mode 3/3。
- **I1-03**　[公开安装报告与各步锁文件](https://github.com/gonglei007/GGFramework-GGResource/releases/download/groups-v0.1.0-preview.2/groups-validation.json)显示，独立工程从 preview.1（`747d8a0`）升级到公开提交 `0050ea6` 再原地回退，分别为 5/5、17/17、5/5。空工程安装 [groups-v0.1.0-preview.2](https://github.com/gonglei007/GGFramework-GGResource/releases/tag/groups-v0.1.0-preview.2) 为 17/17，含一项旧接口宿主测试。新标签和 [Demo 锁文件](../unity_project/Packages/packages-lock.json)均解析到 `0050ea6`。
- **I1-04**　[缓存、双组、商店、特效](#i1-04-groups-preview2)迁移后，两个运行环境各通过 9 项 Groups 断言。商店快速换表和关页后图标不串用，并发特效共用一个 Prefab 句柄。
- **I1-05**　[全局、账号、场景、页面](#i1-05-四类资源作用域)共用一枚徽标，各自持有独立句柄。两个运行环境各通过 11 项作用域断言。

### 七项通过条件

| 检查 | 核对结果 |
| --- | --- |
| 未命中、命中与重复借用 | 未命中返回空。连续借用 3 次持有数仍为 0。命中时同步交付，句柄归还后条目移除。 |
| 双持有与同名替换 | 重复归还第一份句柄不消耗第二份。替换后旧对象仍在，旧场景退出时最后一份归还，旧对象的 `OnDestroy` 仅触发一次，新对象仍可读取。 |
| 失败、取消与迟到完成 | 空结果或错误后可取消等待并重试。取消一位消费者不影响同键另一位。清组后迟到或重复完成不会覆盖新批次，其他组仍能使用共享对象。 |
| 快速返回并重开同一页 | 打开背包发起读取，同帧返回并重开。让新页先收结果，再交付旧请求。仅应用 1 次、忽略 1 次，旧卡片销毁，共享徽标仍有 3 份持有。 |
| 切场失败、取消、成功 | 训练场切换时徽标持有数 4 → 5 → 4。失败、取消只回收候选。重试成功才释放原场景，先核对引用清零，再跨帧核对销毁。 |
| 共享与账号退出 | 退出大厅组后房间仍可读。替换会话后旧账号、窗口、页面和场景清空，新本地会话与主页继续用原徽标，客户端关闭后持有归零。 |
| 清理抛错与重复退出 | 注入交接资源释放异常，保留原始异常且只报告一次。缓存、特效、监听、对象池及其余资源仍释放。默认启动、独立大厅和 UGUI 入口通过。 |

### 双端回归对照

每行均通过 11/11 阶段，包括示例 Bundle 构建、Edit Mode 250/250、Audio Play Mode 15/15、Windows 构建与图形 UGUI 14/14。表中数字顺序为 **Editor / Windows Player**。Editor 关闭 Domain Reload 连跑两轮，列出每轮结果，另有 3 项检查通过。

| 代码与环境 | 综合冒烟 | 退出重开 | 启动与运行期 |
| --- | --- | --- | --- |
| I1-04 [48d57f3 远端](https://github.com/gonglei007/GGFramework-Demo/actions/runs/50616415738) · [实际 Unity 作业](https://github.com/gonglei007/GGFramework-Demo/actions/runs/50616415738/job/156184301566) | 137 / 136 | 43 / 43 | 33 / 33 |
| I1-05 [f5d3a9b 远端](https://github.com/gonglei007/GGFramework-Demo/actions/runs/50644853583) · [实际 Unity 作业](https://github.com/gonglei007/GGFramework-Demo/actions/runs/50644853583/job/156277265093) | 139 / 138 | 44 / 44 | 41 / 41 |
| I1-06 基于 f5d3a9b 的独立克隆，含本轮补测 | 140 / 139 | 44 / 44 | 42 / 42 |

本轮新增[同名页面重开](../unity_project/Assets/FrameworkShowcase/ShowcaseSmoke.cs)和[场景提交后的销毁计数](../unity_project/Assets/FrameworkShowcase/FrameworkShowcase.ClientRuntime.cs)。两者均列入 [CI 必测项](../ci/unity-regression.json)，不计入前两次远端运行。销毁计数通过独立的 ClientFlow 和运行时对象测量，实际训练场切换另外检查场景卸载、卡片与徽标。

## I1-05 四类资源作用域

2026-12-20，Windows / Unity 6000.7.0f1。以 [Demo 48d57f3](https://github.com/gonglei007/GGFramework-Demo/tree/48d57f3297e301c47c0d4cf46ea1644a66630cb7) 为基线，在独立克隆中加入本轮改动后验证（提交 f5d3a9b）。继续使用 GGClient Runtime 与 Flow、GGUI 和 Groups preview.2 的既有接线，UPM 清单与锁文件未改动。[操作步骤与资源归属](client-startup-showcase.md#四类资源作用域)

本地完整回归 **11/11 阶段通过**。示例 Bundle 和 Windows x64 Mono Player 构建成功，Edit Mode 250/250，Audio Play Mode 15/15。

| 项目 | Editor | Windows Player |
| --- | --- | --- |
| 综合冒烟 | 139/139 | 138/138 |
| 退出与重开 | 关闭 Domain Reload，两轮各 44/44，另有 3 项检查 | 44/44 |
| 启动与运行期 | 41/41 | 41/41 |
| 图形 UGUI 专项 | — | 14/14 |

双端都执行了 11 项新增断言。综合冒烟检查切页和返回，退出测试检查最后一份持有，启动与运行期检查其余 8 项。

- 主页与背包切换、重复进入和返回后，旧专属卡片销毁，当前页仍有一份持有，共享徽标保持 3 份。
- 训练场切换到候选场景时，共享持有从 4 增至 5。失败和主动取消都只回收候选，原训练场仍可用。同名重试成功后，旧场景卡片归零并销毁，新场景使用同一枚徽标。
- 联机退出账号后，旧会话、页面、所属窗口与场景释放，新会话使用新卡片，原徽标仍有 3 份持有。交接清理抛错和重复关闭也不会留下徽标或页面卡片。
- 首轮发现卸场标志可能先于 Unity 原生对象销毁。修正测试后从头复跑，交接完成时检查旧引用已归零，再跨帧确认原生对象销毁。

Editor 启动日志还记录了 Unity Search 建索引时的 `ArgumentOutOfRangeException`（`SearchInit.IndexationOnStartup`）。该异常未阻断上述测试或 Player 构建。

## I1-04 Groups preview.2

2026-12-20，Windows / Unity 6000.7.0f1。使用 [Demo 1e2bd5d](https://github.com/gonglei007/GGFramework-Demo/tree/1e2bd5db7ec4d8ec441646ac5b40fa1c0960bc1c) 作为起点，在独立克隆中加入本次变更后验证（提交 48d57f3）。[Groups 标签](https://github.com/gonglei007/GGFramework-GGResource/releases/tag/groups-v0.1.0-preview.2) 解引用为 [0050ea6](https://github.com/gonglei007/GGFramework-GGResource/commit/0050ea65f884653c3aaff5157ebef7075a422f11)。已核对安装目录和 Unity 生成的锁文件，其余 78 个条目保持不变。回退时按[接入指南](resource-groups-showcase.md#验证与回退)同时恢复源码与依赖。

本地完整回归 **11/11 阶段通过**。示例 Bundle 与 Windows x64 Mono Player 构建成功。Edit Mode 250/250，含 Groups 包级 16/16 和连续两轮双组加载、独立释放。Audio Play Mode 15/15。

| 场景 | Editor | Windows Player |
| --- | --- | --- |
| 综合冒烟 | 137/137 | 136/136 |
| 其中 I1-04 新增断言 | 9/9 | 9/9 |
| 大厅退出与重开 | 关闭 Domain Reload，两轮各 43/43，另有 3 项检查 | 43/43 |
| 启动与运行期 | 33/33 | 33/33 |
| 图形 UGUI 专项 | — | 14/14 |

- 本地缓存反复借用不增加引用，多释放一次无副作用。缺失加载后可恢复。大厅与房间各持有一份共享副本，大厅退出后房间仍可读，最终释放时再卸载 Bundle。Editor 另测 Simulation。
- 商店等待时不计入持有数，快速换表、关页与重开后只持有当前图标。并发播放同键特效时只持有一份 Prefab，加载期间卸场能取消等待。
- 旧 `Listen` 与新订阅并存时，取消其一不影响另一份交付。`Retain` 与 `Release` 不会扣除句柄持有。最后一个句柄归还后条目移除。既有热更拒绝损坏的 v3、v2 丢失时回退 v1 均通过。

## 商店图标批次验收

2026-12-28，基于 Demo `58e01da` 的两个独立克隆应用同一批商店改动，使用 Unity 6000.7.0f1 构建 Windows x64 Mono Player 并运行[商店冒烟](../unity_project/Assets/FrameworkShowcase/ShowcaseSmoke.Shop.cs)。两个克隆都使用 GGResource Groups `groups-v0.1.0-preview.5` 和 GGData Config `config-v0.1.0-preview.1`。

| 调度路径 | Editor · D3D11 | Windows Player · 无图形设备 | 其中商店断言 |
| --- | --- | --- | --- |
| CsAsync `unity-v0.1.0-preview.1` | 269 项通过 | 268 项通过 | 每端 19/19 |
| 移除 CsAsync 后使用协程 | 269 项通过 | 268 项通过 | 每端 19/19 |

每端原有 11 项覆盖两版商品、无效表回退、等待与持有、快速换表、关页和重开。新增的 8 项按以下条件核对。

1. 暂留首批时，2 项正在加载，6 项排队，持有 0。
2. 放行后完成 8 项，并发峰值为 2。核对报告中的调度路径。
3. 首张图标缺失时，7 项成功、1 项失败，等待归零，缺图项无持有。
4. 重新加载后旧副本销毁，8 项均持有新图标。
5. 串行模式峰值为 1。
6. 并发 4 时达到 4 个名额，共用同一源图的两件商品分别持有独立副本。
7. 完成 2 项、在途 2 项时取消。已持有的副本销毁，迟到结果被丢弃，剩余 4 项未启动。
8. 暂留时退出并立即重开，旧批次无残留句柄，2 个旧回调未覆盖新批次。

无包克隆仅从清单和锁文件移除 `com.gonglei.csasync`。核对两种构建的程序集和四份报告，完整依赖要求 CsAsync 调度，协程复验只替换调度路径一项预期。两个 Editor 日志均出现既有的 `UnityEditor.Search.SearchDatabase` 索引异常，冒烟均完成并正常退出。本次为本地冒烟，未执行远端 11 阶段回归或 Android 构建。[操作步骤](config-shop.md#图标批次)

### 41fa7ff 远端验收

2026-12-28（北京时间），[Demo 41fa7ff](https://github.com/gonglei007/GGFramework-Demo/commit/41fa7ffe3a9de27b4f7af95ea73a144423e45221) 在 `main` 上的 [GitHub Actions 第 2 次运行](https://github.com/gonglei007/GGFramework-Demo/actions/runs/52310390281/attempts/2)通过。[实际 Unity 作业](https://github.com/gonglei007/GGFramework-Demo/actions/runs/52310390281/job/161810475754)使用 Windows 和 Unity 6000.7.0f1，桌面回归 **11/11 阶段通过**。

| 报告 | 冒烟通过项数 | 其中商店 | 其中新增 CsAsync |
| --- | ---: | ---: | ---: |
| Editor · `editor-smoke` | 269 | 19/19 | 8/8 |
| Windows x64 Mono Player · `player-smoke` | 268 | 19/19 | 8/8 |

[首次运行](https://github.com/gonglei007/GGFramework-Demo/actions/runs/52310390281/attempts/1)在 Editor 冒烟第 105 项后触发 100 秒总超时。当时 8 项新增商店检查均已通过。更换一次性 runner 和独立工作目录后，原提交按相同的超时与断言要求完整复跑通过，包括旧版 PackageSystem 下载失败时只回调一次并保留暂存文件和已安装文件的检查。

对照[该提交的 CI 清单](https://github.com/gonglei007/GGFramework-Demo/blob/41fa7ffe3a9de27b4f7af95ea73a144423e45221/ci/unity-regression.json)和归档 `results.json`，两端的 19 项商店断言顺序一致，每项恰好通过一次。序号从 1 开始。第 19～29 项保留了原有的配置校验、换表回退、图标持有与退出释放检查。第 30～37 项验证 [CsAsync 图标批次](https://github.com/gonglei007/GGFramework-Demo/blob/41fa7ffe3a9de27b4f7af95ea73a144423e45221/unity_project/Assets/FrameworkShowcase/ShowcaseSmoke.Shop.cs)。本次远端使用已装包路径，移除包后的协程验证见[独立克隆记录](#商店图标批次验收)。

| 序号 | 两端均通过的检查 |
| ---: | --- |
| 30 | 暂留首批时，8 项中 2 项加载中、6 项排队，尚未持有图标。 |
| 31 | 放行后由 CsAsync 限流调度，峰值为 2，8 项全部完成并持有图标。 |
| 32 | 首张图标缺失时，其余 7 项仍成功，失败项无持有，等待归零。 |
| 33 | 重新加载后旧副本销毁，8 项均持有新图标，失败计数归零。 |
| 34 | 并发上限设为 1 时，实测峰值为 1，8 项全部完成。 |
| 35 | 并发上限设为 4 时，实测峰值为 4。共用源图的商品各持有独立副本。 |
| 36 | 完成 2 项、在途 2 项时取消，释放已持有的副本，丢弃 2 个迟到结果，剩余 4 项未启动。 |
| 37 | 暂留首批时退出并立即重开，旧批次的句柄全部释放，2 个迟到回调未覆盖新批次。 |

#### 41fa7ff Android APK 检查

同一作业在桌面回归后单独构建 Android ARM64（`arm64-v8a`）IL2CPP 开发包。首次导入 GGClient Recovery 时遇到网络错误，自动重试后 26 个 Git 包全部就绪。`android.json` 确认构建成功，96 项测试资源、ToLua 和 `libggreward.so` 原生库导出及 APK 签名检查均通过。

APK 共 44,232,037 字节，SHA-256 为 `acbea98d1bd22b62938a2647e423ed0677082be6a96e3e02846bd4a42e78e5a1`。设备运行状态为 `NotRun`，本次未在手机上运行商店用例。[真机切后台和切网](android-regression.md#i3-03-真机切后台与切网)仍待验。

## GGData Config 配置商店

2026-12-20，Windows / Unity 6000.7.0f1。在 [Demo `aaf2e45`](https://github.com/gonglei007/GGFramework-Demo/commit/aaf2e45b09cf3832322e4a8f4f13c50d6a9b0fd3) 的独立克隆接入[商店](config-shop.md)。[Config 预览标签](https://github.com/gonglei007/GGFramework-GGData/releases/tag/config-v0.1.0-preview.1)解析到 [`594e914`](https://github.com/gonglei007/GGFramework-GGData/commit/594e914e028749bb8a80cf11234a88ebeee1644b)，已比对安装内容和原有锁文件。仅新增 Config，沿用项目的 Newtonsoft JSON 3.2.2。

- **独立安装**　空项目单装公开候选 18/18，移除 Config 和 testables 重开后核对锁中已无该包，装回后 18/18。另一干净工程单独安装正式标签 18/18。全程无需 Core、GGResource 或存档包。
- **包仓回归**　[GGData Unity Regression](https://github.com/gonglei007/GGFramework-GGData/actions/runs/50606229717) 中三个包 Edit Mode 40/40，Windows Player 5/5，含类型化读取、错误价格拒绝和恢复更新。
- **Demo 本地完整回归**　共 11/11 阶段。示例 Bundle 与 Windows x64 Mono Player 构建通过，Edit Mode 234/234，Audio Play Mode 15/15。启动配置和原特效配方继续走各自的读取路径。

| 场景 | Editor | Windows Player |
| --- | --- | --- |
| 综合冒烟 | 128/128 | 127/127 |
| 其中配置商店 | 9/9 | 9/9 |
| 大厅退出与重开 | 两轮各 43/43，另有 3 项预制体及设置检查 | 43/43 |
| 启动与运行期 | 33/33 | 33/33 |
| 图形 UGUI 专项 | — | 14/14 |

两端均核对同一 ID 从药剂 20 金币切换至护盾 65 金币，错误引用、重复 ID 和缺价格分别被拒绝且 V2 快照与图标不变。快速换表与关页隔离迟到的加载回调，重开与大厅退出释放旧纹理。首次退出检查报告图标不可读。仅对四张示例图标启用 Read/Write，增加读取保护后重新运行全部阶段。本轮未覆盖移动设备和 IL2CPP。

## GGData Persistence 独立包回归

2026-12-20，Windows / Unity 6000.7.0f1。独立克隆 [Demo `d7df814`](https://github.com/gonglei007/GGFramework-Demo/commit/d7df814badcafa1297f0e7b5679bde265845ff37) 后，将 Persistence 改为 [GGData `persistence-v0.1.0-preview.2`](https://github.com/gonglei007/GGFramework-GGData/releases/tag/persistence-v0.1.0-preview.2)。Unity 解析到 [`612b956`](https://github.com/gonglei007/GGFramework-GGData/commit/612b956ad348851c8afccf3b1899fc3fa4f208ae)。已逐项对比原锁文件，仅该包的 Git 地址与提交改变。安装内容与发布提交一致，未安装 SecureStorage。

本地完整回归 **11/11**，Edit Mode **216/216**，Audio Play Mode **15/15**。示例 Bundle、Windows x64 Mono 构建及 UGUI 专项通过。

| 项目 | Editor | Windows Player |
| --- | --- | --- |
| 综合冒烟 | 119/119 | 118/118 |
| 存档冲突与备份 | 2/2 | 2/2 |
| 退出清理 | 两轮均移除临时存档 | 通过 |
| 启动与运行期 | 33/33 | 33/33 |

两端均验证 A 从 10 写到 20 后，B 以旧快照写入 99 遭拒绝，当前值保留 20，上一版备份保持 10 且字节未变。复现步骤见[存档体验](optional-core-showcase.md#persistence)。

空工程未安装 Core 主包。按 Core 子路径 `10dcb4e` → GGData 标签 → 旧提交切换，Edit Mode 依次为 16/16、17/17、16/16。另一个干净工程按标签安装通过 17/17。独立双包工程额外安装固定提交的实验性 SecureStorage，Edit Mode 22/22。[GGData 双包远端回归](https://github.com/gonglei007/GGFramework-GGData/actions/runs/50602025785) 另含 Windows Player 中断迁移恢复。未复测移动端。

## GGAudio 独立包回归

2026-12-20，Windows / Unity 6000.7.0f1。从 GitHub 单独克隆 [Demo `4fcb686`](https://github.com/gonglei007/GGFramework-Demo/commit/4fcb6865db452940849c800cedc7117db48ed819)，仅替换 Audio 依赖，让 Unity 从 [GGAudio `v0.1.0-preview.2`](https://github.com/gonglei007/GGFramework-GGAudio/releases/tag/v0.1.0-preview.2) 解析到 [`b9d35f6`](https://github.com/gonglei007/GGFramework-GGAudio/commit/b9d35f696c182fa3a6f1f41c163b35527d47e766)。核对其他锁定依赖未变，Core 主包保持 `v0.4.0-preview.3`，Persistence 保持 `10dcb4e`。实际安装的运行时、测试、程序集和原有 GUID 与旧包一致。

另在同一个空项目中依次安装 Core 子路径 `10dcb4e`、切换到 GGAudio 标签 `b9d35f6`、再回退到 `10dcb4e`。三次均核对 UPM 锁定提交且 Play Mode 各 **15/15**，未安装 Core 主包。本轮未复测移动设备。

本地完整回归 **11/11** 阶段通过。示例 Bundle 与 Windows x64 Mono Player 构建成功。Edit Mode **215/215**，GGAudio Play Mode **15/15**。

| 项目 | Editor | Windows Player |
| --- | --- | --- |
| 综合冒烟 | 119/119 | 118/118 |
| 退出清理 | 两轮各 42/42，另有 3/3 项设置与重复播放检查 | 42/42 |
| 启动与运行期 | 33/33 | 33/33 |
| 图形 UGUI 专项 | — | 14/14 |

两个环境都验证了第三次音效复用两个已有声部之一、音乐暂停后位置保持、恢复后从暂停点继续、退出时释放音频并删除临时存档。[体验步骤](optional-core-showcase.md#audio) · [独立包远端回归 15/15](https://github.com/gonglei007/GGFramework-GGAudio/actions/runs/50596344044)

## ClientStartup 发布标签独立克隆验收

2027-01-01，从 GitHub 独立克隆 [Demo `0663690`](https://github.com/gonglei007/GGFramework-Demo/commit/06636900ace7fddc91920afb5449e296ac0a5e86)，仅把 [清单](../unity_project/Packages/manifest.json)中的 ClientStartup 从 `7c3f47e` 切到 [`v0.1.0-preview.2`](https://github.com/gonglei007/GGFramework-GGClient/releases/tag/v0.1.0-preview.2)。Unity `6000.7.0f1` 生成的[锁文件](../unity_project/Packages/packages-lock.json)将标签解析到 [`74628d0`](https://github.com/gonglei007/GGFramework-GGClient/commit/74628d0aa0b03358f5da8c00f579762f3ce4746e)。包版本仍为 `0.1.0-preview.2`，其他依赖未变。逐项核对包缓存，19 个文件与发布提交一致。

本地运行[桌面回归](../tools/ci/Invoke-UnityRegression.ps1)，**11/11 阶段通过**。冷导入期间拉取 GGUser 遇到一次 Git 连接重置，UPM 随后按原引用完成解析。下表按[回归配置](../ci/unity-regression.json)中的报告分别计数。

| 验证项 | Editor | Windows x64 Mono Player |
| --- | ---: | ---: |
| 启动与运行期 | **196/196** | **196/196** |
| 大厅冒烟 | 299 项 | 298 项 |

两端的启动断言逐项一致。默认入口先打开 ClientStartup，离线跳过认证，联机大厅使用交接的会话请求受保护资料，离开大厅后释放会话。正常启动读取 v2，损坏的 v3 回退到保留的 v1。初始化失败或取消会释放临时资源，旧回调不能推进重试，只有成功的尝试能向大厅交接一次。

Edit Mode **351/351**，其中启动流程 5/5、资源交接 7/7、GGUser 启动适配 5/5。音频 Play Mode **15/15**。示例包构建、Editor 与 Player 生命周期、Windows 构建和独立 UGUI 入口均通过。本轮范围为桌面默认依赖组合，未复测 Android 或移除 CsAsync 的组合。

[运行期包版本](client-startup-showcase.md#运行期包版本) · [GGClient 空工程验收](#ggclient-独立安装与回退)

## GGClient 独立安装与回退

2026-12-31，GGClient 在 Unity `6000.7.0f1` 的六个空工程中验证公开 Git 标签。以下为上游独立包结果，单独计数，未重跑完整 Demo 的 Unity Regression。两端使用 Editor 和 Windows x64 Mono Player 的无图形模式。

| 组合 | Edit Mode | Editor 与 Windows Player 各自通过 |
| --- | ---: | ---: |
| Runtime | 16/16 | 6/6 |
| Flow | 25/25 | 9/9 |
| Recovery | 26/26 | 9/9 |
| Trio | 37/37 | 12/12 |
| StartupRuntime | 29/29 | 9/9 |
| All | 50/50 | 15/15 |
| **累计执行（含重复用例）** | **183/183** | **60/60** |

**与 Demo 的对应关系**　[运行期包版本](client-startup-showcase.md#运行期包版本)与 `All` 一致，Runtime `0.1.3`、Flow 和 Recovery `0.1.0-preview.3` 均指向 `284b9b1`。两边都使用 Core `0.4.0-preview.3` 和 ClientStartup `0.1.0-preview.2`。启动包在 [Demo cc2ed82](https://github.com/gonglei007/GGFramework-Demo/blob/cc2ed82ce6ad3071cd0fced1f6353e1cbe4aa0b5/unity_project/Packages/packages-lock.json) 锁定 `7c3f47e`，上游验收用标签提交 `74628d0`。`All` 覆盖启动交接、换号清理、切场回滚和恢复重试，未包含 Demo 的 GGUser 适配包或内嵌 Memory。

**原地回退**　保留各自工程的 `Library` 和锁文件，每步 Editor 与 Windows Player 各 **15/15**。最终两份锁文件均与各自起点逐字节一致。

- 上一组标签 `22f449f` → 当前标签 `284b9b1` → `22f449f`，Edit Mode **49/49 → 50/50 → 49/49**。
- 开发提交 `38de9aa` → 首批 preview.1 标签 `655730c` → `38de9aa`，Edit Mode **26/26 → 37/37 → 26/26**。

**最低版本补测**　Unity `6000.3.13f1` 只安装 Core 和 Runtime `0.1.3`，Edit Mode **16/16**，两端各 **6/6**。完整 Demo 仍使用 [Unity `6000.7.0f1`](../unity_project/ProjectSettings/ProjectVersion.txt)。

[安装组合验收](https://github.com/gonglei007/GGFramework-GGClient/blob/6d974b3a070dd7f6fcb211095d3c36369cd49856/Validation/README.md#当前标签验收) · [回退与最低版本](https://github.com/gonglei007/GGFramework-GGClient/blob/6d974b3a070dd7f6fcb211095d3c36369cd49856/Validation/README.md#同工程往返记录) · [JSON 验收摘要](https://github.com/gonglei007/GGFramework-GGClient/blob/6d974b3a070dd7f6fcb211095d3c36369cd49856/Validation/release-284b9b1.json)

## GGClient 运行期标签切换远端 Unity Regression

2026-12-14，Demo `main` 提交 [`b3b91c9`](https://github.com/gonglei007/GGFramework-Demo/commit/b3b91c9ea3863b1fd7286ac7bb6f7012560945e4) 在一次性 Windows runner 上使用 Unity `6000.7.0f1` 完成回归，**11/11 阶段通过**。[GitHub Actions 运行记录](https://github.com/gonglei007/GGFramework-Demo/actions/runs/49210889709) · [实际 Unity 作业](https://github.com/gonglei007/GGFramework-Demo/actions/runs/49210889709/job/151409379436)

[该提交的锁文件](https://github.com/gonglei007/GGFramework-Demo/blob/b3b91c9ea3863b1fd7286ac7bb6f7012560945e4/unity_project/Packages/packages-lock.json) 显示，ClientRuntime、ClientFlow 和 ClientRecovery 分别通过各自的 `0.1.0-preview.1` 标签解析到 [`655730c`](https://github.com/gonglei007/GGFramework-GGClient/commit/655730ce3577d6776933671047d7cf565349e41f)。Edit Mode **215/215**，包含三个运行期包的 25 项测试，其中 11 项为新增边界测试。音频 Play Mode **15/15**。

启动与运行期断言在 Editor（`editor-startup`）通过 **33/33**，在 Windows x64 Mono Player（`player-startup`）通过 **33/33**。两端报告均与[该提交的回归清单](https://github.com/gonglei007/GGFramework-Demo/blob/b3b91c9ea3863b1fd7286ac7bb6f7012560945e4/ci/unity-regression.json)逐项一致，覆盖离线启动、联机会话交接、旧回调隔离、初始化失败回滚、切场失败保留原场景、503 重试和切换账号清理。

## GGClient 运行期标签切换验收

2026-12-14，使用 Unity `6000.7.0f1` 独立克隆 Demo [`7012940`](https://github.com/gonglei007/GGFramework-Demo/commit/70129401183b77763ca95d87c97970f0cf294e4e)，仅替换[三个运行期包的 Git 引用](client-startup-showcase.md#运行期包版本)。Unity 生成的[锁文件](../unity_project/Packages/packages-lock.json)中，三项均解析到 [`655730c`](https://github.com/gonglei007/GGFramework-GGClient/commit/655730ce3577d6776933671047d7cf565349e41f)，其他依赖保持不变。本地运行[完整回归](../ci/unity-regression.json)，**11/11 阶段通过**。

| 检查 | Editor | Windows x64 Mono Player |
| --- | ---: | ---: |
| 默认启动、离线与联机交接、运行期 | 33/33 | 33/33 |
| 独立功能大厅 | 119/119 | 118/118 |
| 生命周期 | 两轮各 42/42 | 42/42 |
| 独立 UGUI | — | 14/14 |

Edit Mode **215/215**，其中 Runtime 9、Flow 7、Recovery 9、Startup 12 项。新标签带入 11 项边界测试，覆盖清理异常、父作用域失效时拒绝旧结果和重试预算重置。音频 Play Mode **15/15**。

两端均验证初始化失败回滚、重启隔离旧回调、重复停止、挂起恢复、切场失败保留旧场景、切场成功卸载旧场景、交接会话遇到 503 后重试成功，以及换账号时释放会话和场景并保留全局服务。

首次解析时 Unity 注册表连接重置，UPM 随后完成解析。Editor 日志仍记录搜索索引初始化的 `UnityEditor.Search.SearchDatabase` 越界异常，Player 日志中未出现该异常。

## GGClient 运行期远端 Unity Regression

2026-12-14，Demo `main` 提交 [`797f11c`](https://github.com/gonglei007/GGFramework-Demo/commit/797f11c991f63fe143a973470298fa2375922ba7) 在一次性 Windows runner 上使用 Unity `6000.7.0f1` 完成回归，**11/11 阶段通过**。[GitHub Actions 运行记录](https://github.com/gonglei007/GGFramework-Demo/actions/runs/49197932375) · [实际 Unity 作业](https://github.com/gonglei007/GGFramework-Demo/actions/runs/49197932375/job/151349859489)

启动与运行期断言在 Editor（`editor-startup`）通过 **33/33**，在 Windows x64 Mono Player（`player-startup`）通过 **33/33**。两端报告均与[该提交的回归清单](https://github.com/gonglei007/GGFramework-Demo/blob/797f11c991f63fe143a973470298fa2375922ba7/ci/unity-regression.json)逐项一致，覆盖原有 25 项启动检查和新增 8 项运行期检查。

| 验证场景 | 两端实测结果 |
| --- | --- |
| 运行期回滚与重启 | 模块初始化中途抛错后，客户端进入 `Failed`，已取得的资源全部释放。重新启动后，旧会话的迟到回调无法写入新会话。连续停止两次，每份资源只释放一次。大厅模块可挂起并恢复运行。 |
| 切场失败与恢复 | 目标场景准备失败后，训练场未被卸载，仍是当前场景。随后成功进入补给站，训练场才卸载。 |
| HTTP 503 重试 | 回环服务让受保护的资料请求首次返回 503。`ClientRecovery` 复用启动时交接的会话，重试一次即成功读取资料，共发起两次尝试。 |
| 切换账号清理 | 旧会话的代次令牌失效，登录状态、用户 ID 和启动数据清空，补给站卸载。客户端全局服务保留，新会话的代次令牌有效。 |

## GGClient 运行期独立克隆验收

2026-12-14，Unity `6000.7.0f1` 在独立 Demo 克隆上执行 [Unity 回归契约](../ci/unity-regression.json)，**11/11 阶段通过**。克隆以 `ca56111` 为基线，叠加本次待提交代码与配置。由 UPM 从 GitHub 解析 [GGClient `38de9aa`](https://github.com/gonglei007/GGFramework-GGClient/commit/38de9aae6c758f72dc243c2dc6d501c01f3a95d4) 的 Runtime、Flow、Recovery 三个包，逐项核对锁文件和宿主代码。

| 检查 | Editor | Windows x64 Mono Player |
| --- | --- | --- |
| 默认启动、交接和运行期 | 33/33 | 33/33 |
| 独立功能大厅 | 119/119 | 118/118 |
| 生命周期 | 两轮各 42/42 | 42/42 |
| 独立 UGUI | — | 14/14 |

Edit Mode **204/204** 通过，包含 Runtime 7、Flow 3、Recovery 4、Startup 12 项测试。音频 Play Mode **15/15**。另一个空宿主从公开 Git 只安装 Core 和 ClientRuntime 两个框架包，Runtime **7/7** 通过。

两端保留原来的 25 项启动断言，新增 8 项。独立实例验证初始化失败回滚、退出重开后旧回调失效、重复停止只释放一次。真实大厅验证模块挂起与恢复、准备失败保留原场景、切场成功卸载旧场景、交接会话遇到一次 503 后恢复读取资料、结束账号会话时保留客户端服务并释放旧场景。原有交接清理异常测试仍验证其余资源都能释放。[运行期体验](client-startup-showcase.md#运行切场与恢复)

Editor 搜索索引初始化仍记录 `UnityEditor.Search.SearchDatabase` 的 `ArgumentOutOfRangeException`，与上次独立回归相同。Windows Player 日志未出现该异常。前后台通过调用运行期挂起、恢复接口验证，未覆盖移动设备系统切后台。

## ClientStartup 作为 Demo 默认入口

2026-12-13，使用 Unity `6000.7.0f1` 在独立 Demo 克隆中运行 [Unity 回归契约](../ci/unity-regression.json)，**11/11 阶段通过**。

| 检查 | Editor | Windows x64 Mono Player |
| --- | --- | --- |
| 默认启动、会话交接与清理 | 25/25 | 25/25 |
| 独立功能大厅冒烟 | 119/119 | 118/118 |
| 大厅生命周期 | 两轮各 42/42 | 42/42 |

两端验证 ClientStartup 为首场景，选择模式前没有创建大厅。离线流程跳过认证，联机大厅使用交接会话发起受保护请求。交接成功后大厅成为活动场景，启动场景卸载。热更回退、取消重试和退出清理继续通过。Windows Player 的独立 UGUI 示例 **14/14**，验证返回 ClientStartup 时没有直接创建大厅。另有 Edit Mode **188/188** 和音频 Play Mode **15/15** 通过。

[主入口与独立模块入口](client-startup-showcase.md)

### 远端 Unity Regression

2026-12-13，Demo `main` 提交 `3bd235c` 在一次性 Windows runner 上使用 Unity `6000.7.0f1` 完成实际回归，**11/11 阶段通过**。Editor 与 Windows x64 Mono Player 的启动断言各 **25/25**。[GitHub Actions 运行与报告](https://github.com/gonglei007/GGFramework-Demo/actions/runs/49128583320) · [实际 Unity 作业](https://github.com/gonglei007/GGFramework-Demo/actions/runs/49128583320/job/151126150589)

- **默认入口与离线启动**。两端均先打开 ClientStartup，选择模式前未创建大厅。离线流程跳过游戏服认证，大厅接收启动数据。
- **联机会话交接**。两端的大厅均使用交接的 GGUser 会话读取受保护资料。大厅成为活动场景后卸载启动场景，退出大厅时释放会话。取消后迟到的登录结果无法恢复旧会话或推进重试。
- **独立模块入口**。独立功能大厅冒烟在 Editor **119/119**、Windows Player **118/118**。Windows Player 独立 UGUI 示例 **14/14**，验证包运行时绑定，以及返回 ClientStartup 时不会直接创建大厅。

## 大厅退出与特效释放异常

2026-12-13，Unity `6000.7.0f1` 独立克隆本地回归 **11/11 阶段通过**。Demo 的 manifest 和 UPM 锁文件固定到 [GGRendering `1d0365a`](https://github.com/gonglei007/GGFramework-GGRendering/commit/1d0365a98800b71782f2237b720e64a0d61dd93b)，包缓存中的播放器和测试源码已与该提交核对。

| 检查 | Editor | Windows x64 Mono Player |
| --- | --- | --- |
| 启动与故障注入 | 23/23 | 23/23 |
| 大厅生命周期 | 两轮各 42/42 | 42/42 |
| 大厅冒烟 | 119/119 | 118/118 |

Edit Mode **188/188**，含 Effects 六个用例。音频 Play Mode **15/15**，Windows Player UGUI **14/14**。

[故障用例](client-startup-showcase.md#大厅退出时的异常处理)在联机大厅注入一个释放时抛错的交接资源。重复退出只报告一次原始错误，交接数据已释放，会话已登出。预览场景卸载后租约归零，缓存纹理和池对象已销毁，旧事件总线无法再更新金币。后续联机启动和受保护请求成功。

旧依赖下单独预跑启动测试时，Editor 在进入 Play Mode 期间多次重新编译，触发 100 秒超时。使用上述固定提交按标准回归顺序执行时，启动阶段在原超时限制内完成。Editor 启动日志仍出现 `UnityEditor.Search.SearchDatabase` 建索引时的 `ArgumentOutOfRangeException`，调用栈位于编辑器搜索模块。Windows Player 启动日志未出现该异常。

## GGUser 可选启动适配验收

2026-12-13，独立单机 Unity `6000.7.0f1` 宿主仅安装 Core 和 ClientStartup，在 Editor 和 Windows Player 中运行模拟本地读档与进入游戏的最小启动流程。两个环境均通过，包锁文件和运行时程序集检查均确认没有安装或加载 GGUser。

相邻的独立 GGUser 与 Demo 克隆通过了 **11 个本地回归阶段**。Edit Mode **186/186**，其中可选适配包 **5/5**。Editor 和 Windows x64 Mono Player 的启动断言均为 **20/20**。离线路径跳过认证，联机大厅用交接的会话发起实际回环 HTTP 受保护请求。退出大厅、认证失败、登录后初始化失败及取消均清理会话。服务端的迟到成功响应无法恢复旧会话或推进重试。

切换为 GitHub 固定依赖后，已在独立 Demo 克隆中确认 Unity 将适配包解析到 Git 包缓存，并逐文件核对运行时和适配包测试源码与验收时一致。[适配包固定提交 `a6ace65`](https://github.com/gonglei007/GGFramework-GGUser/commit/a6ace652db0fbdc1a70ddab696833a858312f079)

### 远端 Unity Regression

2026-12-13，Demo `main` 的适配提交 `22abec2` 在一次性 Windows runner 上使用 Unity `6000.7.0f1` 完成回归，**11 个阶段全部通过**。Editor 与 Windows x64 Mono Player 的启动断言各 **20/20**，Edit Mode **186/186**，其中可选适配包测试 **5/5**。[GitHub Actions 运行与报告](https://github.com/gonglei007/GGFramework-Demo/actions/runs/49063576707) · [实际 Unity 作业](https://github.com/gonglei007/GGFramework-Demo/actions/runs/49063576707/job/150921960950)

两端确认离线启动跳过游戏服认证，联机大厅使用交接的会话成功读取受保护资料。认证失败、登录后初始化失败和取消都释放本次会话。迟到的登录响应无法恢复旧会话或推进重试。此前本地 Editor 在资源刷新后、打开启动场景前超时，远端干净检出顺利打开场景并完成验证。

[离线与联机启动体验](client-startup-showcase.md) · [回归契约](../ci/unity-regression.json)

## ClientStartup 资源交接独立克隆验收

2026-12-13，使用 Unity `6000.7.0f1` 在相邻的独立 GGClient 与 Demo 克隆中验证 ClientStartup `0.1.0-preview.2` 开发版本。完整本地回归 **11 个阶段全部通过**，Edit Mode **181/181**，其中新增交接测试 **7/7**。Editor 和 Windows x64 Mono Player 的启动断言均为 **12/12**。

- 正常启动把从真实 AssetBundle 读取的 v2 数据交给大厅，大厅卸载时释放。损坏的 v3 仍可回退到 v1 并进入大厅。
- 初始化失败时释放已准备的数据，停留在启动场景。
- 取消立即回收旧数据。旧回调迟到后无法领取交接或推进重试，只有成功的重试可以将自身数据交给大厅。

Demo 改用 GitHub 固定引用后，在独立克隆确认 Unity 解析到同一包源码，Editor 启动断言复跑 **12/12**。[ClientStartup 固定提交 `7c3f47e`](https://github.com/gonglei007/GGFramework-GGClient/commit/7c3f47e9ca44938930c9030b869ed7c4409cc77c)

[启动体验](client-startup-showcase.md) · [回归契约](../ci/unity-regression.json)

## ClientStartup 接入的远端 Unity Regression

2026-12-12，Demo `main` 的 ClientStartup 接入提交 [`ce49fa0`](https://github.com/gonglei007/GGFramework-Demo/commit/ce49fa0e273b03e7fd9c75960d5beba02859bc2c) 在一次性 Windows runner 上使用 Unity `6000.7.0f1` 完成回归，**全部 11 个阶段通过**，包括 Windows Player 构建。Edit Mode 通过 167/167 项，其中 ClientStartup 包级测试通过 5/5 项。[GitHub Actions 运行与验收产物](https://github.com/gonglei007/GGFramework-Demo/actions/runs/48974536330) · [Unity 作业](https://github.com/gonglei007/GGFramework-Demo/actions/runs/48974536330/job/150636703312)

| 检查 | 启动断言 |
| --- | --- |
| Editor（`editor-startup`） | 7/7 通过 |
| Windows x64 Mono Player（`player-startup`） | 7/7 通过 |

- **正常进大厅**：激活并读取 v2 后进入大厅。
- **更新失败回退**：校验拒绝损坏的 v3，读取保留的 v1 后仍能进入大厅。
- **旧回调隔离**：取消立即使本次启动失效。旧回调迟到时无法发布数据或推进重试，重试使用自身的数据完成。

[体验步骤](client-startup-showcase.md) · [阶段配置](../ci/unity-regression.json)

## Effects 标签切换的远端 Unity Regression

2026-12-12，Demo `main` 的提交 [`f26eb51`](https://github.com/gonglei007/GGFramework-Demo/commit/f26eb51395137b2dd983d402877f69140f7a3e18) 将 Effects 切换到 [`v0.1.0-preview.2`](https://github.com/gonglei007/GGFramework-GGRendering/releases/tag/v0.1.0-preview.2)，UPM 锁文件解析到 `8cc91e5`。一次性 Windows runner 使用 Unity `6000.7.0f1` 完成实际 Unity 作业，全部 9 个阶段通过。[GitHub Actions 运行与验收产物](https://github.com/gonglei007/GGFramework-Demo/actions/runs/48925800455) · [Unity 作业](https://github.com/gonglei007/GGFramework-Demo/actions/runs/48925800455/job/150475934857)

| 检查 | Effects 结果 | 阶段结果 |
| --- | --- | --- |
| 包级 Edit Mode | 4 / 4 测试通过 | Edit Mode 阶段通过 |
| Editor 冒烟 | 15 / 15 条断言通过 | 共 119 条通过 |
| Windows x64 Mono Player 冒烟 | 15 / 15 条断言通过 | Player 构建成功，共 118 条断言通过 |

两端断言均覆盖通过 GGResource 异步加载、粒子提前停止与实例复用、2D Sprite 动画和归池重置、暂停时相机震动与缩放复位、全屏闪光／暗角／淡出，以及场景卸载后释放资源并处理加载中取消。Windows Player 冒烟以 `-batchmode -nographics` 运行，验证运行时行为。[体验步骤](visual-effects-showcase.md) · [阶段配置](../ci/unity-regression.json)

## 旧日志与压缩入口迁移回归

2026-12-09 在 Windows / Unity 6000.3.13f1 下，使用 Core `v0.4.0-preview.3` 的 Demo EditMode 回归通过 158 项。覆盖旧 Prefab 组件、实际 ToLua 绑定、旧 SharpZipLib 文本解码、带密码与普通 ZIP 的进度和单次结果回调，以及越界条目拒绝。本轮验证范围为 EditMode。[旧日志与 ZIP 入口](showcase-guide.md#旧日志与-zip-入口)

## 旧 HTTP 与文件下载迁移回归

2026-12-08 在独立 GitHub 克隆验证 [`7fd311a`](https://github.com/gonglei007/GGFramework-Demo/commit/7fd311a7c925e8ee61a37e5a604a5549cc4395e3)。Windows 与 Unity 6000.3.13f1 的本地执行通过全部 9 阶段，Editor 冒烟 97 项，Windows x64 Mono Player 冒烟 96 项。覆盖旧 C#／ToLua HTTP 调用、回调与确认重试，以及下载落盘、等待重试时取消、失败保留文件和单次完成回调。[阶段配置](../ci/unity-regression.json) · [复验步骤](../tools/ci/README.md)

## Audio 与 Persistence 接入验证

2026-12-07 在 Windows / Unity 6000.3.13f1 验证两个可选包从 Core 提交 `10dcb4e` 解析。Edit Mode 131/131，Audio Play Mode 15/15。Editor 与 Windows Player 的冒烟分别通过 49 项和 48 项，均包含声部复用、音乐暂停续播以及连续两轮旧写入冲突和备份保留。Editor 关闭 Domain Reload 连续退出两轮，Windows Player 退出一轮，三轮生命周期检查各通过 39 项，包含音源和临时存档清理。 [体验步骤](optional-core-showcase.md)

## 历史验证

2026-11-22 使用 Core **v0.4.0-preview.1** 的独立克隆通过了七阶段回归。结果对应当时的固定版本，可查阅 [完整记录](verification-2026-11-22/README.md) 和 [报告摘要](verification-2026-11-22/results.json)。随后 Demo 升级到 Core **v0.4.0-preview.2**，加入 [切页代次令牌体验](page-generation-showcase.md)。

验证日期：2026-11-19（Asia/Shanghai）。环境：Windows 11、Unity 6000.3.13f1、Windows x64 Mono Development Player。

| 检查 | 结果 | 本机原始报告（不入库） |
| --- | --- | --- |
| Demo Editor 编译 | 成功 | `unity_project/Logs/showcase-compile-final.log` |
| Core EditMode | 66 / 66 通过 | `unity_project/Logs/showcase-core-editmode.xml` |
| GGUser EditMode | 71 / 71 通过 | 同级 GGUser 工程的 `Logs/showcase-user-editmode-final.xml` |
| GGUser PlayMode | 11 / 11 通过 | 同级 GGUser 工程的 `Logs/showcase-user-playmode.xml` |
| Demo PlayMode 集成冒烟 | 28 / 28 通过 | `unity_project/Logs/showcase-smoke-results.txt` |
| Windows Player 构建 | 成功 | `unity_project/Logs/showcase-player-build-final.log` |
| Windows Player 集成冒烟 | 27 / 27 通过（不含编辑器 Simulation） | `unity_project/Logs/player-visual-verification/player-smoke-results.txt` |
| 1280 × 800 界面截图检查 | 入门、Core、资源、UI、用户页面可显示 | `unity_project/Logs/player-visual-verification/showcase-*.png` |

自动检查覆盖事件取消订阅、状态守卫、对象身份复用、协程与后台回调、资源引用计数和缺失资源恢复、
Simulation、真实 AssetBundle 清单加载、UI 页面返回及窗口清理、登录失败重试、支付三种结果、稳定 UID、
真实回环 HTTP 的成功 / 业务错误 / 503 / 取消与恢复，以及 ToLua 规则执行。

本次修复了测试中暴露的任务超时处置与后台循环退出问题、UI 空对话框与字典遍历问题、
SDK 回调重复和事件顺序问题、GGUser 构造阶段访问 Unity 路径 API，以及旧 ToLua 绑定阻塞 Player 编译的问题。

隐藏窗口的图形截图会出现黑帧，因此最终视觉检查使用可见的交互窗口；保存的预览来自实际 Windows Player。
Unity Search 启动索引器会记录既有 `ArgumentOutOfRangeException`，旧插件仍有弃用 API 警告；
这些没有阻止本次编译、测试与 Player 构建。未覆盖公网服务、真实渠道 SDK、移动设备、WebGL 或生产热更新发布链路。

重跑方法见 [开发者体验指南](showcase-guide.md#自动验证)。

## Core 固定版本发布与独立克隆验证

Core 已发布带注释标签 [`v0.3.0`](https://github.com/gonglei007/GGFramework-Core/tree/v0.3.0)，
对应提交 `c0567a89ebf3837754eaf504ae10e93a184ea146`。
Demo 默认 manifest 使用 `https://github.com/gonglei007/GGFramework-Core.git#v0.3.0`；
Unity 自动生成的锁文件记录 `source: git` 和上述提交 SHA，不包含本地 Core 路径。

验证时从公开 GitHub 仓库独立克隆 Demo，应用待发布的依赖与文档变更；未复制原工程的 Library、
Core 仓库或示例 Bundle。首次启动前确认 Library 和旧相对路径对应的同级 Core 目录均不存在，
随后由 Unity 6000.3.13f1 自动解析包、导入素材、编译脚本并执行以下检查：

| 检查 | 结果 | 本机原始报告（不入库） |
| --- | --- | --- |
| 原工程切换 Git 标签后的 Core EditMode | 66 / 66 通过 | `unity_project/Logs/core-v030-git-tests.xml` |
| 独立克隆首次导入、脚本编译及 Core EditMode | 66 / 66 通过 | 独立工程 `Logs/core-v030-standalone-tests.xml` |
| 独立克隆生成真实示例 Bundle | 成功 | 独立工程 `Logs/core-v030-standalone-bundles.log` |
| 独立克隆大厅 PlayMode 冒烟 | 28 / 28 通过 | 独立工程 `Logs/showcase-smoke-results.txt` |
| manifest、锁文件和实际缓存包版本 | Git 标签 / 提交 SHA / 0.3.0 一致 | `unity_project/Logs/core-v030-release-validation.json` |

独立验证工程位于本机忽略目录 `unity_project/output/standalone-v030/unity_project/`；
首次导入会下载 Unity 包并处理旧示例素材，需要网络和一定导入时间。正常使用只需克隆 Demo，
不需要克隆或配置 Core 源码仓库。
