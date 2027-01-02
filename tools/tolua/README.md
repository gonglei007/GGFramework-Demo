# Android ARM64 ToLua

Demo 的 Android 库使用 [tolua_runtime_V2 固定源码](https://github.com/jarjin/tolua_runtime_V2/tree/ae063bb21dc3b782ad788ba1bc5c3c7b538ad97a)。[构建锁](lock.json)记录源码、目标、NDK 和交付件的 SHA-256。[第三方声明](../../unity_project/Assets/StreamingAssets/libtolua.NOTICE.txt)必须随库一起交付。APK 中的路径为 `assets/libtolua.NOTICE.txt`。这份声明只覆盖该原生库。

## 复建

实测环境为 Windows x64、Python 3、MSVC x64 14.51、Windows SDK 10.0.26100.0 和 Unity 6000.7.0f1 的 Android NDK r27c。在 Demo 仓库根目录执行以下命令。输出路径必须尚不存在。

```powershell
$lock = Get-Content tools/tolua/lock.json -Raw | ConvertFrom-Json
$work = Join-Path $env:TEMP ([guid]::NewGuid().ToString("N"))
git clone --no-checkout $lock.source "$work/source"
if ($LASTEXITCODE) { throw 'clone failed' }
$ndk = 'E:/UnityEditors/6000.7.0f1/Editor/Data/PlaybackEngines/AndroidPlayer/NDK'
python tools/tolua/build.py --repo "$work/source" --ndk $ndk --output "$work/libtolua.so"
if ($LASTEXITCODE) { throw 'build or digest check failed' }
Get-FileHash "$work/libtolua.so"
```

构建脚本只读取指定提交的源文件、构建清单和生成脚本。宿主生成器按 AArch64、GC64、双数值、JIT 与 FFI 生成汇编。MSVC 不接受两个长度为 0 的数组，所以只在编译宿主工具时移除这两个空字段，编译目标前恢复原始头文件。Clang 从 LuaJIT 的 Makefile 和 Android.mk 选取 104 个编译单元，不链接仓内预编译的静态库。目标为 API 23，ELF 加载段按 16 KiB 对齐。

## 授权与接口

- ToLua 和 64 位整数辅助代码保留根目录 LICENSE 及源文件声明。LuaJIT 2.1.0-beta3、Lua、dlmalloc、CJSON、struct、pbc、sproto 分别保留各自条款。
- LPeg 0.10 的许可取自[同版本归档](https://www.inf.puc-rio.br/~roberto/lpeg/lpeg-0.10.tar.gz)内的 lpeg.html，归档 SHA-256 为 `225fce8002db7a537533c5c83db9bf9926d838c3af8dbdc12746d2c41a9de416`。LuaSocket 和 MIME 使用 [3.0-rc1 许可](https://github.com/lunarmodules/luasocket/blob/22cd5833fcc0e272f26004a79c8545e959ba406b/LICENSE)。实际编译的两个模块均来自锁定的运行时源码树。
- [pb.c](https://github.com/jarjin/tolua_runtime_V2/blob/ae063bb21dc3b782ad788ba1bc5c3c7b538ad97a/pb.c#L1-L15) 指定 New BSD，单独附上作者版权行和 [BSD-3-Clause 条款](https://opensource.org/license/bsd-3-clause)。pbc 使用其自身 MIT 文本。
- 新库保留原有 20 个 `luaopen_*` 入口。相对旧库少 7 个链接器边界符号，以及 `lua_getexdata`、`lua_setexdata`、`lj_str_indep_hash` 和 `recff_thread_exdata`。本仓未查到对这四个扩展的调用。外部调用方如依赖这些扩展，应先评估兼容性。
- 更换源码或工具链时，重新审查组件许可、导出和预算适配器导入，独立复建并核对摘要后更新锁和声明。按 [Android 验证流程](../../documents/android-regression.md)复核实际 APK 和真机报告。仓库内 Windows 及其他平台的二进制不在此构建范围内。
