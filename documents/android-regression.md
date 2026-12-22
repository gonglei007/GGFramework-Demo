# Android ARM64 IL2CPP 回归

[返回 Demo](../README.md) · [一次性 runner](../tools/ci/README.md) · [启动断言](../ci/unity-regression.json) · [知识库工程验证](https://github.com/gonglei007/GameDevMind/blob/main/docs/工程实践/GGFramework工程验证.md)

## 先区分两种结果

| 证据 | 可以证明 | 还不能证明 |
| --- | --- | --- |
| `android.json`，`deviceRun.result = NotRun` | 指定提交成功生成可调试的 ARM64 IL2CPP APK，签名和包内容通过校验 | 手机上能安装、渲染、运行或释放资源 |
| 本机另存的 `phone.json`，`deviceRun.result = Passed` | 操作者确认的单台设备上，同一 APK 两次启动分别满足启动套件 | 其他机型、生产签名、商店 AAB、真支付、ToLua 插件、长时间内存表现 |

当前没有真机实跑记录。Windows 的 11 个阶段仍由 `results.json` 单独记录。Android 构建是同一 Unity 作业的后续必过步骤，CI 不连接手机，只上传两个 JSON。看结论时须核对完整作业，失败任务也可能留有部分文件。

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

[校验脚本](../tools/ci/android_regression.py) 检查独立包名、启动 Activity、可调试标记、签名、唯一 ABI、两份 AArch64 ELF、IL2CPP 元数据、提交号和样本清单（14 个基础文件及热更新样本），记录 APK 字节数和 SHA-256。签名校验只说明开发包签名有效。失败时先看本地 `private/android.log` 和隔离项目的 `Logs/upm.log`，请勿公开原始日志或开发包。

## 有真机时再运行

仅使用自己刚构建的可信 APK。准备一台单用户、已解锁、已授权 USB 调试的 Android ARM64 测试手机，保持前台，不要使用模拟器。确认没有预装 `com.gonglei.ggframework.demo.regression`。保持同一提交和上面的变量，显式执行设备测试。

```powershell
& $python tools/ci/android_regression.py --unity $unity --apk "$out/private/Showcase.apk" --report "$out/phone.json" --physical-usb
if ($LASTEXITCODE) { throw '设备验证未完成' }
Get-Content "$out/phone.json"
```

1. 脚本只选一个 USB 目标，拒绝常见模拟器、非 ARM64、已有同名包或不明确的安装状态。设备属性只能辅助判断，操作者须确认是实体设备。
2. 安装并比对设备端 base.apk 的 SHA-256。每轮传入新标识，从应用私有目录读取对应结果，每轮最多等 180 秒。必须匹配 Unity 版本、成功标记和 `player-startup` 的全部必需断言，涵盖版本回退、取消重试、登录会话、前台恢复与断线重连、积分补拉去重、重连中登出与退出、切场换号和最后一份持有释放。条数以当前提交的契约为准。
3. 每轮结束执行强制停止，第二轮保留应用数据。两轮冷启动不覆盖自然退出、系统低内存杀进程或真实切后台恢复。安装成功后即使断言失败也会尝试卸载。断线或安装超时应先人工核对并清理本轮测试包，再换新报告路径复测。
4. 两轮和清理都成功才写新报告。复核提交、APK 摘要、设备型号、Android API、时间和两轮断言后再登记真机证据。不要把模拟测试、离线校验或别的 APK 结果填入真机统计。
