# 热更新运行时矩阵

## preview.17 验证

主工程的核心、Editor 和 ToLua 使用 Git 标签，独立矩阵从锁文件读取相同提交。示例和预期见 [联调手册](../../documents/hot-release.md#preview17-本地联调)。Windows 纯资源执行 3 个独立进程，回退时重放同一目标指令，仍为 v1。HybridCLR 执行 17 个进程，保留下方 14 个场景并新增以下演练。

| 阶段 | 预期结果 |
| --- | --- |
| business-arm | 独立目录安装并确认 v1，缓存 v2，续签 v1 |
| business-fail | 停止回环服务器，加载 v2 真实 DLL，读取配置与 Bundle。模拟首屏判坏，连续两次上报同一个启动 ID。v2 被隔离，健康版仍为 v1，禁止同进程重载 |
| business-recover | 再启一次进程，仍然断网，恢复 v1 的全部分组并确认健康 |

Android 产物只做构建、签名和静态检查。这些步骤不会执行 APK 内的业务代码。

## preview.17 发布标签

主工程通过 [UPM](../../documents/hot-release.md#upm-安装来源) 固定核心、Editor 和 ToLua。独立矩阵由核心引用派生 `hotupdate-hybridclr-v0.1.0-preview.17`，校验四个包均指向 GGResource 提交 `fa1651b449374cd8f36c03da59c9f806d5ba5884`。

## preview.16 源码验证

按 [本地联调](../../documents/hot-release.md#preview16-本地联调)准备同源包。纯资源执行 3 个 Windows 进程场景，HybridCLR 执行 14 个。新增的三个阶段使用独立安装目录。

| 阶段 | 预期行为 |
| --- | --- |
| pause-arm | 安装并确认 v1，缓存 v2，当前进程继续使用 v1 |
| pause-interrupt | 序号 3 暂停放量，在 v1 续签完成、选择文件尚未切换时取消本次更新。检查队列仍在，没有打开运行时 |
| pause-offline | 关闭回环服务器后另开进程。检查 promotion-held 与序号，配置、Bundle 和真实 DLL 入口都属于 v1 |

该矩阵使用 Windows IL2CPP Player。Android 部分验证两种独立 APK 的静态内容。主工程另测 ToLua APK。

2027-01-01 在 Windows 使用 Unity 6000.7.0f1，纯资源 3 项、HybridCLR 14 项进程场景全部通过，包括上表三项。两个 ARM64 IL2CPP APK 通过构建、签名和静态检查。矩阵与 Demo 使用同一版本的源码，未执行 Android 真机测试。

## preview.15 源码验证

按[本地联调](../../documents/hot-release.md#preview15-本地联调)准备同源包。矩阵显式要求健康回退基线并设定 60 秒授权余量。None 和 HybridCLR 在不同安装根运行，Windows 逐进程校验激活、重启和回退。HybridCLR 另外检查加载异常、失败计数与隔离恢复。Android 构建及静态检查不能证明设备端运行结果。

2027-01-01 隔离验证使用本地同版包。纯资源通过 3 项 Windows 进程检查，HybridCLR 通过 11 项，两个 Android APK 均通过构建和静态检查。这些记录不包含 Android 真机运行。

## preview.15 发布标签

主工程直接使用 [UPM 发布标签](../../documents/hot-release.md#upm-安装来源)。独立工程依据核心标签选择 `hotupdate-hybridclr-v0.1.0-preview.15`。四个标签必须解析为同一个 GGResource 提交 `9e915b03188222815f44b55f19ad27d5815d9a71`。主工程不挂载 HybridCLR。远端完整验收启用 `runtime_matrix` 或在提交说明中包含 `[runtime-matrix]`。

### preview.14 源码验收（历史）

先按[本地联调](../../documents/hot-release.md#preview14-本地联调)在隔离工程中生成同版归档，设置 `GG_RESOURCE_SOURCE` 指向相同的 GGResource 源码。矩阵启用 `requireRollback`，验证纯资源与 HybridCLR 的 v1 健康确认、携带稳定版授权的 v2、重启和回退。检查每次进程结果，尤其是不可逆加载异常后的隔离和离线恢复。Android 只验证构建产物。运行发行版本时使用 Git 标签和锁文件，不需要本地归档。

### preview.14 本地验收记录

2026-12-31 在 Windows 使用 Unity 6000.7.0f1 验证。基于 Demo `b8c668f`、GGResource `ef1bf2f` 加本次改动。验证使用隔离副本，主工程实际导入的三份本地归档共 57 个文件逐一核对，独立工程直接挂载同一份源码。这次本地验收时主工程发行依赖仍为 preview.13。

验收过程中另有星轨挑战改动合入 Demo `a3ed6f8`。该基线复跑工具测试 106/106，核对 Editor 和 Player 冒烟契约以及两个热更用例源文件与验收副本完全相同。下表中的 Unity 结果对应 `b8c668f` 联调快照，不包含后来扩充到 196 条的启动测试。

| 项目 | 结果 |
| --- | --- |
| 工具与故障注入 | GGResource 81/81，Demo 106/106，Docs 依赖锁 3/3，包边界检查通过 |
| CsAsync | 桌面 11/11 阶段，EditMode 351/351，音频 PlayMode 15/15，Editor 和 Player 启动各 183 条 |
| 协程 | 独立副本 6/6 阶段，Editor 和 Player 启动各 177 条 |
| 两种后端的冒烟与重启 | 每种后端 Editor 299 条、Player 298 条，分别含 128 条 Release。256 KiB 断点恢复和八步商店跨进程演练通过 |
| 独立 Windows IL2CPP | 纯资源 3/3，HybridCLR 11/11，包含真实 DLL 加载后注入异常、再次尝试、隔离和离线恢复 |
| 其他 | 性能检查和 13 个专项探针通过，包括导入恢复、候选切换和启动恢复 |
| Android | 三个 ARM64 IL2CPP APK 通过签名和静态检查。主包检查 98 项样例、libtolua.so 与 libggreward.so，另两个包均无这两个插件 |

| 模式 | APK 字节 | SHA-256 |
| --- | ---: | --- |
| ToLua | 52388698 | `30d0abdccd3d012548bf30c8f649b7f8566b75ee78220507e531239811956863` |
| None | 22211974 | `fb4a9da05e8edce1482c262acd908d5f7124632bb287ea9785e023d333219563` |
| HybridCLR | 23490718 | `921af45b01e1f6017d424b7be4d9533d07d377e9afb552e55f0a28c1d7305d75` |

主包 Android 冷导入出现一次 UDS 关闭超时提示。Editor 退出码 0，等待后无残留进程，后续构建和检查正常。早期工具试跑出现一次 .NET 子进程 30 秒超时，改用独立临时目录后全套通过，未放宽用例断言。CDN 使用回环测试，未连接生产节点。Android 仅验收到 APK，未执行真机测试。

## preview.13 历史验证重点

主工程通过 UPM 引用 preview.13 的核心、Editor 和 ToLua 标签。独立工程根据核心标签推导 `hotupdate-hybridclr-v0.1.0-preview.13`，校验四包都锁到 `ef1bf2fa6486f43bc60b7e5b224d6336a456438f`。版本包含 I4-01 下载前计划。运行已发布版本无需设置本地源码路径。

主工程通过本地归档联调时，独立工程使用同一份 GGResource 源码。设置 `GG_RESOURCE_SOURCE` 为该仓库的绝对路径，按下文命令运行两个模式和两个目标。

- Windows 的 v2 签名同时授权稳定版 v1。后续进程把最低序号提高到 2，旧的单独 v1 授权失效。覆盖 v2 激活、申请整体回退和断网恢复。None 共启动 3 次。
- HybridCLR 共启动 11 次。原有 6 次覆盖正常链和真实业务入口抛错。另用独立数据目录执行 `load-arm → load-first → load-retry → load-second → load-recover`。在加载完真实 AOT 元数据和两份 DLL 后，由测试工厂注入 FileLoadException，检查首次失败计数、重启后重新排队、第二次隔离和最终断网恢复 v1。此处模拟加载异常，不要求向产品交付损坏的 DLL。
- Android 分别构建签名 APK，检查 ARM64 和原生插件隔离。APK 检查不覆盖设备端 DLL 加载或后台恢复。

### preview.13 本地验收记录

以 Demo `ae015c9` 和 GGResource `229e9e8` 为基线，加上 preview.13 变更，在隔离副本中使用 Unity 6000.7.0f1 验证。主工程的 UPM 归档与实际导入内容逐文件一致。矩阵工程使用同一份框架源码。并行开发中的下载计划改动不在此次验收范围内。

| 检查 | 结果 |
| --- | --- |
| GGResource 跨进程和发布测试 | 53 项通过。包括续签落盘前受阻、落盘后退出、密钥轮换、已撤回版本禁止续签、候选目录缺失、同号冲突和发布前缀隔离。 |
| Windows 主 Demo | 11 个阶段通过，EditMode 347 项，PlayMode 15 项。Editor 与 Player 冒烟分别 273 和 272 条断言，各含 110 条 Release 断言。 |
| 无 CsAsync 副本 | 6 个阶段通过。两种后端均从 262144 字节处跨进程恢复。 |
| Windows IL2CPP | None 3 次、HybridCLR 11 次独立进程全部通过。两种模式的回滚均要求稳定版使用 v2 中的新授权。 |
| Android ARM64 IL2CPP | 三包通过签名和静态检查。ToLua 核对 96 项样例及原生库，另两包排除 ToLua 和奖励插件。未执行设备端运行。 |

若生成 HybridCLR 文件时意外中止，下一轮可能继承 Gradle 项目导出设置。构建器会显式关闭该设置和 AAB 模式，并要求 APK 是实际文件。若上次留下了名为 `Matrix.apk` 的目录，保留现场并改用新的输出目录。此次中断后在原 HybridCLR 工程恢复构建，已通过 APK 复验。

| 本地制品 | SHA-256 |
| --- | --- |
| ToLua | `8bf752feb278867fcb204e5500229218c8fe3a5c6688ecad7954a08639ba585e` |
| None | `bd1a29a60941d15ad1ea5d2e804652e64f7299525492a3ebf37c384ef24fba74` |
| HybridCLR | `3b5e604b3f7ca9b2e49bfb5c59c0f9eee3b892d27a4413b10f52ea0b8e1e3af0` |

## preview.12 发行基线

这里的两个最小 Player 和主 Demo 分开构建。主 Demo 自带历史 ToLua 脚本和原生插件，切换一个布尔字段无法证明最终安装包移除了它们。通过独立 Unity 工程验证依赖边界，同时复用 GGHotUpdate、Release Manager 构建器、真实 AssetBundle 和签名授权。

| 工程 | 主包 | 版本集 | 预期 |
| --- | --- | --- | --- |
| unity_project | ToLua、GGLua 与预算插件 | table、bundle、asset | 真实脚本 7 → 14 → 7 |
| None | 无 Lua 和 HybridCLR 包 | table、bundle | 金币 10 → 20 → 10，主包计算始终为 7 |
| HybridCLR | IL2CPP、HybridCLR 10.0.0、补充元数据 | table、bundle、code | 先保留 v1，重启后返回 14，再重启回到 7 |

## preview.12 重点检查

I4-01 初次联调使用 [GGResource 4330403](https://github.com/gonglei007/GGFramework-GGResource/commit/433040337f372fe7bf672358ac9ce472fbc7a6da)，独立工程按主工程锁文件中的完整 SHA 安装配套包。以下为标签模式的历史基线。

Demo 通过 UPM 固定到 [GGResource 26d6029](https://github.com/gonglei007/GGFramework-GGResource/commit/26d6029806ea2dcaa7d2e594a51c9f4e64e882c0)。独立工程从主工程的版本标签推导 `hotupdate-hybridclr-v0.1.0-preview.12`，并校验四个包的提交号一致。仅当主工程改用本地归档时，独立工程才从相邻 GGResource 挂载包源码。

- 两个平台均生成 MatrixMath、MatrixRules 两个 DLL。MatrixRules 调用 MatrixMath。发布工具验证顺序、程序集身份、入口签名、AOT 元数据、桥、泛型输入和目标平台，并把主包指纹写入 MatrixHost。日志必须出现 MATRIX CONTRACT PASS。
- 在 Unity 6000.7.0f1 的默认 .NET Standard 2.1 目标下，规则 DLL 可能引用裁剪后已移除的 `netstandard.dll`。发布器会逐一核对这些类型是否仍在主包的 `mscorlib`、`System` 或 `System.*` 程序集中。遇到 `unresolved netstandard types` 时，检查对应平台的裁剪产物与类型保留规则。游戏程序集仍须按依赖顺序提供，版本也必须匹配。
- HybridCLR 在正常链之外使用自己的状态目录执行 arm、fault、recover。fault 向真实 DLL 传入负数并验证异常、清队列和重启要求，recover 离线启动已确认的 v1。正常链和故障链共用同一批签名内容，断网后不再签发。
- 纯资源组不安装代码适配器。Android 截止 APK 检查，不能用构建结果推断设备启动行为。

## f6bb8c9 远端运行时矩阵

2026-12-30，[GitHub Actions · Unity Regression](https://github.com/gonglei007/GGFramework-Demo/actions/runs/52763531967) 在 Unity 6000.7.0f1 通过。主工程使用公开 Git 标签，`Verify optional runtime matrix` 另构建两个独立工程。主工程的双路径统计和云海航线补验见[大厅验收](../../documents/showcase-verification.md#f6bb8c9-远端验收)。

| 模式 | Windows 实际执行 | Android ARM64 静态检查 |
| --- | --- | --- |
| 主工程 ToLua | 表、Bundle 和 Lua 一起切换，奖励 7 → 14 → 7。候选失败保留旧 VM，离线回退可用。 | `android.json` 通过签名、96 项资源、IL2CPP 元数据及两份原生库校验。 |
| None | IL2CPP 三个进程 `install → rollback → reopen`。金币 10 → 20 → 10，主包计算始终返回 7。 | 签名与 ARM64 ELF 通过，未打入 ToLua、奖励插件或 HybridCLR 运行时。 |
| HybridCLR 10.0.0 | IL2CPP 六个进程通过。正常链验证延迟生效，故障链验证入口异常后的恢复。 | 签名与 ARM64 ELF 通过，`libil2cpp.so` 含 HybridCLR 标记，未打入 ToLua 或奖励插件。 |

Windows 和 Android 均通过 HybridCLR 发布契约检查（`MATRIX CONTRACT PASS`）。按 `MatrixMath → MatrixRules` 加载，反例覆盖平台不符、缺失 AOT 元数据、桥接或泛型输入不全、宿主指纹不符、程序集顺序错误、入口签名错误和 DLL 身份不符。

- **正常链**　`install` 将 v2 入队，当前进程仍返回 7。`rollback` 离线重启后返回 14，申请回滚时仍运行 v2。`reopen` 再次离线启动才返回 7。
- **故障链**　独立目录中 `arm` 准备候选。`fault` 触发真实 DLL 入口异常，确认 `RequiresRestart` 为真、`Active` 为空、队列已清空。`recover` 在下一进程离线恢复已确认的 v1。

<details>
<summary>本次构建的 APK SHA-256 和 HybridCLR 宿主指纹</summary>

| 产物 | 标识 |
| --- | --- |
| ToLua APK | `03f1eecb681de3f2603d2608cf5c981b92c176bae29931000e332d4dda70f00a` |
| None APK | `69a33ddcf9bec843ff438f8f4df5dc7ca5555f273dda3530a53c5a85b1073d6c` |
| HybridCLR APK | `6a7554acd10951a63b3aecb2941dbad58aede19f38ee0dc0442e5de8f785173a` |
| Windows x64 宿主 | `hybrid-0b01b881af52243a1bf0dccc4462fc635d4ae8be2a25dd4334bcbb565c3d0c12` |
| Android ARM64 宿主 | `hybrid-cba3c023d063fe78e05b68f6b3fe012e0ecc6c7605bda42cf79e2fd5a6111d65` |

</details>

主包报告为 `NotRun`，独立包日志为 `MATRIX APK STATIC PASS`。三包在 Android 真机上的安装、冷启动、实际切换、断网、强杀重启和回滚均待验。主包还需[分别验证切后台和切网](../../documents/android-regression.md#i3-03-真机切后台与切网)。

## preview.12 本地验收记录

2026-12-30，Unity 6000.7.0f1。主 Demo 基于 f66bf15 加本次改动，使用本地 UPM 归档。Windows 和 Android 在两个私有验证副本中构建，两个副本的 Git 树一致。运行时矩阵直接引用相邻的包源码。

| 验收范围 | 结果 |
| --- | --- |
| GGResource / Demo 工具 | 44 / 101 项通过。覆盖高序号误投、重复轮询 100 次、续签、临时读故障、入口异常、回退覆盖和包锁稳定性。 |
| 主 Demo | Windows 11 个阶段通过。EditMode 347 项，PlayMode 15 项。Editor 和 Player 冒烟分别 272 和 271 项，其中各含 109 条 Release 断言。 |
| None | Windows IL2CPP 安装、离线切换与回滚、重启恢复通过。 |
| HybridCLR | 两个目标均通过发布契约检查。Windows IL2CPP 六次独立进程通过，含真实 DLL 入口异常、清队列和下一进程恢复。 |
| Android ARM64 | 三种模式分别构建签名 APK 并校验原生库隔离。ToLua 校验 96 项清单、libtolua 和 ggreward。未执行设备端启动、断网和强杀测试。 |

复验时记录各平台的 host、APK SHA-256 和实际激活版本。测试密钥及回环 HTTP 只用于隔离测试。上线前在目标设备和正式签发链路另验。

## preview.11 本地验收记录

Unity 6000.7.0f1 使用同一份主 Demo 源码和三个本地 UPM 归档完成 Windows 11 个阶段及 Android 构建。EditMode 348/348，PlayMode 15/15，编辑器冒烟 272 项，Windows Player 冒烟 271 项。覆盖带签名的 ToLua v1/v2 安装、健康确认和回滚。ToLua ARM64 APK 通过签名、原生库、导出函数和 96 项清单检查。

纯资源和 HybridCLR 各通过 Windows IL2CPP 的 install、rollback、reopen 三个独立进程以及 Android ARM64 APK 静态检查。HybridCLR 实测加载两份不同的 MatrixRules.dll，验证排队不改变当前读数及断网后跨进程切换。Android 未运行真机。主 Demo 与两个独立工程的包依赖分别验证，切换模式需要重新构建对应主包。

## 复现

主 Demo 可单独运行。执行独立矩阵还需要 GGResource 的签发工具，在同级目录检出 GGFramework-GGResource 的 `433040337f372fe7bf672358ac9ce472fbc7a6da`，或将 `GG_RESOURCE_SOURCE` 指向该版本的仓库根目录。使用 Unity 6000.7.0f1，Windows IL2CPP、Visual Studio C++ 和 Android Build Support。设置 `GGFRAMEWORK_UNITY_EDITOR`、`GGFRAMEWORK_PYTHON`，安装 OpenSSL 或 Git for Windows。以下命令从 Demo 根执行，使用新的输出目录。

```powershell
./tools/ci/Initialize-DemoPackages.ps1 -ProjectPath "$PWD/unity_project" -Target Win64 -LogDirectory "$PWD/.ci-output/import12" -UnityEditor $env:GGFRAMEWORK_UNITY_EDITOR
./tools/runtime-matrix/Invoke-Matrix.ps1 -OutputRoot "$PWD/.ci-output/matrix12"
```

默认直接通过 UPM 使用同一 Git 提交，各工程只安装所需的包。矩阵会核对解析出的 Git 提交与主工程锁文件一致。先恢复 Demo 的 UPM 依赖，矩阵脚本会使用缓存中的 Transport、Versioning、Newtonsoft 和 Mono.Cecil。仅验证一项可追加 `-Modes None -Targets Win64`。HybridCLR 源码固定到 10.0.0 配套的三个 Git 提交，安装位置限于生成工程的 Library。不要把真实签名私钥放入工程。

在主 Demo 打开 GGFramework → Demo → Build Sample Bundles，完成后运行 Run Smoke Tests 和 Run Startup Smoke Tests。受保护演练额外验证绑定 ToLua 的两次安装、试算、确认和回滚。完整 Windows 流程使用 tools/ci/Invoke-UnityRegression.ps1，Android 使用 Invoke-AndroidRegression.ps1。后者重新克隆已提交的版本。如需测试本地预览包，先在独立快照执行 `tools/pack-hot-update.py --use-local-hot-update`，提交前恢复 Git 引用。

## 证据

- MatrixBuild 创建两个版本的表、Bundle，以及 HybridCLR 模式下按目标平台编译的两份 MatrixRules.dll。AOT 元数据来自同一次目标平台生成的裁剪结果。业务入口在主包明确指定。
- run.py 核验发布输入并生成短期测试签名，启动本机 HTTP 服务。Windows 正常链运行三个独立进程。第一进程安装、确认并更新。第二进程断网复验并回滚。第三进程继续断网，验证持久化后的 v1。日志位于 Output/StandaloneWindows64 下的 install.log、rollback.log、reopen.log。
- Android 核对 APK 签名、ARM64 ELF 文件、原生库隔离和发布产物。矩阵样例依赖测试进程参数，APK 不自动连接测试源站。设备上的程序集加载、后台恢复和强杀重启仍需另验。
- GitHub Actions 的 Unity Regression 手动运行时勾选 `runtime_matrix`，或在推送提交说明中包含 `[runtime-matrix]`，即可在主回归中加入这两个工程。脚本按主工程的 packages-lock.json 获取对应版本的发布工具。
