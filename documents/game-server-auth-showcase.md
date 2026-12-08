# GGUser 与 GGNetwork 游戏服认证体验

在 Unity 运行体验大厅，打开「用户 / SDK」页的「GGUser · 游戏服认证」。

1. 点击「登录游戏服」。GGUser 把本地渠道票据交给网关，服务签发访问及刷新 Token。Demo 随即请求需要访问 Token 的游戏资料。
2. 点击「模拟过期并刷新」。服务端使访问 Token 过期，原资料请求收到 HTTP 401 后执行一次刷新。服务端轮换两种 Token，Demo 自动重试资料请求。
3. 点击「模拟过期且刷新被拒」。资料请求收到 401，刷新也被服务拒绝。Demo 清空本地会话，显示「重新登录游戏服」。点击它可取得新会话并继续读取资料。
4. 点击「登出游戏服」。服务端确认撤销会话后，本地 Token 清空。界面会区分服务端确认撤销与仅本地退出。

## Windows Player 实拍：刷新被拒与重登

服务拒绝刷新后，界面显示会话失效，开放「重新登录游戏服」，并关闭资料读取与登出按钮。

![刷新失败一次后显示会话失效，重新登录按钮可用](images/showcase-auth-relogin-required.png)

重登后会话编号由 #1 变为 #2，资料请求成功次数从 1 增到 2。

![重新登录后已恢复会话 #2 并成功读取资料](images/showcase-auth-relogin.png)

## 接入与验证

示例通过 UPM 固定安装 [GGUser Game Server Auth](https://github.com/gonglei007/GGFramework-GGUser/tree/auth-v0.1.0-preview.1/GGUser/Packages/com.gonglei.ggframework.gguser.auth) 和 [GGNetwork 适配器](https://github.com/gonglei007/GGFramework-GGUser/tree/auth-v0.1.0-preview.1/GGUser/Packages/com.gonglei.ggframework.gguser.auth.ggnetwork)。会话组件处理 Token 轮换和重试，适配器用 `RawHttpClient` 发送请求。Demo 的本地服务记录 401 与刷新次数。页面下方仍可体验渠道 SDK 模拟登录和支付。

示例 HTTP 服务只监听本机回环地址。演示票据和 Token 只用于当前运行的本地服务，不需要账号、外部后端或样例 AssetBundle。Tokens 保存在内存中，界面和操作日志显示会话编号和状态。

Editor 和 Windows Player 冒烟测试都运行上面的完整流程。并发检查让两个回环 HTTP 请求都收到 401 后再放行刷新，确认服务端只刷新一次且两个请求均重试成功。另一项检查暂存服务端成功的刷新响应，先完成登出再交付响应，确认会话仍为 `SignedOut`。回环服务允许上一枚刷新 Token 撤销同一个活跃会话，以验证响应在途时的登出。
