# Reward VM 执行预算

此适配器属于 Demo。运行时包允许宿主自行注入业务工厂，不依赖 ToLua。此处只构建 Windows x64 Editor / Player 和 Android ARM64 两个平台的原生插件。其他平台需为当地的 LuaJIT ABI 编译并验证适配器，不能静默退回无预算执行。

## 构建和独立回归

在 Windows 安装 Visual Studio x64 C++ 工具链、Windows SDK 和 Unity Android NDK。关闭占用插件的 Editor 或 Player，在 Demo 根目录执行以下命令。构建过程以仓库已有 ToLua 二进制的 LuaJIT 5.1 ABI 为准，不重新编译 ToLua。

```powershell
python tools/reward-guard/build.py "<Unity Editor>/Data/PlaybackEngines/AndroidPlayer/NDK"
python tools/reward-guard/test_budget.py
```

输入为 reward_guard.c。输出为 Assets/Plugins 下的 x86_64/ggreward.dll 和 Android/arm64-v8a/libggreward.so，必须与同平台 ToLua 一起分发。独立测试在 Windows 子进程内运行并设置外层 12 秒期限，验证正常返回、加载和调用期间死循环、时间和内存限制，以及 nil 和字符串拒绝。

## 适用边界

- 仅允许文本源，大小上限 256 KiB。每个候选使用独立 VM，不打开标准库或 Unity 绑定，关闭 JIT。初始化、查找和一次业务调用分别限制 100 万条指令和 250 毫秒，每 1000 条指令检查一次。单 VM 的 Lua 分配器预算为 4 MiB。
- 在原生保护帧内安装并移除指令钩子与分配器，错误不能跨越托管回调。任何超限终止本次候选，宿主丢弃 VM。Grant 接受单个数字，必须返回 0 到 Int32.MaxValue 的整数。
- 这是协作式预算。编译、单次 C 调用或系统调度停顿不能在任意时刻抢占。内存限额仅覆盖 Lua 分配器，不含 Unity 资产、托管对象或所有进程内存。若业务开放额外绑定，需分别限制原生调用，发布前使用进程级超时回归。不要将此示例作为不可信代码的完整隔离环境。
- APK 检查覆盖两个库的 ABI、导入与导出匹配以及包签名。真机验证还需实测库加载、候选中止、重启和稳定版恢复。
