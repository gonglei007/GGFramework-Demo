# 在 Demo 验证分组热更和 Lua 补丁

主工程直接引用 [preview.17 的 UPM 发行标签](#upm-安装来源)。独立矩阵从核心标签派生同版 HybridCLR 标签。以下本地归档用于源码联调。

## preview.17 本地联调

新增的验收代码使用 preview.17 API。源码阶段先将 GGFramework-GGResource 与 Demo 放到同一父目录，使用干净的验证副本，执行 `python -B tools/pack-hot-update.py --use-local-hot-update`。核对 manifest 与 packages-lock 中三个包的路径及内容摘要，再以同一份 GGResource 为 GG_RESOURCE_SOURCE 运行[独立矩阵](../tools/runtime-matrix/README.md#preview17-源码验证)。归档和本地依赖路径只用于联调。发布后再切换成 Git 标签。

- ToLua 新增三条断言，分别验证启动和健康事件共用启动 ID、重试定向回退仍保留同一运行时，以及首屏通过后再清理退役目录。Editor 和 Windows Player 的两条异步路径都要命中。
- 纯资源验证重复回退。HybridCLR 在真实 DLL 已加载后报告业务失败，下一次离线启动直接回到 v1。安装、故障和恢复使用同一份独立安装根。
- 框架跨进程用例检查提交与清理期间退出、真正未确认退出、旧日志迁移、主日志写入受阻、授权改变和无可用旧版时的救援。性能记录将 restoreMs 与 maintenanceMs 分开。

### preview.17 验收记录

2027-01-02 使用 Unity 6000.7.0f1 在 Windows 本地验证。源码基线为 GGResource `43d72c0` 和 Demo `dab43dd`，叠加本轮改动。隔离验证快照 `147cb93` 仅在本地。核对四包 64 个源码文件，启动工程的核心、Editor 与 ToLua 归档及导入缓存一致，独立矩阵引用同源代码。报告不代表远端 Git 标签验收。

| 验收范围 | 结果 |
| --- | --- |
| 自动化 | 框架 147 项、Demo 工具 118 项、文档锁测试 3 项和包边界检查全部通过 |
| 桌面 | CsAsync 11 阶段、协程 6 阶段。EditMode 351 项，PlayMode 15 项通过 |
| Editor 和 Windows Player | 两条路径各有 308 和 307 条冒烟断言，各含 137 条热更断言。完整启动分别为 CsAsync 196 条、协程 190 条 |
| 恢复 | 两条路径在 262144 字节处中断并跨进程续传。业务状态恢复到 v1。纯资源 3 个进程、HybridCLR 17 个进程通过，含真实 DLL 加载后重复判坏与离线恢复 |
| Android | 三份 ARM64 IL2CPP APK 通过签名及静态检查。主包 98 项测试资源，包含 libtolua.so 和 libggreward.so。另两包均未带入这两份插件。未连接设备运行 |

第一次框架回归暴露了旧的清理预期、测试绑定不一致和主机内存不足。修复用例并错峰重跑通过。Unity 初次导入发现新增测试变量重名，修正后重新打包。首次桌面 Player 在第 125 条检查后达到 600 秒总预算。文件压力测试结束后，在全新目录重跑全部桌面阶段通过，没有增加超时或删除断言。保留首轮失败记录。验收范围不含真机、实际 CDN 和线上业务数据迁移。

三份本地测试 APK 的 SHA-256 如下。

- ToLua 为 `b626a2edf2ddb0269047f51a944967d2e38b24254265277cde65b1b85b0c1162`
- None 为 `815eacec7a7a5e844cf13c6d1638fb375f3fe9e3002231e0e8b649ae86aac7f0`
- HybridCLR 为 `c94b8fb2906e43ada4989e4450fd2493f9384d44470d94954c60de1e8b226ebf`

## preview.16 本地联调

本次源码对应 GGResource 四个 0.1.0-preview.16 包。继续按下节的隔离流程打包，主工程使用核心、Editor 和 ToLua 的同源 UPM 归档，独立矩阵挂载同一份源码。不要在 preview.15 依赖上执行新增验收或把本地归档提交到发行分支。

- 主工程在 Editor 和 Windows Player 核对三个新增断言。上一版授权文件被占用时当前 Lua 版本仍可续签，旧版复验期间改变宿主策略会拒绝切换，提交校验事件与健康确认分开记录。
- 在 [运行时矩阵](../tools/runtime-matrix/README.md#preview16-源码验证)检查 HybridCLR 中断后断网恢复。已下载的 DLL 不等于符合最新发布决策。宿主不能凭队列非空显示安装提示。
- 框架的 Tools/HotUpdate/test_recovery.py 另测进程退出、重放写入意图、强制在线、重复中断和恢复放量。measure_manager.py 用三个版本目录测量完整轮询、晋升与回退。

### preview.16 验收记录

2027-01-01 在 Windows 使用 Unity 6000.7.0f1。验证副本从 Demo `c620763`、GGResource `9e915b0` 加本次热更改动生成。仅在隔离副本中记录了本地验证快照。四包目录共 64 个文件，主工程的 57 个文件与本地归档和实际导入内容一致，独立矩阵使用相同的框架源码。验证期间主分支后来合入的其他变更不在这个快照中。

| 验证项 | 结果 |
| --- | --- |
| 框架工具与跨进程回归 | 141 项通过，覆盖停发、目标替换、意图重放、重新放量、续签冲突和启动失败记账 |
| Demo 工具 | 隔离副本 110 项通过 |
| 桌面主工程 | 11 阶段通过，EditMode 351 项、PlayMode 15 项，Editor 和 Player 各 196 条启动断言 |
| 协程副本 | 6 阶段通过，两端各 190 条启动断言。两种配置均通过续传、中断恢复和整套回退 |
| 热更新 | 两种配置的 Editor 均为 305 条、Windows Player 均为 304 条冒烟断言，每端均含 134 条热更断言 |
| 性能与专项检查 | Player 性能和 13 项专项探针通过 |
| 运行时矩阵 | Windows IL2CPP 纯资源 3 项、HybridCLR 14 项通过，两个独立的 ARM64 APK 均通过静态检查 |

三个 Android ARM64 IL2CPP APK 通过签名和静态检查。主工程核对 98 个样例、libtolua.so 和 libggreward.so。以下摘要只对应这次本地验证产物。

| 模式 | APK 字节 | SHA-256 |
| --- | ---: | --- |
| ToLua | 52,432,926 | `d35c7d81e4539108a4b921d5ab92aa7c7f7c63bdb0cd9dce5bddd55098299fb3` |
| None | 22,225,478 | `a5e6c69f9e761e8b8645e6ef137fd9f998e3facf788c908abeaeaea20bca8ff0` |
| HybridCLR | 23,508,002 | `d854f7e28e45dc64d682352b4efa7869ee5712850b1b8f831c19c5045c838035` |

构建机并发负载下，早期的 IL 后处理退出，EditMode 曾出现系统无法创建线程。使用新输出目录串行重跑后通过。协程 Editor 首次在第 106 条热更检查之后触发停滞判定，相同导入副本重新执行全部六个阶段通过。未延长超时或跳过检查。Android 真机、实际 CDN 和生产业务规模仍需单独验收。

## preview.15 本地联调

主工程使用已发布的 0.1.0-preview.15。日常回归直接打开默认工程即可。仅在验证未发布源码时按以下步骤准备隔离副本，四个热更包必须来自同一份 GGResource 源码。不要把本地归档或临时依赖路径推送到主仓库。

1. 使用同级 GGFramework-Demo 和 GGFramework-GGResource 副本。设置 GG_RESOURCE_SOURCE 指向后者。在 Demo 根执行 `python -B tools/pack-hot-update.py --use-local-hot-update`，核对核心、Editor、ToLua 的归档与包锁。把这次脚本、场景测试和归档记录在隔离副本，方便协程与 Android 流程克隆。
2. 按[完整回归](../tools/ci/README.md)执行桌面、协程回退、Player 性能和专项探针。按[独立运行时矩阵](../tools/runtime-matrix/README.md)检查纯资源与 HybridCLR。构建 Android APK，另记录是否执行真机测试。
3. ReleaseExercise.Protection 中三项新增断言分别检查初检后锁住回退目录时保留 v1、v2 已确认而 previous 目录被占用时不切版或重下、解锁后仍复用 v2。随后真实回退并校验 v1 的表、Bundle 和 Lua。检查失败时先看 public 下的 failure.json 和 nunit-failures.json，后者仅在收集到 NUnit XML 时有用。
4. 运行 `python -B -m unittest discover -s tools/ci -p "test_*.py" -v`，核对预览包、断言契约和失败证据。发布后再整体更换 UPM 引用并重跑，不能用本地包的通过记录代替发行验证。

### preview.15 本地验收记录

2027-01-01 在 Unity 6000.7.0f1 上，以 Demo `0663690` 加本次热更变更创建本地验证快照。GGResource 基线为 `ea7fbfd`，四包使用本地 preview.15 源码。构建期间主分支更新到 `d38ce8c`，ClientStartup 两个锁定提交间的包内差异只有 README。该工作区另跑工具测试 114 项，以下 Unity 结果属于隔离快照。

| 检查 | 结果 |
| --- | --- |
| 框架、Demo 工具、文档 | 框架 135 项、快照工具 110 项、文档包锁 3 项和包边界检查通过 |
| CsAsync | 11 阶段，EditMode 351 项、PlayMode 15 项，Editor 和 Windows Player 各 196 条启动断言 |
| 协程回退 | 6 阶段，验证未安装 CsAsync，Editor 和 Windows Player 各 190 条启动断言 |
| 受保护整套热更 | 两种配置均为 Editor 302 条、Player 301 条冒烟断言，各自包含 131 条 Release 断言，含本次新增的 3 条 |
| 进程中断与回退 | 两种配置均从 262144 字节处续传，完成 v2 安装、丢失内容和回到 v1 的跨进程检查 |
| 其他回归 | Player 性能与 13 个专项探针通过。纯资源和 HybridCLR 结果见[矩阵记录](../tools/runtime-matrix/README.md#preview15-源码验证) |

主 Demo 的 ToLua APK 在中断后使用同一份快照和新目录重新构建，ARM64 IL2CPP、签名、98 个测试资源及 `lib/arm64-v8a/libtolua.so` 校验通过。编译并发峰值 3，符合限制。APK 的 SHA-256 为 `c57174419c7bbee22e3e3f26b97da548e402a07cdbb6c008d1b487660badede7`。本轮三个 APK 均未执行真机验证。

镜像切换故障测试在并发负载下曾超过 30 秒的子进程时限。保留原时限，单独复测和整轮复跑均通过。合成存储基准中 5 万个小文件首次校验约 233 秒，需按目标设备和实际分组复测。CDN 用本地 HTTP 服务验证协议和切换顺序，未连接生产源站。

## preview.14 本地联调（历史）

保留主工程已发布的依赖锁。请在隔离副本里准备同级的 GGFramework-Demo 与 GGFramework-GGResource 目录。四个热更新源码包的版本应一致，均为 0.1.0-preview.14。新增故障用例使用 preview.14，请使用对应的历史锁文件。

1. 在 Demo 根执行 `python -B tools/pack-hot-update.py --use-local-hot-update`，检查 manifest 和锁文件中的核心、Editor、ToLua 本地归档。启动 Unity 导入，确认三个包版本和归档内容。会自动克隆的回归步骤只复制 Git 已跟踪文件，因此测试副本要记录归档、锁文件和相关源码。
2. 运行 `python -B -m unittest discover -s tools/ci -p "test_*.py" -v`，再按[完整回归](../tools/ci/README.md)运行桌面和 APK 流程。Editor 与 Windows Player 的受保护用例会使 previous 的旧授权过期，在 v2 刷新包含 v1 的授权，执行回退后同时核对配置、Bundle 和真实 Lua 结果。
3. 按[独立运行时矩阵](../tools/runtime-matrix/README.md)验证另外两种模式。仅在联调副本中使用本地包。联调完毕后恢复发行标签和对应的锁文件。

### preview.14 验收条件

[本地验证结果与三个 APK 摘要](../tools/runtime-matrix/README.md#preview14-本地验收记录)

- Editor 和 Win64 分别核对 128 条 Release 断言。用独占锁占用稳定版的 .catalog，v2 不得替换 v1，必须出现 rollback-unavailable。解除占用后重试，核对 .grant、v2 的真实输出及回退到 v1 的结果。
- 让 Confirm 返回未完成的任务并取消更新。旧请求不得下载正文，补发迟到回答也不能提交。随后在同一管理器重试并检查正文请求数。
- 在 GGFramework-GGResource 根执行 `python -B -m unittest discover -s Tools/HotUpdate -p "test_*.py" -v`。需要 .NET SDK 和 OpenSSL。重点覆盖缺载荷重新准备、候选占用、同号冲突、离线过期、确认超时和 CDN 完整包、增量包与 Range 响应。CDN 回环测试不接触线上渠道。

## I4-03 资源与商店同版

先重新运行 **GGFramework → Demo → Build Sample Bundles**。内置 v1 和 v2 通过 [发布脚本](../unity_project/Assets/FrameworkShowcase/Editor/BuildHotReleases.cs) 把 I2 原始 JSON 放入 table 组的 `shop.json`，与 `items.csv` 一起发布。清单摘要通过后，[候选工厂](../unity_project/Assets/FrameworkShowcase/HotUpdate/ReleaseShop.cs) 用商店相同的 GGData 规则检查商品、ID 和引用，并核对表内版本、三个分组版本及发布集版本。失败时不提交选择指针。

| 默认回环启动 | 大厅资源 | 奖励表 / Lua Grant(7) | 首次打开配置商店 |
| --- | --- | --- | --- |
| 正常更新或续传成功 | v2 | 20 / 14 | V2 远航护盾，65 金币 |
| 拒绝损坏更新，保留基线 | v1 | 10 / 7 | V1 星露药剂，20 金币 |

大厅复用已解析的表。`Skip shop once` 只跳过预加载，打开商店时仍从同次交接的 JSON 读取。手动切表不修改磁盘上的发布集。这里的同版约束只适用于 Demo 内置启动配置。GGHotUpdate 仍允许发布管理器按组复用快照，旧外部 Bundle 和受保护渠道无需新增字段。

运行 [重启脚本](../tools/ci/Invoke-UpdateRestart.ps1) 检查真实跨进程恢复。先跑原有断点续传，再用八个进程共用另一份隔离安装目录。[八步用例](../unity_project/Assets/FrameworkShowcase/HotUpdate/ReleaseExercise.ShopRecovery.cs) 按顺序检查空间不足、摘要损坏、摘要校验通过但版本不符、无效商品引用、激活前中断、重开再升级、移走 v2 商店文件和离线回退。Editor 和普通 Player 冒烟在提交前取消，独立 Windows 脚本在候选已就绪时结束自己启动的进程，并核查重启后残留目录已清理。

## I4-01 下载前计划

[GGResource 审核回调与预算公式](https://github.com/gonglei007/GGFramework-GGResource/blob/ef1bf2fa6486f43bc60b7e5b224d6336a456438f/documents/hot-update.md#i4-01-下载前审核) · [启动操作](client-startup-showcase.md#跨启动热更新)

主工程使用 preview.17，已包含 [GGResource fa1651b](https://github.com/gonglei007/GGFramework-GGResource/commit/fa1651b449374cd8f36c03da59c9f806d5ba5884) 的审核接口。默认启动进入云海航线，打开启动工具，在本地更新中点击 **Interrupt v2 at 50%**，再点 **Resume v2**。断流时 v1 仍可用。恢复后在大厅异步任务面板查看计划摘要。

- 清单按组和相对路径比较。修改的文件也可能命中已验证缓存。别名只传输一次，每个安装路径分别占用空间。这里的下载量只计算首选方案。
- 断点续传只扣除已落盘的前缀。例中 512 KiB 的载荷剩余 256 KiB 时，安装副本仍需完整 512 KiB。预算还包括其他路径、暂存与默认 16 MiB 预留。
- 只有缺口大于零且退役目录估计能补足时，Demo 才允许提前清理。包会复查活动、上一版、排队项及主镜像指针，再实测余量。仍不足时不请求正文，允许回退的启动可继续使用原版。取消或拒绝不发布候选。
- 回环冒烟用可控余量覆盖少 1 字节、确认期间空间变化、清理后仍不足和恰好够用。实际设备的低存储与异常断电仍需单独验证。

## preview.12 接入与验证

历史基线从 [GGResource ef1bf2f](https://github.com/gonglei007/GGFramework-GGResource/commit/ef1bf2fa6486f43bc60b7e5b224d6336a456438f) 安装三个 Git 包。单独克隆 Demo 即可运行。仅在联调未提交的 GGResource 源码时，才需在相邻目录检出 GGFramework-GGResource，从 Demo 根运行 `python -B tools/pack-hot-update.py --use-local-hot-update` 生成本地 UPM 归档，之后打开 Unity。归档受 Git 忽略。发布前重新生成并检查锁文件，避免混用旧版本。

打包时会将文本文件的 CRLF 统一为 LF，源码检出的换行方式不会改变归档名。运行 `python -B -m unittest tools.ci.test_preview_archives` 可核对两种换行下的归档引用、锁文件和 Mono.Cecil 依赖深度。首次导入后，确认 Unity 没有再次改写 `unity_project/Packages/packages-lock.json`。

受保护启动路径要求 `ToLua / showcase-1 / Immediate`，候选、稳定版和内置授权均须带相同字段。持久目录在渠道和平台后按这三段隔离。无绑定的旧样本只用于普通发布流程。生产使用自己的兼容 ID、公钥和签发端，禁止把测试私钥打入主包。独立工程见[运行时验证说明](../tools/runtime-matrix/README.md)。

preview.12 验收见[三种运行时与 APK 摘要](../tools/runtime-matrix/README.md#f6bb8c9-远端运行时矩阵)和[云海航线启动与交接](showcase-verification.md#f6bb8c9-云海航线启动)。Android 真机验证仍待完成。

## preview.11 可选运行时（历史）

[ToLua、HybridCLR 和纯资源的验证路径](../tools/runtime-matrix/README.md)。当时的主工程通过 UPM 安装运行时、编辑器和 ToLua 三个 preview.11 标签，HybridCLR 仅在独立工程安装。下文的 preview.10 结果只覆盖当时的发布版本。

[热更新交互架构图](https://gonglei007.github.io/GGFramework-Docs/architecture/hot-update-architecture.html) · [v1 切换到 v2](https://gonglei007.github.io/GGFramework-Docs/architecture/hot-update-architecture.html#upgrade) · [v3 校验失败](https://gonglei007.github.io/GGFramework-Docs/architecture/hot-update-architecture.html#digest) · [Lua 语法错误](https://gonglei007.github.io/GGFramework-Docs/architecture/hot-update-architecture.html#syntax)

在 [ClientStartup 跨启动演练](client-startup-showcase.md#跨启动热更新) 中可以中断 v2 下载，重开 Player 并从剩余字节继续。可选 CsAsync 和无包协程共用 GGHotUpdate 与 GGNetwork。双进程脚本和回归入口见[自动验证](client-startup-showcase.md#自动验证)。

## 统一热更新架构图

运行 [Build Sample Bundles](#体验步骤) 生成配置表、AssetBundle 和 Lua 三组内容。跟着图里的发布、下载和激活顺序，查看[构建脚本](../unity_project/Assets/FrameworkShowcase/Editor/BuildHotReleases.cs)和[跨组验收](#跨分组验收)。浏览器演示使用模拟数据，Unity 示例通过本机回环服务读取实际文件。

[![GGHotUpdate preview.5 统一热更新架构图，从分组发布、候选目录清理到整套提交](https://raw.githubusercontent.com/gonglei007/GGFramework-Docs/d78b05f6dea1c02ef80607a8ef3630d7fa8e67b9/images/hot-update-architecture-preview5.png)](https://raw.githubusercontent.com/gonglei007/GGFramework-Docs/d78b05f6dea1c02ef80607a8ef3630d7fa8e67b9/images/hot-update-architecture-preview5.png)

[高清 PNG](https://raw.githubusercontent.com/gonglei007/GGFramework-Docs/d78b05f6dea1c02ef80607a8ef3630d7fa8e67b9/images/hot-update-architecture-preview5.png) · [SVG 源文件](https://github.com/gonglei007/GGFramework-Docs/blob/d78b05f6dea1c02ef80607a8ef3630d7fa8e67b9/images/hot-update-architecture-preview5.svg) · [在线体验统一下载](https://gonglei007.github.io/GGFramework-Docs/architecture/hot-update-architecture.html#download) · [查看候选目录清理](https://gonglei007.github.io/GGFramework-Docs/architecture/hot-update-architecture.html#cleanup)

## 热更新原理图

在[体验大厅](#体验步骤)对照三项读数。v1 的金币、资源和 `Grant(7)` 分别为 10、Bundle v1、7。成功激活 v2 后三项一起变为 20、Bundle v2、14。图中的 129 KiB 仅表示交互页的计划下载量。

[![GGHotUpdate preview.5 热更新原理图，对照 v1 升级到 v2、临时回退和回滚持久化](https://raw.githubusercontent.com/gonglei007/GGFramework-Docs/d78b05f6dea1c02ef80607a8ef3630d7fa8e67b9/images/hot-update-principle-preview5.png)](https://raw.githubusercontent.com/gonglei007/GGFramework-Docs/d78b05f6dea1c02ef80607a8ef3630d7fa8e67b9/images/hot-update-principle-preview5.png)

[高清 PNG](https://raw.githubusercontent.com/gonglei007/GGFramework-Docs/d78b05f6dea1c02ef80607a8ef3630d7fa8e67b9/images/hot-update-principle-preview5.png) · [SVG 源文件](https://github.com/gonglei007/GGFramework-Docs/blob/d78b05f6dea1c02ef80607a8ef3630d7fa8e67b9/images/hot-update-principle-preview5.svg) · [未确认就重启](https://gonglei007.github.io/GGFramework-Docs/architecture/hot-update-architecture.html#restart) · [确认后重启](https://gonglei007.github.io/GGFramework-Docs/architecture/hot-update-architecture.html#persist)

要复现临时回退，请按[体验步骤](#体验步骤)运行 **Run Smoke Tests**，对照 [preview.5 可靠性回归](#preview5-可靠性回归)中的「在线确认内存回退」。[主记录失败](https://gonglei007.github.io/GGFramework-Docs/architecture/hot-update-architecture.html#persist-write)时业务运行 v1，磁盘仍首选 v2。存储恢复并成功提交后，连续两次离线重开都选择 v1。

## preview.10 本地验收

当时的 Demo 使用两个 preview.10 标签。本节记录发布前的本地验收，使用的两个归档与 GitHub Release 附件逐字节一致。

| 验收场景 | 观察结果 |
| --- | --- |
| 首装全量 v2 无稳定版，连续两次未确认就退出 | 第三次取得有效授权后，LoadProtectedAsync 不再尝试 v2。允许回退且具备全量 v1 基线时，恢复 v1 并交还确认回调 |
| v1 已安装，收到含相同 stable 的新授权，放量为零 | 只续签 .grant，旧 VM 保持可用，选择记录不变 |
| 两个选择文件损坏，安全日志正常 | 重新检查存储后备份证据，验证包内基线并修复。重启拒绝低序号授权。选择记录被锁定时不能修复 |
| 历史健康 v2 内容损坏，v1 暂时无法创建，v3 连续启动失败 | v1 被保留并通过离线复验。旧安装在确认后的下一次成功恢复时清理 |
| Lua 规则不返回、持续扩张表、返回小数 | 分别在指令、内存、业务输出检查中止，磁盘选择不变，原 VM 仍可调用 |

运行 [Windows 原生探针](../tools/reward-guard/test_budget.py) 还会在单独进程验证初始化死循环、独立时间上限、nil 和数字字符串。构建与运行范围见 [原生预算适配器](../tools/reward-guard/README.md)。APK 验证会检查 libggreward.so、libtolua.so、ARM64 和实际导出符号。APK 静态检查不能替代设备执行。

### 宿主配置

生产模式由宿主准备 `Resources/FrameworkShowcase/BootstrapGrant.json` 及相应完整文件树。演练只在运行时注入临时授权。Demo 默认 loopback，不包含生产签名材料。强制在线、拒绝回退和授权不可信的路径保持受限。验证时保留 release-safety.json，禁止用删除日志模拟修复。

### preview.10 实测结果

使用 Unity 6000.7.0f1，对同一份隔离快照分别构建 Windows x64 Mono Player 和 Android ARM64 IL2CPP APK。两端的 UPM 缓存、归档和源码逐文件一致。首次编译发现局部变量重名，首次 Editor 冒烟发现 Lua 诊断漏报文件名。修复后从包导入开始重跑，保留原有断言和超时标准。

| 范围 | 本地结果 |
| --- | --- |
| GGResource | 33 项工具与恢复测试、56 项 EditMode 和 3 项 PlayMode 全通过 |
| Demo | CI 工具 44 项通过。Unity 11 个阶段通过，EditMode 313 项、PlayMode 15 项，无失败和跳过 |
| 启动与跨组热更 | Editor 与 Player 各 90 条启动断言。冒烟分别通过 248 和 247 条，其中热更各 103 条，内容和顺序一致 |
| Windows 专项 | 性能、跨进程结算、运动和寻路均通过。独立原生子进程验证加载及调用死循环、5 毫秒时间预算、堆限额和返回类型 |
| 分发与恢复 | 本机 HTTP/1.1 的 404、503 和关闭连接三组各下载 1000 个文件。签名源站演练覆盖增量、续传、灰度、全量、暂停和撤回，五步 Range 均返回 206 |
| Android | 首次导入超时，复用同一快照和缓存，在原 25 分钟限制内重新导入。签名、ARM64、96 项样例文件、两个原生库的符号及去除调试信息后的摘要均通过检查 |

首装恢复用例使用临时签名。业务接入时需提供基线文件和有效授权。本轮未在设备上执行，也未验证生产 CDN 或远端 CI。交互架构图已在 1440、375 和 320 像素宽度回归。

## preview.9 本地验收

当时的 [Demo](https://github.com/gonglei007/GGFramework-Demo/commit/695c62ea921f2a618f9636416bdd3b90eace88d0) 通过 UPM 直接引用两个 preview.9 Git 标签。下方记录使用与 GitHub Release 附件相同的本地归档。

| 操作 | 必须观察到的结果 |
| --- | --- |
| 在空目录分别以 0%、10% 放量启动，桶号 40 | 安装签名内的稳定 v1，重开仍能验签恢复 |
| 相同桶号，放量改为 41% | 安装灰度 v2，候选 VM 在提交前计算 Grant(7) = 14 |
| 从随包的完整文件树和全量签名授权安装 v1，再撤回 v1 | 可以离线安装，撤回后不能重新安装同一基线 |
| 已确认 v1，模拟读取失败并安装 v2，连续两次不确认就退出 | 第三次离线重开仍能加载 v1 的表、Bundle 和 Lua |
| 签名合法的脚本可加载，Grant 返回 nil | 候选失败，磁盘选择记录不变，旧 VM 可继续调用 |
| 首镜像清单正常，50 个不同文件全部缺失 | 串行回归仅切换两次，后续直接访问备用镜像 |

Editor 和 Windows Player 各自要求 96 条 Release 断言。Android 的 102 条热更相关断言还包含其他下载和 HTTP 检查，只有实际运行客户端才能产生这些断言的设备证据。

### 接入受保护环境

按下方预发示例配置 HTTPS 和公钥。可在 StartupSettings 顶层设置 `"useInstallationBucket": true`。Demo 按渠道、平台为本次安装生成并保存 0–99 的桶号。关闭该开关时采用示例的固定 bucket，便于复现边界。分桶只用于放量。

可选包内恢复使用 `Resources/FrameworkShowcase/BootstrapGrant.json`，内容为已签名的全量授权。授权指向的分组文件位于 `ShowcaseBundles/Releases/<group>/<version>/`，Android 需将这些文件列入解包索引。勿在包内放置私钥。Demo 不分发真实业务的授权，自动化通过临时密钥和相同的文件结构验证此路径。allowFallback 开启且在线检查遇到 I/O 问题或没有可用版本时才尝试基线。要求联网且尚未验签时不能使用。签名错误或过期应进入修复流程。

### 本次本地复验记录

Unity 6000.7.0f1 使用隔离工程。运行时归档 SHA-256 前十位为 `7835d585b6`，编辑器为 `608b0d31ea`。本次包含 JSON 发布配置与预览窗口。Windows 和 Android 分别核对了两个归档、UPM 解包文件与源码，并对照 v1、v2 的 JSON 配置和构建入口。其余锁定 Git 依赖使用本机镜像。

| 本地检查 | 实测结果 |
| --- | --- |
| Demo 全流程 | 11 个阶段通过，EditMode 309/309，PlayMode 15/15，无跳过 |
| Editor / Windows Player | 冒烟 236 / 235 条，Release 各 96 条且内容和顺序一致，启动各 90 条。生命周期每轮 44 条，Player UGUI 14 条 |
| Android 开发 APK | 与 Windows 同一隔离快照。ARM64、IL2CPP、签名、libtolua.so、96 个样例文件及内嵌版本两次核验一致。APK SHA-256 为 `29769ee1f8f179fb955cdf96cad359c997c7d5995847bb96c82cbfcfb213aefa` |
| 性能和结算 | Windows x64 Mono 开发版采样 32 个区块，每区块 100 帧。1 个 Player 与 3 个服务进程完成 11 项观测、3 张回执，余额 21 |
| 发布与下载 | 用 JSON 配置生成实际资源，回环 HTTP 验证 v1 全量、v2 灰度、全量、暂停和撤回，五步均通过 Range 206 检查。1000 文件演练中，404、503 和显式关闭连接的 503 分别切换 3、1、1 次，基础重试均为 0 |
| 工具与文档 | GGResource 28 项、Demo 35 项、文档锁文件 2 项通过。交互架构图在 1440、375、320 像素宽度完成场景或恢复检查 |

早期快照曾触发 Editor 冒烟总超时。普通检查保留 100 秒预算，只有新增热更断言通过时才单独计入已用的热更时间。热更仍受 240 秒总限和 40 秒无进展限制。合入 JSON 发布工具后，首次运行在热更之前的 HttpDNS 拒绝响应检查中超时。相同快照按相同阈值从头复跑通过。

旧 APK 的内嵌版本对应合并前的快照，已排除。本表采用合并后重新构建的 APK。制品验收通过后，Unity 临时数据库占用导致脚本在清理目录时返回 1。已单独重试清理并重新校验保留的 APK。本地未运行 USB 真机、生产 CDN 或远端 CI。包内恢复使用临时签名夹具，生产接入仍需准备业务授权与完整基线。

## preview.8 验收

当时的 Demo 通过 UPM 从 GGResource 的两个 preview.8 Git 标签安装运行时和编辑器包。下方本地结果使用与 Release 附件相同的归档。最新 [UPM 安装来源](#upm-安装来源)已包含编辑器发布窗口，首次打开工程时需要能访问 GitHub。

| 验证步骤 | 应观察到的结果 |
| --- | --- |
| Build Sample Bundles，执行 Run Smoke Tests | 编辑器和 Windows Player 各自逐条核验 90 条 Release 断言 |
| 首镜像持续返回 503，备用可用 | 50 个不同摘要的嵌套文件仅换源一次，基础重试预算为 0 |
| 意图文件路径不可写 | 主日志直接持久化禁用项，重开选择 v1 |
| 两条撤回路径均失败 | 当前实例停止加载，写入恢复后先补写再恢复，重开仍选 v1 |
| 强制在线 | 新管理器首次验签前无法离线恢复或手动回滚 |
| 候选工厂抛出业务格式错误 | 两次拒绝达到隔离阈值，第三次不再进入错误工厂，保留 v1 |
| 登录后切换业务场景 | 管理器随 StartupHandoff 移交，大厅场景加载并完成资料读取后确认。验证正常入口仅确认一次 |

受保护入口沿用下方的配置示例。可在 protection 中增加 `"requireOnline": true`。需要离线运行时保留默认值 false。重试通过同一启动组件的等待队列串行进入下载，取消中的旧任务先释放写锁。控件上的“重试”适合验证慢速下载中快速重进。带生产凭据的 CDN、真实用户分桶和真机验证需独立执行。

### 2026-12-26 本地结果

Unity 6000.7.0f1 在隔离工作副本完成 Windows 全部 11 个阶段。Windows 和 Android 的 UPM 缓存与本地两个 preview.8 归档及源码逐文件核对一致。

| 检查项 | 结果 |
| --- | --- |
| Demo EditMode、PlayMode | 298/298、15/15，无跳过 |
| Editor、Windows Player 冒烟 | 230、229 条通过，其中各 90 条 Release 断言内容和顺序完全一致 |
| 启动、生命周期、UGUI | 两端启动各 90 条，生命周期通过，Player UGUI 14 条通过 |
| Windows 性能采样 | 32 个区块，采样 100 帧 |
| GGResource 宿主工程 | EditMode 53/53、PlayMode 3/3。两个新包通过 Demo 验证 |
| GGResource、Demo 工具回归 | 20/20、33/33 |
| 本地源站 | 跨组部分失败重试、回滚通过。v1 全量、v2 10%、v2 全量、暂停、撤回 v2 回到 v1 五步均验证 Range 206 |
| 镜像连续 503 | HTTP/1.1 长连接和显式关闭各 1000 个小文件，各换源一次，基础重试均为 0 |
| Android 调试 APK | ARM64 IL2CPP，43,998,471 字节。签名、96 个样例文件和 libtolua.so 校验通过 |

APK SHA-256 为 `a96c8bcc1a2f3337eb696f900fd791412a004588e59e71a8221ad22dd8e3c0b4`。

首次导入和构建出现超时，并发运行时 Editor 冒烟触及 100 秒上限。Windows 复用已导入的工程串行复跑，单进程上限 3600 秒，冒烟仍按原 100 秒限制通过。Android 预热超时后核对锁定依赖，再执行标准构建方法和 APK 检查。未运行真机、远端 CI 或生产 CDN 验证。额外的 HTTP/1.0 隐式断连压力测试中，连续套接字中止曾耗尽重试预算，接入前需要用目标 CDN 的连接策略复测。

## preview.7 生产保护验证

上一个发布版 Demo 在 Unity 6000.7.0f1 中通过 UPM 直接引用 GGHotUpdate 和 GGHotUpdate.Editor 的 0.1.0-preview.7 发布标签。打开工程后先运行 Build Sample Bundles，再执行 Run Smoke Tests。

### 本地回归

[受保护启动用例](../unity_project/Assets/FrameworkShowcase/HotUpdate/ReleaseExercise.Protection.cs)在回环服务中使用临时测试密钥，加载实际配置、Bundle 和 ToLua。正式路径只需要公钥。运行器分别检查 Editor 和 Windows Player，两个报告均要求 85 条 Release 断言，较 preview.6 新增 7 条。Android 设备运行契约也从同一列表抽取热更断言，构建 APK 本身不产生设备运行证据。

| 场景 | 验收结果要求 |
| --- | --- |
| 发布信任 | 错误签名、缺失授权、过期、错误平台或渠道在激活前失败。正确签名可加载三组内容 |
| 灰度和重放 | 未命中用户保留本地内容。拒绝同序号不同载荷和更旧序号，重启后仍有效 |
| 紧急撤回 | v1 → v2 → 新序号授权 v1 并撤回 v2。模拟 v1 表损坏，离线、手动回滚或更高序号重新指向 v2 均不得激活 v2 |
| 连续版本 | 确认 v1、v2，撤回 v2 后安装使用 v1 资源的新版本集 v3。两次未确认 v3 后重启必须恢复 v1，不能切回 v2 |
| 日志故障 | 让主日志替换失败，断言运行时已关闭且撤回意图已保存。同一管理器和新管理器分别恢复，都只能加载 v1 |
| 续签与边缘 | 相同内容提高授权序号，模拟可用空间为零时不分配安装副本，运行时身份不变。冷启动命中过时授权时拒绝旧序号并恢复本地可信内容 |
| 网络截止时间 | 回环入口停顿 2.5 秒，传输预算 1 秒。下载超时后仍可用原调用令牌恢复本地内容 |
| 登录与取消 | 用真实回环认证阶段完成一次登录，连续两次拒绝凭据、两次在持有登录响应时取消，最后必须仍能正常登录 |
| 启动保护 | v1 确认健康，v2 连续两次未确认，第三次打开隔离 v2 并恢复 v1。确认、隔离、下载和撤回均产生事件 |
| 持久化 | 通过外部入口使用的加载函数执行首次 Lua 调用，在业务确认后重新打开同一根目录 |
| 空间和下载 | 断点只计算剩余增长，散文件所有来源耗尽后不再派发，主备修复后回收过期安装且保留可回滚内容 |

### 预发入口

保留 StartupSettings.json 的场景、超时、重试等其他字段，仅将下列片段合并到配置。用实际预发地址和随应用分发的可信公钥参数替换占位值。示例的固定 bucket 用来复现灰度边界，实际接入应由宿主为安装实例分配稳定分桶。示例客户端版本为 1.2.3，发布分组固定为 table、bundle、asset。

```json
{
  "environment": "protected",
  "updateBaseUrl": "https://cdn.example.invalid/qa/Android",
  "protection": {
    "channel": "qa", "platform": "Android", "bucket": 40,
    "minimumSequence": 1, "failureLimit": 2,
    "keys": [{ "id": "qa-2026", "modulus": "<Base64 public modulus>", "exponent": "AQAB" }]
  }
}
```

启动场景请求 updateBaseUrl 下的 release-sets/protected.json。使用 Application.persistentDataPath/GGFrameworkProtected/渠道/平台，完成配置读取、Bundle 加载、Lua 首次调用和大厅数据初始化后才确认健康。受保护模式只接受 HTTPS。http 模式仍演示原 Bundle 接口，loopback 模式使用内置固定场景。自动化基线保持 loopback，不要携带生产凭据。真实 CDN 演练在独立预发构建中使用 protected 模式。

逐轮记录授权序号、版本、关键业务返回值、transfer 统计、healthy / quarantined / withdrawn 事件。用预发站演练 0%、小流量、100% 和更高序号紧急撤回，断网重启后核对选择与安全日志状态。在 Android 额外复验网络切换、空间不足、就绪前终止、包覆盖安装。测试中重新打开管理器、构建 APK 和实际设备重启分别登记。

## UPM 安装来源

当前 Demo 使用 preview.17 的发布标签，固定到 [GGResource fa1651b](https://github.com/gonglei007/GGFramework-GGResource/commit/fa1651b449374cd8f36c03da59c9f806d5ba5884) 的 `HotUpdate`、`HotUpdate.Editor` 和 `HotUpdate.ToLua`。独立 HybridCLR 工程从同一提交安装 `HotUpdate.HybridCLR`。首次本地验收使用下方打包命令生成的归档。

下表列出当前的 preview.17 四个发布标签，均锁定到 [GGResource fa1651b](https://github.com/gonglei007/GGFramework-GGResource/commit/fa1651b449374cd8f36c03da59c9f806d5ba5884)，包含 [JSON 发布管理器](https://github.com/gonglei007/GGFramework-GGResource/blob/fa1651b449374cd8f36c03da59c9f806d5ba5884/documents/release-manager.md)。

若需联调未发布的改动，可在同级目录检出 GGFramework-GGResource，在 Demo 根目录执行以下命令。它会将主工程的三个包切换为本地归档，提交前请恢复 Git 引用。

```shell
python tools/pack-hot-update.py --use-local-hot-update
```

不带参数仍按原来的离线打包流程同时导出 Transport，需要 Node.js 与同级 GGFramework-GGNetwork。该模式不改 UPM 配置。

| 包 | UPM 来源 | 用途 |
| --- | --- | --- |
| GGHotUpdate | [hotupdate-v0.1.0-preview.17](https://github.com/gonglei007/GGFramework-GGResource/releases/tag/hotupdate-v0.1.0-preview.17) | 受保护激活、启动恢复与整套回滚 |
| GGHotUpdate.Editor | [hotupdate-editor-v0.1.0-preview.17](https://github.com/gonglei007/GGFramework-GGResource/releases/tag/hotupdate-editor-v0.1.0-preview.17) | JSON 规则、差异预览、版本集发布与兼容范围预检 |
| GGHotUpdate.ToLua | [hotupdate-tolua-v0.1.0-preview.17](https://github.com/gonglei007/GGFramework-GGResource/releases/tag/hotupdate-tolua-v0.1.0-preview.17) | 主 Demo 的隔离 VM 和试算 |
| GGHotUpdate.HybridCLR | [hotupdate-hybridclr-v0.1.0-preview.17](https://github.com/gonglei007/GGFramework-GGResource/releases/tag/hotupdate-hybridclr-v0.1.0-preview.17) | 仅 HybridCLR 工程使用，整套更新和回滚均需重启 |
| GGNetwork Transport | [preview.6 传输层](https://github.com/gonglei007/GGFramework-GGNetwork/releases/tag/transport-v0.1.0-preview.6) | 流式写盘、分段请求与响应限制 |
| GGLua | [lua-v0.1.0-preview.1](https://github.com/gonglei007/GGFramework-GGResource/releases/tag/lua-v0.1.0-preview.1) | 由 Demo 的 ToLua 插件提供解释器 |

## preview.5 可靠性回归

本轮在 Editor 和 Windows Player 各增加 10 条必过断言。Android 真机验证契约同步纳入这些断言，构建 APK 本身不代表运行过真机。

| 测试 | 通过条件 |
| --- | --- |
| 在线确认内存回退 | 临时拒绝 v2 后运行 v1。阻塞写盘时不得返回成功，恢复写盘后保留原 VM，更新主备选择记录，连续两次离线重开仍为 v1 |
| 安装中断 | 重启时清理有双标记的孤立候选，保留原版本、回滚版本和缺少所有权标记的目录 |
| 403 | 18 个对象、并发上限 2。首个载荷被拒后不再派发新请求，保留授权异常 |
| 同摘要多来源 | 两组引用同一载荷，首次请求 404，使用另一组路径，确认时只计一个对象 |
| 慢流、停滞、总期限 | 持续有数据的慢流能超过 1 秒，完全停滞的响应触发空闲超时，持续有进度的响应仍受会话总期限约束 |
| 断点预算 | 已验证缓存限额 1 KiB，仍能跨管理器续传 128 KiB 前缀 |

[启动恢复测试](../unity_project/Assets/FrameworkShowcase/HotUpdate/ReleaseExercise.Recovery.cs)和[下载测试](../unity_project/Assets/FrameworkShowcase/HotUpdate/ReleaseExercise.Downloads.cs)由 Run Smoke Tests 执行。回环源站只在本机生成可控的状态码和数据流。正式渠道还需要验证线上 CDN、真机切网与进程回收、可信发布和连续启动异常。

## preview.4 下载回归

[回环源站](../unity_project/Assets/FrameworkShowcase/HotUpdate/TransferOrigin.cs) 在本机随机端口提供真实 HTTP 响应。[下载用例](../unity_project/Assets/FrameworkShowcase/HotUpdate/ReleaseExercise.Downloads.cs) 用固定随机种子生成数据。Editor 与 Windows Player 的回归契约都要求以下 15 项见证通过。每次运行使用独立目录，断点和重试测试在该目录内重建管理器。

| 场景 | 回归判据 |
| --- | --- |
| 传输中断与分段 | 256 KiB 在中点断开，重开后只请求后 128 KiB。检查确认量、进度、速度、剩余量与最终字节。忽略 Range 时从头覆盖，错误 Content-Range 时清除前缀后重新请求 |
| 跨组失败 | 一次确认，后一组失败不激活。重开后只请求缺失的 1 KiB 脚本，先前成功的 Bundle 不再请求 |
| 空间、并发和缓存 | 模拟可用空间为 0 时无载荷请求。8 个不同文件加 1 个别名，服务端并发峰值为 2，相同摘要仅请求一次。缓存裁剪到 8 KiB 后仍可读取激活内容 |
| 请求分类 | 503 和摘要错误共用一个追加请求名额。404 或超长响应切到健康镜像。403 立即终止，不访问下一镜像 |
| 包选择与回滚 | 使用匹配基线的较小增量 ZIP。下一次只变更 1 KiB 时走散文件。连续安装三套后保留两套，并可回滚 |

从下方体验步骤的 **Run Smoke Tests** 运行。搜索报告中的 `Release download`、`Release set` 和 `Release`。单组测试主动指定完整 ZIP 来覆盖损坏回退路径，跨组流程使用自动选择。Edit Mode 还会篡改同长度的增量 ZIP，验证发布工具拒绝切换入口。Android 的资源索引必须列出 v2 三组的 delta.zip，静态检查会读取包内原始字节并核对基线、长度和摘要。

### 下载实测

Unity 6000.7.0f1 Windows Editor Play Mode，前后两版均使用回环 HTTP、相同的合成文件和空业务工厂。每个联网场景各测一轮。以下载荷仅统计文件响应体，不计协议头和清单。新版断线场景让源站支持 Range，另有专门用例验证不支持 Range 的回退。

| 场景 | preview.3 | preview.4 |
| --- | ---: | ---: |
| 2 MiB 文件传至一半断开，含首轮流量 | 3,145,728 B | 2,097,152 B |
| 脚本 503 后再次更新，仅计第二轮 | 2,102,272 B | 1,024 B |
| 4 MiB 文件未变、仅改 1 KiB，旧描述符未提供归档大小 | 4,195,790 B | 1,024 B |
| 首镜像 404，包含成功请求 | 4 次 | 2 次 |
| 503 后返回错误内容，Retries 为 1 | 共 4 次，第四次成功 | 共 2 次，达到预算后停止，未激活 |
| 32 个 8 KiB 文件，每个响应延迟 35 ms，首末请求到达时间差 | 1.531 s | 0.704 s |
| 已激活的 16 MiB 同版本检查，最大 Update 间隔 | 1,059.6 ms | 0.4 ms |
| 离线恢复 16 MiB，最大 Update 间隔 | 2,056.1 ms | 3.5 ms |

首末请求间隔不含最后一次响应与本地安装。Update 间隔用于观察主线程停顿，不能用来推算整体耗时。此次离线恢复的总耗时从 2,056 ms 变为 2,205 ms，完整校验的 CPU 成本仍在。未测量公网 CDN 或移动设备性能。

## 跨分组验收

[构建脚本](../unity_project/Assets/FrameworkShowcase/Editor/BuildHotReleases.cs) 生成版本集。分组名沿用 `asset` 表示 Lua，`bundle` 表示真实 AssetBundle，`table` 表示配置。默认启动从回环 HTTP 服务安装 v1 后尝试 v2，向大厅交付同一版本的表值、资源文本和 Lua 计算结果。显式配置旧版外部 Bundle 入口时仍走原协议。

[场景脚本](../unity_project/Assets/FrameworkShowcase/HotUpdate/ReleaseExercise.Sets.cs) 在独立临时目录中检查整套切换。为便于重复演示，每次启动创建新目录。离线恢复测试会释放并重新创建管理器，复用同一磁盘目录。

| 场景 | 应读到的内容 |
| --- | --- |
| 初次安装和升级 | v1 读取 10、Bundle v1、Grant(7) 返回 7。三组准备完毕后同时切换到 20、Bundle v2、14 |
| 相同版本 | 校验通过后继续使用同一个运行时 |
| 表结构错误、Bundle 清单损坏、脚本损坏或语法错误 | 即便前两组准备成功，仍读取整套 v2 |
| 提交前取消 | 关闭候选 VM，保留旧运行时，离线重开仍为 v2 |
| 显式回滚 | 不请求服务器即可切回整套 v1，再切回 v2 |
| 同尺寸损坏 | 将 v2 配置的 20 改成 99，重开时校验失败，三组共同恢复到 v1 |

### preview.3 恢复故障回归

[故障用例](../unity_project/Assets/FrameworkShowcase/HotUpdate/ReleaseExercise.Recovery.cs) 基于提交过的真实版本目录制造故障。每个目录独立使用。Editor 和 Windows Player 的冒烟报告各需满足 [CI 合约](../ci/unity-regression.json) 中全部 26 条 `Release set` 断言，其中 15 条覆盖新增场景。

| 故障或操作 | 预期结果 |
| --- | --- |
| 单套或双套表文件等长损坏 | 从回环 HTTP 重新安装，旧坏版本不再可回滚 |
| 保留 1.2.3 客户端写入的 baseline、v1，换成 1.3.0 打开同一目录 | 旧两套只允许 1.2.*，不进入工厂。新 v2 允许 1.3.*，安装后离线重开，金币为 20、资源版本为 v2、Lua 返回 14 |
| 截断主记录、两份选择记录同时损坏 | 前者离线修复且仍可回滚，后者需要重新获取入口并准备内容，不使用未选择的目录 |
| 只有 preview.2 格式的主记录 | 离线重开补建备份，删除主记录后仍能恢复 |
| 候选工厂第一次读取 v2 抛出 IO 异常 | 暂用 v1，不修改原选择，重启再次使用 v2 |
| 在选择文件位置创建同名目录，模拟提交失败 | 自动回退可使用只读 v1，写入恢复后下次启动修复。显式回滚须失败且原 v2 继续工作 |
| 撤销 Lua 组授权或更新时拒绝所有组 | 工厂调用次数证明被拒绝的版本未加载，手动回滚同样遵守授权 |

Android APK 静态检查还要求 baseline、v1、v2 三份描述符均有完整的三个组和正确的客户端范围。此处通过切换管理器的客户端版本模拟 APK 升级，未执行手机覆盖安装。设备运行是独立步骤。

## 用 JSON 发布三组资源

1. 在 Unity 6000.7.0f1 运行 `GGFramework/Demo/Build Sample Bundles`。构建器生成真实 Bundle 和 manifest.dat、CSV、Lua，保留两套输入在 `Library/ShowcaseReleaseInputs/`。重建会刷新样例输入，需要长期保留的修改请放在自己的源目录。
2. 选择 `GGFramework/Demo/Hot Update/Open v1 Release Profile`，核对 [v1 配置](../unity_project/HotReleaseProfiles/v1.json)。点「预览差异」，检查 table、bundle、asset 三组，再点「发布到本地目录」。首次练习请使用空输出目录。
3. 打开同一菜单中的 [v2 配置](../unity_project/HotReleaseProfiles/v2.json)，沿用同一输出目录。预览应显示修改 items.csv、shop.json 和 Hotfix/Reward_HF.lua、删除 obsolete.txt、替换 showcasehotfix-v1 为 showcasehotfix-v2。shared.txt 不重复下载。发布后查看 `Build/ShowcaseReleases/release-sets/current.json`，应选中 v2，v1 快照仍在。
4. 点「生成下一版」。只想更新表时，保留 table 的新版本，勾选 bundle 和 asset 的「复用已发布快照」并把这两组版本填回 v2。调整表的源目录，预览后另存为自己的 JSON。再次练习可为 v1 和 v2 指定同一个全新输出目录。

窗口发布与运行时样例分开存放。构建脚本读取同一对配置，在隔离目录发布并检查 v1 → v2 差异，随后生成故障样例和旧接口所需的单组描述，复制到 `Assets/StreamingAssets/ShowcaseBundles/Releases`。手工发布不会切换游戏内回环服务。运行时体验见下文。

*** Update File: D:/Works/GGFramework/GGFramework-GGResource/.ci-output/r26/发布管理器验收

Unity 6000.7.0f1 独立克隆使用 [Editor d869c8f](https://github.com/gonglei007/GGFramework-GGResource/commit/d869c8f184febe2f8f091a21d5a2dda0acb7cc30) 和 preview.8 运行时。Edit Mode 通过 309/309，含 11 项发布配置与窗口测试。Editor 和 Windows Player 冒烟分别通过 230 项和 229 项，差异为 Editor 专用的 Simulation 源资源加载。两端的 90 项 Release 断言一致，覆盖 v1 整套激活、v2 增量切换、拒绝错误候选、取消与离线回滚。

批处理依次读取两份 JSON 发布后，三个组的 deltaFrom 都是 v1。实际构建产物通过 GGResource 的 `Tools/HotUpdate/verify_origin.py` 回环验证，包括上传中断保留旧入口、重试、重复发布、回滚与签名入口。未部署到生产源站。

## 体验步骤

1. 用 Unity 6000.7.0f1 打开 `unity_project`。运行 **GGFramework → Demo → Build Sample Bundles**。除了真实 AssetBundle，这一步还会调用 GGHotUpdate.Editor，在 `Assets/StreamingAssets/ShowcaseBundles/Releases/` 构建 table、bundle、asset 各组内容、版本集、故障样本和一份旧清单。
2. 运行 **GGFramework → Demo → Modules → Play Feature Lobby**。在资源页点「验证热更切换与回退」。等 Bundle 验证结束后，查看表格、Lua 和旧格式验证结果。服务仅监听本机回环地址，安装在本次体验的临时目录。
3. 重跑菜单 **Run Smoke Tests**，或 **Build Windows Showcase** 后以 `--showcase-smoke --showcase-output <独立输出目录>` 启动开发版。按 `ci/unity-regression.json` 检查报告中的必需项。

| 场景 | 验收条件 |
| --- | --- |
| 客户端兼容 | 1.3.0 不匹配 1.2.*，无版本激活 |
| 旧接口 POST | 1.2.3 的 table 请求取得 v1，直接从 ZIP 安装并读取初始值 10 |
| 表格补齐 | v2 ZIP 被故意破坏，只下载一张变化的表，复用 shared.txt，读到 20 |
| Lua 初版 | 在独立 ToLua VM 中加载 Reward_HF.Grant，传入 7 返回 7 |
| Lua 换版 | 换成 v2 后同一调用返回 14，旧文件只保留于 v1 目录 |
| 重复运行 | 相同版本和内容保持原目录 |
| 主动拒绝与修复 | 损坏同尺寸的 shared.txt，拒绝下载后保留原选择，再次同意只补一个文件 |
| 校验失败 | v3 Lua 与 SHA-256 不匹配，继续使用 v2，调用返回 14 |
| Lua 编译失败 | 对独立候选脚本注入语法错误，旧 VM 实例保留，调用仍返回 14 |
| 重新加载 | 重新打开安装目录，确认 v2 无需下载，在新 VM 中调用返回 14 |
| 业务校验 | 宿主拒绝表结构，激活前退出，保留 v2 |
| 取消 | 选定版本前取消，表格仍为 v2 |
| 迁移 | 读取带前导斜线的旧两列 MD5 清单，本地登记 SHA-256 |

[Android 真机验证](android-regression.md) · [构建样例](../unity_project/Assets/FrameworkShowcase/Editor/BuildHotReleases.cs) · [执行更新](../unity_project/Assets/FrameworkShowcase/HotUpdate/ReleaseExercise.cs) · [旧版 LuaInject 适配器](../unity_project/Assets/ggsource/Scripts/Hotfix/LuaInject.cs) · [EditMode 专项](../unity_project/Assets/FrameworkShowcase/Tests/Editor/HotReleaseTests.cs)

## 2026-12-25 preview.7 本地验收

Unity 6000.7.0f1，Demo 基线 `ad572f9`，独立测试副本 `bc8063f1535bf77112c80550763b1346d9c165e7`。本地快照只用于对照报告，未作为远端提交发布。Windows 与 Android 使用相同的锁文件。统一换行符后，运行时包 22 个文件和编辑器包 6 个文件都与源码、归档和两端 UPM 缓存一致。

| 验收项目 | 结果 |
| --- | --- |
| Demo 主回归 | 11 阶段通过，EditMode 288/288、PlayMode 15/15，无跳过 |
| Editor 和 Windows Player | 冒烟分别通过 225、224 项，85 条 Release 断言内容与顺序相同，启动各 90 条，生命周期各 44 条 |
| 独立播放器 | UGUI 14 条，D3D11 采集 32 组数据。该基准不衡量大资源更新时延 |
| Android | ARM64 IL2CPP 开发 APK 43,967,777 字节，签名、libtolua.so 导出和 96 份资源检查通过。未运行真机 |
| GGResource | EditMode 51/51、PlayMode 3/3，发布与跨进程回归 14 项，包括从 preview.6 迁移、密钥轮换及续签损坏拒绝 |
| 工具与源站 | Demo CI 工具 32 项通过。临时回环源站使用本轮导出的资源，5 个授权序号依次演练 v1、v2 灰度、v2 全量、暂停和撤回 v2，均通过 206 分段校验 |

正式放量前仍需在预发 CDN 和目标真机上复验弱网切换、存储耗尽、覆盖安装、进程强杀、撤回与离线救援。观察首个可交互场景的就绪率、启动隔离率、恢复结果和授权拒绝原因。发现已撤回版本重新激活、同一版本反复崩溃或无法恢复健康副本时停止放量。

## 2026-12-25 preview.6 本地验收

Unity 6000.7.0f1 使用本地隔离快照 `4c84a2c8e4a73c3fc2dff017dc37ee598f77afa9`。这是测试副本的标识，只用于对应本地报告。Windows 和 Android 同一份锁文件，逐字节核对了运行时 22 个文件和编辑器 6 个文件。

| 验收项目 | 结果 |
| --- | --- |
| Unity 主回归 | 11 阶段通过。EditMode 288/288、PlayMode 15/15，均无跳过 |
| Editor / Windows Player | 冒烟 218 / 217 项，两端相同的 78 条 Release 断言均通过，启动各 90 条，生命周期各 44 条 |
| 独立播放器 | UGUI 14 条，D3D11 性能采集完成 |
| Android | ARM64 IL2CPP 开发 APK，签名、libtolua.so 导出及 96 份资源通过。未执行真机 |
| 自动化 | Demo CI 工具 32 项，GGResource 发布与进程恢复 9 项 |
| 本地源站 | 使用实际 Demo 制品演练 v1 全量、v2 灰度 10%、v2 全量、停止新增、撤回 v2 并回 v1。每轮验证 206 分段与清单 |

APK SHA-256 为 `0ae3bff4b7e547a78b096c5dd6d73b95cc016833c979604c74a23cbd7f74ea03`。首轮发现下载提前中止会遗漏已完成分组回调，修复后保留原断言重跑通过。签名测试使用临时密钥，CDN 检查使用本机回环服务。实际预发边缘、Android 弱网、系统回收及正式监控告警仍需单独验收。

## 2026-12-25 preview.5 本地验收

Unity 6000.7.0f1，Demo 基线 `7214e18`。Windows 与 Android 使用同一隔离副本的 Git 树 `cd48b3cfd01476dcebbf8f8cafa49e5f387dce34`，仅用于本地验证。两个 PackageCache 均已逐文件比对运行时的 20 个文件和编辑器包的 6 个文件。Transport 使用锁文件指定的 preview.6。

| 范围 | 实测结果 |
| --- | --- |
| 进程恢复与发布 | 5 项工具测试通过。覆盖复制、准备选择记录、替换主记录、镜像写入后退出，及旧版字段兼容和拒绝不一致的描述符 |
| 发布源站 | 实际 Editor 产物通过增量包检查、上传中断、幂等重发、统一入口切换和回滚 |
| Demo 工具 | Python 测试 32/32，包含缺失热更断言时拒绝真机报告 |
| Unity | 11 个阶段全部通过。Edit Mode 287/287，Play Mode 15/15 |
| Editor 与 Windows Player | 冒烟 205 / 204 项，各含 65 项 Release 断言，其中下载 21 项、版本集 30 项。启动各 90 项、生命周期各 44 项，Player UGUI 14 项。D3D11 通用性能契约通过 |
| Android | ARM64 IL2CPP 开发 APK 签名、元数据、libtolua.so 和 11 个导出、96 项索引检查通过。额外核验 7 套清单的 21 个分组引用与归档内容。未运行真机 |

APK SHA-256 为 `175a58ba959769b181766f0e9222a055a1e3cec0f7d93ea403062d5dc797a29e`。以上数据来自本地回环源站和开发构建。正式 CDN、发布签名、灰度策略、真实设备和连续启动崩溃恢复仍需单独验收。

## 2026-12-24 preview.4 本地验收

Unity 6000.7.0f1。桌面与 APK 使用同一个隔离项目快照，Git 树为 `5a697aa3a497407a987b0e8ce59fe7fc07055135`。三个本地 UPM 包逐文件对照两个平台的 PackageCache。Android 冷导入使用本机 Git 仓库中与锁文件一致的 20 个依赖提交，未改变锁文件。该快照仅用于验证，未发布版本标签。

| 范围 | 验收结果 |
| --- | --- |
| 发布和 CI | 25 项 CI 工具测试通过。用本轮资源执行 `verify_origin.py`，验证增量包长度与摘要、上传中断、幂等重发、跨组单入口切换与回滚 |
| Android ARM64 IL2CPP | 开发 APK 签名、元数据、libtolua.so 及 11 个 Lua 导出、96 项资源索引通过。逐一核验 7 套总清单引用的分组清单、文件与归档。APK SHA-256 为 `bd296940f81dbdfc96d0c4ece20a2d2abf73d1c059e6684c327535063b7f3812`。未执行真机测试 |
| Windows 完整回归 | 11/11 阶段通过，Edit Mode 280/280，Play Mode 15/15 |
| Editor / Windows x64 | 冒烟分别通过 195 项和 194 项，各含 15 项下载和 26 项跨组检查。两端启动各 82 项，生命周期各 44 项，Player UGUI 14 项 |

前两轮在生命周期测试完成后遇到 Unity Data Store 共享状态未释放，导致下一阶段初始化失败。最终使用工作区的 [Windows 回归脚本](../tools/ci/Invoke-UnityRegression.ps1) 等待所属导入进程退出，再从头执行所有阶段。此脚本在隔离项目快照之外，验证时文件 SHA-256 为 `ac6343e04b4d99a3e84dd7b05b5322d6d09f66dfc82481e780629e2c4327aaa0`。未通过跳过阶段或重放旧报告获得结果。

## 2026-12-24 preview.3 本地验收

Unity 6000.7.0f1 从 Demo 的独立快照执行。代码、UPM 和测试契约对应 Git 树 `cd84616247b6021c1ae7d85e753fdaf6bd7337f8`。已逐文件核对两个压缩包、两端 Unity PackageCache 与 GGResource 工作区源码。测试使用本地候选包，未发布新标签。

| 范围 | 验收结果 |
| --- | --- |
| 发布与 CI | 24 项 CI 工具测试全部通过。对本轮示例资源运行 `verify_origin.py`，上传中断、续传、重复发布、单入口切换和回滚通过 |
| Unity 桌面回归 | 11/11 阶段通过，Edit Mode 280/280，Play Mode 15/15 |
| Editor / Windows x64 | 冒烟分别通过 180 项和 179 项，各包含 26 条跨组检查。两端启动各 82 项，生命周期各 44 项，Player UGUI 14 项 |
| Android ARM64 IL2CPP | APK 签名、元数据、libtolua.so、11 个 Lua 导出和 85 个资源索引条目通过检查。逐个复验包内 7 套总清单引用的分组清单摘要、文件长度及 SHA-256。APK SHA-256 为 `05f5960656fb9eeb969b65f4eb018cd92ddc2557285fb9b1e6284400908c2a38`。未执行真机测试 |

早期并行构建时 Editor 粒子特效检查超时。错开 Android 编译后该项通过。新增恢复用例使整个热更序列可能超过原有的 40 秒总时限。[冒烟执行器](../unity_project/Assets/FrameworkShowcase/ShowcaseSmoke.cs) 现按已经通过的断言计时，连续 40 秒没有新断言或总计超过 240 秒就报错，并输出最后一项。原断言和其他模块的超时未变。以上结果来自修改后的完整重跑。

## 2026-12-23 跨组本地验收

Unity 6000.7.0f1 在隔离目录中运行。两个测试副本的 Demo Git 树均为 `c8c46fe9145d87e436b512dc0fd3d301e8eff112`，构建时逐文件比对本地 UPM 包。版本集的四个失败样本用于演示，实际发布只选择通过验证的正常版本。

| 环境 | 结果 |
| --- | --- |
| 发布工具 | 用真实构建产物运行 `Tools/HotUpdate/verify_origin.py`。模拟 Bundle 上传中断后旧入口不变，续传只替换总入口，重复发布零写入，整体回滚通过 |
| CI 脚本 | 24 项测试通过，含缺少版本集入口和跨组回退证据的拒绝测试 |
| Unity 回归 | `Invoke-UnityRegression.ps1` 的 11 个阶段全部通过，EditMode 280/280，PlayMode 15/15，HotReleaseTests 19 项包含在 EditMode 中 |
| 编辑器与 Windows x64 | 冒烟分别通过 165 和 164 项，均含 11 条跨组检查。两端启动各通过 82 项，涵盖大厅 v2 数据交接和 v1 整套回退 |
| Android ARM64 IL2CPP | APK 签名、元数据、libtolua.so 和 84 个索引条目通过检查。另从 APK 内逐个核对 6 套清单及各组文件长度和 SHA-256。未执行真机测试 |

APK SHA-256 为 `57af701b89c6972cd0ea73df856b9858f933f67cf67dab962494f50758827321`。独立试跑时编辑器搜索索引初始化曾报错并触发冒烟超时。正式回归使用现有合约指定的图形模式、超时和断言，完整通过。验证仅使用本地回环服务，未发布至线上源站。

## 2026-12-22 首次本地压缩包验收

基于 Demo `31760b0`、GGResource `0050ea6` 的本地变更，对照 WJSanGuo2 客户端 `841920c59`。包版本均为 `0.1.0-preview.1`，[当时的本地打包脚本](https://github.com/gonglei007/GGFramework-Demo/blob/399c643141ff49fe3afc4f535ce57c6e4fbfeefb/tools/pack-hot-update.py) 后由 [manifest](../unity_project/Packages/manifest.json) 和 [锁文件](../unity_project/Packages/packages-lock.json) 解析。已逐份核对压缩包、Unity PackageCache 与资源仓库中的 C# 和程序集定义。

| 运行项 | 本机结果 |
| --- | --- |
| Build Sample Bundles、Build Windows Showcase | 成功 |
| EditMode | 267/267，含 HotReleaseTests 17/17 |
| Editor 冒烟 | 151 项通过，129 项必需检查齐全 |
| Windows x64 开发版冒烟 | 150 项通过，129 项必需检查齐全 |
| GGResource 的 Tools/HotUpdate/verify_origin.py | 真实构建产物上传、回读、中断、续传、重复执行、回滚及 Lua 文件验证通过 |

本次运行覆盖本地 HTTP 和 Windows 测试环境。原项目的业务补丁、线上渠道、移动设备、IL2CPP、公网 CDN 及发布凭据均未参与。编辑器首次初始化搜索索引时记录过 UnityEditor.Search.SearchDatabase 异常，冒烟运行仍正常结束，热更新检查均通过。
