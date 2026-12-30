# preview.11 运行时矩阵

这里的两个最小 Player 和主 Demo 分开构建。主 Demo 自带历史 ToLua 脚本和原生插件，切换一个布尔字段无法证明最终安装包移除了它们。通过独立 Unity 工程验证依赖边界，同时复用 GGHotUpdate、Release Manager 构建器、真实 AssetBundle 和签名授权。

| 工程 | 主包 | 版本集 | 预期 |
| --- | --- | --- | --- |
| unity_project | ToLua、GGLua 与预算插件 | table、bundle、asset | 真实脚本 7 → 14 → 7 |
| None | 无 Lua 和 HybridCLR 包 | table、bundle | 金币 10 → 20 → 10，主包计算始终为 7 |
| HybridCLR | IL2CPP、HybridCLR 10.0.0、补充元数据 | table、bundle、code | 先保留 v1，重启后返回 14，再重启回到 7 |

## preview.11 本地验收记录

Unity 6000.7.0f1 使用同一份主 Demo 源码和三个本地 UPM 归档完成 Windows 11 个阶段及 Android 构建。EditMode 348/348，PlayMode 15/15，编辑器冒烟 272 项，Windows Player 冒烟 271 项。覆盖带签名的 ToLua v1/v2 安装、健康确认和回滚。ToLua ARM64 APK 通过签名、原生库、导出函数和 96 项清单检查。

纯资源和 HybridCLR 各通过 Windows IL2CPP 的 install、rollback、reopen 三个独立进程以及 Android ARM64 APK 静态检查。HybridCLR 实测加载两份不同的 MatrixRules.dll，验证排队不改变当前读数及断网后跨进程切换。Android 未运行真机。主 Demo 与两个独立工程的包依赖分别验证，切换模式需要重新构建对应主包。

## 复现

同级检出 GGFramework-Demo 和包含本次改动的 GGFramework-GGResource。使用 Unity 6000.7.0f1，Windows IL2CPP、Visual Studio C++ 和 Android Build Support。设置 `GGFRAMEWORK_UNITY_EDITOR`、`GGFRAMEWORK_PYTHON`，安装 OpenSSL 或 Git for Windows。以下命令从 Demo 根执行，使用新的输出目录。

```powershell
./tools/ci/Initialize-DemoPackages.ps1 -ProjectPath "$PWD/unity_project" -Target Win64 -LogDirectory "$PWD/.ci-output/import11" -UnityEditor $env:GGFRAMEWORK_UNITY_EDITOR
./tools/runtime-matrix/Invoke-Matrix.ps1 -OutputRoot "$PWD/.ci-output/matrix11"
```

默认直接通过 UPM 使用四个 Git 标签，各工程只安装所需的包。矩阵会核对解析出的 Git 提交与主工程锁文件一致。先恢复 Demo 的 UPM 依赖，矩阵脚本会使用缓存中的 Transport、Versioning 和 Newtonsoft。仅验证一项可追加 `-Modes None -Targets Win64`。HybridCLR 源码固定到 10.0.0 配套的三个 Git 提交，安装位置限于生成工程的 Library。不要把真实签名私钥放入工程。

在主 Demo 打开 GGFramework → Demo → Build Sample Bundles，完成后运行 Run Smoke Tests 和 Run Startup Smoke Tests。受保护演练额外验证绑定 ToLua 的两次安装、试算、确认和回滚。完整 Windows 流程使用 tools/ci/Invoke-UnityRegression.ps1，Android 使用 Invoke-AndroidRegression.ps1。后者重新克隆已提交的版本。如需测试本地预览包，先在独立快照执行 `tools/pack-hot-update.py --use-local-hot-update`，提交前恢复 Git 引用。

## 证据

- MatrixBuild 创建两个版本的表、Bundle，以及 HybridCLR 模式下按目标平台编译的两份 MatrixRules.dll。AOT 元数据来自同一次目标平台生成的裁剪结果。业务入口在主包明确指定。
- run.py 核验发布输入并生成短期测试签名，启动本机 HTTP 服务。Windows 运行三个独立进程。第一进程安装、确认并更新。第二进程断网复验并回滚。第三进程继续断网，验证持久化后的 v1。日志位于 Output/StandaloneWindows64 下的 install.log、rollback.log、reopen.log。
- Android 核对 APK 签名、ARM64 ELF 文件、原生库隔离和发布产物。矩阵样例依赖测试进程参数，APK 不自动连接测试源站。设备上的程序集加载、后台恢复和强杀重启仍需另验。
- GitHub Actions 的 Unity Regression 手动运行时勾选 `runtime_matrix`，或在推送提交说明中包含 `[runtime-matrix]`，即可在主回归中加入这两个工程。脚本按主工程的 packages-lock.json 获取对应版本的发布工具。
