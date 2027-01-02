# Android ARM64 IL2CPP 回归

[返回 Demo](../README.md) · [一次性 runner](../tools/ci/README.md) · [启动断言](../ci/unity-regression.json) · [知识库工程验证](https://github.com/gonglei007/GameDevMind/blob/main/docs/工程实践/GGFramework工程验证.md)

## 先区分两种结果

| 证据 | 可以证明 | 还不能证明 |
| --- | --- | --- |
| `android.json`，`deviceRun.result = NotRun` | 指定提交成功生成可调试的 ARM64 IL2CPP APK，签名和包内容通过校验 | 手机上能安装、渲染、运行或释放资源 |
| 本机另存的 `phone.json`，`deviceRun.result = Passed` | 同一 APK 在一台真机上两次冷启动，分别通过启动套件和热更新套件，包含 ToLua 实际调用 | 其他机型、生产签名、商店 AAB、真支付、完整 Lua 业务绑定、长时间内存表现 |

Windows 的 11 个阶段由 `results.json` 单独记录。Android 构建是同一 Unity 作业的后续必过步骤，CI 不连接手机，归档 results.json、performance.json 与 android.json。真机结果以对应版本的 `phone.json` 为准。旧版报告只覆盖启动套件，不能作为 Lua 热更新证据。

[f6bb8c9 的 Android APK 检查](showcase-verification.md#f6bb8c9-android-apk-检查)覆盖 preview.12 主工程和两个独立工程。可用[三份 APK 的 SHA-256](../tools/runtime-matrix/README.md#f6bb8c9-远端运行时矩阵)核对真机待测包。

[41fa7ff 的 Android APK 检查](showcase-verification.md#41fa7ff-android-apk-检查)通过了 ARM64 IL2CPP 构建、96 项测试资源、原生库导出和签名校验。设备运行状态为 `NotRun`，商店 19/19 的结果仅覆盖 Editor 和 Windows Player。

[70c0c9a 的 Android APK 检查](showcase-verification.md#70c0c9a-android-apk-检查)通过了 ARM64 IL2CPP 构建、96 项测试资源、原生库导出和签名校验。`deviceRun.result` 为 `NotRun`，CsAsync 的运行结果来自 Editor 和 Windows Player。

## 真机记录边界

当前每轮要求 196 条启动断言和 143 条热更相关断言（preview.17，preview.16 为 140 条）。启动检查含[星轨挑战 16 项和续玩 13 项](star-flight.md)、[诊断故障演练 12 项](runtime-diagnostics.md#开发版故障演练)、[更新编排 13 项](client-startup-showcase.md#自动验证)和[任务预算 15 项](cross-module-regression.md#异步任务预算回归)。请保留本地同次构建的 `public/android.json` 与 `phone.json`。后者包含已安装 APK 摘要、进程号、停止标志与卸载结果。仅限授权测试机，不上传序列号或私有日志。详见[证据登记和待测项](https://github.com/gonglei007/GameDevMind/blob/main/docs/工程专题/GGFramework完整业务流程与真机验证.md#真机复测)。

从 GGHotUpdate preview.4 起，Android 回环服务的资源索引包含增量 ZIP。APK 检查器要求 table、bundle、asset 三个 v2 描述符都指向 v1 基线，并逐一比对包内 delta.zip 的长度与 SHA-256。运行时的断点、错误响应和限并发验证见[下载回归](hot-release.md)。

## 在 Windows 生成开发包

用 PowerShell 7.2+、Git、Python 3.10+、已激活的 Unity 6000.7.0f1，安装 Android Build Support 及其 SDK、NDK、OpenJDK，含 SDK Build Tools 36.0.0。首次导入需要能拉取锁定的 Git 包和 Gradle 依赖。切到要测的已提交版本，在仓库根目录运行以下命令，按本机修改编辑器路径。

```powershell
$unity = 'E:/UnityEditors/6000.7.0f1/Editor/Unity.exe'
$python = (Get-Command python.exe).Source
$out = Join-Path $env:TEMP ("gg-android-" + [guid]::NewGuid().ToString("N"))
./tools/ci/Invoke-AndroidRegression.ps1 -OutputRoot $out -UnityEditor $unity -PythonExecutable $python
Get-Content "$out/public/android.json"
```

[依赖预检](../tools/ci/Initialize-DemoPackages.ps1)先在独立检出中导入项目，要求锁文件保持不变，所有锁定的 Git 包均可读取。仅当缺包且 UPM 记录了 Git 连接中断时才重试导入，最多三次。构建与断言失败不会自动重试。

[构建入口](../unity_project/Assets/FrameworkShowcase/Editor/AndroidRegressionBuild.cs) 在独立检出中执行，忽略未提交改动。它以 ClientStartup 为首场景，重建 Android Bundle，写入提交号和资源索引，只为这个开发包开启 `GGF_ANDROID_REGRESSION`。回环 HTTP 仅允许开发包使用。Android 启动时先从包内读取样本到缓存目录，再由文件接口读取。

[校验脚本](../tools/ci/android_regression.py) 检查独立包名、启动 Activity、可调试标记、签名、唯一 ABI、IL2CPP 元数据、提交号与资源索引。它检查 `libil2cpp.so`、`libunity.so` 和 `libtolua.so` 的 AArch64 ELF 头，用 NDK 的 `llvm-nm` 核对 APK 中 Lua 样例所需的 11 个动态导出，分别记录 APK 和 ToLua 的 SHA-256。失败时先看本地 `private/android.log` 和隔离项目的 `Logs/upm.log`，请勿公开原始日志或开发包。

Demo 的 [ToLua 插件](../unity_project/Assets/Plugins/Android/arm64-v8a/libtolua.so.meta) 仅启用 Android ARM64。GGLua 由宿主提供解释器。构建前核对下表中的仓库文件，APK 内的库单独记录摘要。

### ARM64 ToLua 再分发核查

**待核实。** 目前没有足够凭据确认现有 `libtolua.so` 的全部再分发条件已满足。构建和导出符号检查只验证运行兼容性。对外分发该库或包含它的 APK 前，须核实适用许可并随附所需声明。

| 核对对象 | 结果 |
| --- | --- |
| 仓库文件 | 754,192 字节，SHA-256 为 `97307b3dcb9c2cec6da55588c908e2f9d7f6f3643dcb80c71a24bc92d9eebe74` |
| [公开 ARM64 对照件](https://github.com/jarjin/LuaFramework_UGUI_V2/blob/e60693543e4e59f3134ec68097a9a1d2a04ac43d/Assets/Plugins/Android/libs/arm64-v8a/libtolua.so) | 同尺寸，SHA-256 为 `cbbab179e5999908f808fda13a1b8b73fb9d9518bae301fc33c303e703ec3ff9` |
| ELF 比对 | 仅 `.note.gnu.build-id` 的 20 字节标识不同（偏移 `0x1d8` 至 `0x1eb`）。`.text` 段 SHA-256 均为 `24fbb72ed544023ff73482fd0cf18070a7b8cb26c05ba51433b1175e16a83cad`。 |

[对照件所在提交](https://github.com/jarjin/LuaFramework_UGUI_V2/commit/e60693543e4e59f3134ec68097a9a1d2a04ac43d)未找到明确覆盖 Android 二进制的许可文本。另一个 [候选运行时工程](https://github.com/jarjin/tolua_runtime_V2/blob/ae063bb21dc3b782ad788ba1bc5c3c7b538ad97a/android/jni/Android.mk)的构建清单与本库导出的模块相符，但缺少将当前二进制关联到确切源码和构建过程的记录。该工程的 [MIT 许可](https://github.com/jarjin/tolua_runtime_V2/blob/ae063bb21dc3b782ad788ba1bc5c3c7b538ad97a/LICENSE)不能单独证明全部组件的授权。

- 按实际构建清单核对 ToLua、LuaJIT、LuaSocket、LPeg、struct、CJSON、pbc 和 sproto 的版本、版权行与许可文本。区分 [pbc](https://github.com/jarjin/tolua_runtime_V2/blob/ae063bb21dc3b782ad788ba1bc5c3c7b538ad97a/pbc/license.txt) 和 [pb.c](https://github.com/jarjin/tolua_runtime_V2/blob/ae063bb21dc3b782ad788ba1bc5c3c7b538ad97a/pb.c#L1-L15)。后者标注 New BSD，二进制分发须保留[版权声明、许可条件和免责声明](https://opensource.org/license/bsd-3-clause)。
- 补齐当前构件的授权及组件清单，或从已核实许可的固定源码重建。将适用声明随库及 APK 交付，核对归档实际内容。若更换构件，更新摘要并重跑 ARM64 导出符号、Lua 执行预算和设备上的换版回退。

## 有真机时再运行

仅使用自己刚构建的可信 APK。准备一台单用户、已解锁、已授权 USB 调试的 Android ARM64 测试手机，保持前台，不要使用模拟器。确认没有预装 `com.gonglei.ggframework.demo.regression`。保持同一提交和上面的变量，显式执行设备测试。

```powershell
& $python tools/ci/android_regression.py --unity $unity --apk "$out/private/Showcase.apk" --report "$out/phone.json" --physical-usb
if ($LASTEXITCODE) { throw '设备验证未完成' }
Get-Content "$out/phone.json"
```

1. 脚本只选一个 USB 目标，拒绝常见模拟器、非 ARM64、已有同名包或不明确的安装状态。设备属性只能辅助判断，操作者须确认是实体设备。
2. 安装并比对设备端 base.apk 的 SHA-256。每轮传入新标识，核对 ADB 观测进程号与应用写入的进程号，从应用私有目录读取对应结果，每轮最多等 180 秒。核对 Unity 版本、成功标记、`player-startup` 全部断言以及 `player-smoke` 中的回环 Bundle、Hot update 和 Release 断言。手机通过回环 HTTP 读取包内样本，在独立 VM 中执行 [Lua 切换与回退](hot-release.md)。条数以当前提交的契约为准。
3. 每轮结束执行强制停止，要求 pidof 明确返回进程不存在，第二轮保留应用数据并使用不同的进程号和标识。两轮冷启动不覆盖自然退出、系统低内存杀进程或真实切后台恢复。安装成功后即使断言失败也会尝试卸载。断线或安装超时应先人工核对并清理本轮测试包，再换新报告路径复测。
4. 两轮和清理都成功才写新报告。复核提交、APK 摘要、设备型号、Android API、时间和两轮断言后再登记真机证据。不要把模拟测试、离线校验或别的 APK 结果填入真机统计。

## I3-03 真机切后台与切网

[ab1a179 远端 APK 检查](showcase-verification.md#ab1a179-android-apk-检查)通过，设备运行状态为 `NotRun`。切后台和切网仍分别待验。

[c3eb8f4 远端 APK 检查](showcase-verification.md#c3eb8f4-android-apk-检查)通过。设备状态仍为 `NotRun`，切后台、切网分别待验。

[7da04fa 远端 APK 检查](showcase-verification.md#7da04fa-android-apk-检查)通过，设备运行状态仍为 `NotRun`。

[53d2de2 远端 APK 检查](showcase-verification.md#53d2de2-远端验收)通过。`android.json` 的 `deviceRun.result` 为 `NotRun`，以下两项仍需分别在真机上验证。

2026-12-23 · 本轮通过 ADB 检查时未发现已连接设备。以下两项独立于 Windows 回归和 APK 构建检查。运行自动启动套件也不能代替这两项真机操作。

| 真机场景 | 本次状态 | 复验方法与通过条件 |
| --- | --- | --- |
| 系统切后台再回前台 | 未执行（待真机） | 正常打开开发包，联机进入大厅，记下账号、订阅和序号。按系统 Home 键，等超过重试间隔后从最近任务返回。核对实际暂停与恢复日志、会话校验次数和积分。健康连接不重复订阅，恢复后只保留一份有效订阅。 |
| Wi-Fi 与蜂窝网络切换 | 未执行（待真机和可切换的网络端点） | 使用经过授权的非回环测试服务，记录网络变化与实际连接断开时间。确认进入重连等待后，分别执行退出、登出、切换账号。等超过重试间隔，旧连接不能重新订阅或改写新账号的积分。 |

当前 Demo 使用本机回环地址。切换 Wi-Fi 与蜂窝网络不保证断开回环连接，面板强制断线只验证应用的恢复逻辑。复验时分别登记提交号、APK 摘要、机型、Android 版本、操作时间和脱敏日志。未观察到实际断线时将切网结果保留为待验。

[返回桌面验收记录](showcase-verification.md#i3-03-重连等待与旧回调隔离)
