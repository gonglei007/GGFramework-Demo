# GGUser 与 GGNetwork 游戏服认证体验

在 Unity 运行体验大厅，打开「用户 / SDK」页的「GGUser · 游戏服认证」。

1. 点击「登录游戏服」。GGUser 把本地渠道票据交给网关，服务签发访问及刷新 Token。Demo 随即请求需要访问 Token 的游戏资料。
2. 点击「模拟过期并刷新」。服务端使访问 Token 过期，原资料请求收到 HTTP 401 后执行一次刷新。服务端轮换两种 Token，Demo 自动重试资料请求。
3. 点击「模拟过期且刷新被拒」。资料请求收到 401，刷新也被服务拒绝。Demo 清空本地会话，显示「重新登录游戏服」。点击它可取得新会话并继续读取资料。
4. 点击「登出游戏服」。服务端确认撤销会话后，本地 Token 清空。界面会区分服务端确认撤销与仅本地退出。

示例固定使用 [GGUser f0349f6](https://github.com/gonglei007/GGFramework-GGUser/commit/f0349f60bbccd741c6581889c7c05339bb1aec0e) 的 `GameServerSession` 和 `GGNetworkGameServerTransport`。会话组件持有 Token，收到 401 后负责刷新和重试，适配器通过 GGNetwork 的 HTTP 驱动发出请求。Demo 提供本地服务、界面和测试操作；刷新次数与 401 次数由服务端记录。游戏服会话与页面下方的模拟 SDK 登录各自独立。

示例 HTTP 服务只监听本机回环地址。演示票据和 Token 只用于当前运行的本地服务，不需要账号、外部后端或样例 AssetBundle。Tokens 保存在内存中，界面和操作日志显示会话编号和状态。

维护者可用 PowerShell 7 运行 `tools/sync-gguser-auth.ps1 -SourceRepository <GGUser检出路径>` 重建 GGUser 快照。Unity Test Runner 的 `GGFramework.Demo.Tests.UguiShowcaseTests.GameServerAuthRefreshesThenRelogsAndRevokesSession` 验证两个真实 401、刷新后的资料重试、失败后重新登录及服务端登出。
