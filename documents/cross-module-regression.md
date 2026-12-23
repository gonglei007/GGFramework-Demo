# 跨模块回归复现

[Demo 首页](../README.md) · [运行契约](../ci/unity-regression.json) · [完整回归](../tools/ci/README.md) · [Android 验证边界](android-regression.md)

在 Unity 6000.7.0f1 的 Windows 工程打开 `unity_project`，退出播放模式，先执行 **GGFramework → Demo → Build Sample Bundles**。下表菜单都在同一子菜单内。每轮使用本次生成的报告，先看首行 `SUCCESS`，再逐条核对 `PASS: ` 行。

| 要复现的问题 | Editor 菜单和工程内报告 | 开发版 Windows Player |
|---|---|---|
| 重连时退出、登出或换号 | Run Startup Smoke Tests · `Logs/startup-results.txt` | `--showcase-startup` |
| 并发刷新和支付请求的重放边界 | 同一次启动回归 | 同一次启动回归 |
| 热更新候选失败后还有哪些内容可用 | Run Smoke Tests · `Logs/showcase-smoke-results.txt` | `--showcase-smoke` |

Player 由 **Build Windows Showcase** 构建。每次追加 `--showcase-output` 和独立输出目录。CI 中对应 `editor-startup`、`player-startup`、`editor-smoke`、`player-smoke`。前两项在该版本各要求 82 条完整启动断言，后两项各包含 14 条以 `Release ` 开头的断言。多个场景共用同一轮，不能累加阶段总数。

## I3-03 重连中结束会话

[ab1a179 远端验收](showcase-verification.md#ab1a179-远端验收)两端各 82/82。[首次重试前的 10 项](showcase-verification.md#ab1a179-重连等待-10-项)和[重新订阅后的 8 项](showcase-verification.md#ab1a179-补拉交接-8-项)均在每端各通过一次。

[c3eb8f4 远端验收](showcase-verification.md#c3eb8f4-远端验收)两端各 82/82。按触发时点查阅[首次重试前的 10 项](showcase-verification.md#c3eb8f4-重连等待-10-项)和[重新订阅后的 8 项](showcase-verification.md#c3eb8f4-补拉交接-8-项)。

[7da04fa 远端验收](showcase-verification.md#7da04fa-远端验收)列出两端各 82 项启动与运行期断言中，[重连等待 10 项](showcase-verification.md#重连等待-10-项)和[补拉交接 8 项](showcase-verification.md#补拉交接-8-项)的报告序号与结果。

先区分两个时刻。[重试等待](showcase-verification.md#i3-03-重连等待与旧回调隔离)在 503 之后、尚未建连时交接，检索 `Reconnect isolation` 共 10 条。下面的 8 条专测已经重新订阅、补拉还未应用的时刻。

[故障注入](../unity_project/Assets/FrameworkShowcase/WebSocket/FrameworkShowcase.RecoveryBoundaries.cs)让回环服务器实际断线，并在服务端产生 +2 和 +3 两次变化。连接恢复并重新订阅后，在主线程分发前暂扣一次真实的 `score.changes` 回复。此时旧游标未推进，另一个调用方正在等待同一轮恢复。手点断线按钮无法稳定复现这个时序。

| 暂扣后执行 | 放回回复后的判定 |
|---|---|
| 登出并用同一演示身份重新登录 | 旧会话已撤销、旧服务订阅归零。新连接初始为 0 分，随后一条新推送只加 1 分 |
| 打开背包和详情，结束账号会话 | 旧房间、窗口、页面卡和账号卡清理，本地新会话保留共享徽标，不自动联机 |
| 连续两次关闭大厅 | 根和会话失效，启动数据释放，徽标最后一份引用归零 |

三个分支都把延迟回复按**原连接代次**放回[实际分发队列](../unity_project/Assets/FrameworkShowcase/WebSocket/FrameworkShowcase.WebSocket.cs)，检查其未执行、旧等待已结束、没有再次订阅或安排重试。在报告中搜索 `Recovery boundary `，三种操作共 8 条。这里的换号是换成新的本地会话，关闭是调用大厅生命周期方法。没有模拟两个真实账号互相切换、杀进程或设备切网。

## 两次断线与并发刷新

[验证步骤](../unity_project/Assets/FrameworkShowcase/WebSocket/FrameworkShowcase.RecoveryVerification.cs)先让两个资料读取同时收到 401，再让一次读取返回 503，并在第一次补拉完成前再次断线。核对一次刷新、一个活跃订阅、四条缺口只补一次。之后送达一条推送，游标为 5，分数为 11。分别注入模拟支付 401 和 503，每次只收到一个请求，资料读取数、恢复轮次和积分都保持不变。

在联机大厅可按[故障面板](client-startup-showcase.md)分别观察。自动化使用回环服务，未连接支付渠道，无法证明订单验单、扣款或发货正确。

## 热更新中的旧版本可用性

[发布练习](../unity_project/Assets/FrameworkShowcase/HotUpdate/ReleaseExercise.cs)先从损坏的表格压缩包回退到差异下载，激活 v2，随后验证错误 Lua 摘要、语法错误保留旧 VM、重新打开已安装的补丁、表结构拒绝和激活前取消。最终从两组当前目录重新核对表格和资源指针，读取 `items.csv` 中的 `1,20`，并在重新打开后保留的 ToLua 实例中调用 `Grant(7)` 得到 14。只检查版本号会漏掉文件不可读或实例已失效的问题。

见[热更新复现](hot-release.md)。这条链验证两组独立的本地状态，没有验证跨组原子提交、远程发布或移动原生插件。
