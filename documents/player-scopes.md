# 换掉读取实现，旧页面还会收到事件吗

[返回 Demo](../README.md) · [Player 实验](../unity_project/Assets/FrameworkShowcase/ScopesPlayer.cs) · [校验器](../tools/ci/scopes.py) · [反例](../tools/ci/test_scopes.py) · [快速开发框架](https://github.com/gonglei007/GameDevMind/blob/main/mds/4.生产能力/4.3.1.快速开发框架.md)

同一份技能数据有两种来源，内存流和临时文件。共用解析器检查版本、技能 ID 和图标名。第一轮从内存换到文件并正常停止，第二轮反向替换，故意让新页面的一项清理操作抛出异常。

## 复现

按 [CI 准备说明](../tools/ci/README.md) 在 Unity 6000.7.0f1 构建 Windows x64 Mono Development Player。使用有图形桌面的 Windows 环境，从仓库根目录执行。

```powershell
python tools/ci/scopes.py --output ./output/scopes-01
python -m unittest discover -s tools/ci -p test_scopes.py
```

每次使用新目录。启动器给 Player 传入 `--scopes-regression` 并指定 D3D11。两轮都通过才发布 `public/scopes.json`。没有报告时先看 `scopes-private/player.log`。

## 如何看四次采样

真实 [GameClient](https://github.com/gonglei007/GGFramework-GGClient/blob/284b9b17d03226c0cd9bedf2b5a51b06eb379ca0/ClientRuntime/Runtime/GameClient.cs) 拥有模块和会话。页面从借用的会话创建 [ClientScope](https://github.com/gonglei007/GGFramework-GGClient/blob/284b9b17d03226c0cd9bedf2b5a51b06eb379ca0/ClientRuntime/Runtime/ClientScope.cs) 子作用域，持有事件订阅和测试 GameObject。每次采样前广播一次，销毁后等一帧再数对象。

| 采样 | 订阅 / 存活对象 | 旧左、旧右、新左累计响应 |
| --- | --- | --- |
| 打开两个页面 | 2 / 2 | 1、1、0 |
| 连续关闭左页两次 | 1 / 1 | 1、2、0 |
| 替换会话并打开同名左页 | 1 / 1 | 1、2、1 |
| 连续停止两次 | 0 / 0 | 1、2、1 |

- 两种实现各读取两次，正确版本得到 `fire/flame`，错误版本必须拒绝。报告中的 `displayed` 取自左页测试对象的名称，未测屏幕渲染。
- 另外手动重放三次过期回调。门禁同时检查忽略次数、旧页累计响应和新页是否仍能接收广播。
- 第二轮只接受注入的那一个异常。检查令牌先失效、后续页面和模块仍释放，最后独占重开并删除临时文件。

两轮都使用同一进程、同一份小数据和测试事件源。可验证关闭顺序与释放责任，未覆盖并发读写、真实包格式、异步流式加载、操作系统杀进程或移动设备。
