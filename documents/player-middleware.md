# 退出后才到的登录回调，会改掉新会话吗

[返回 Demo](../README.md) · [Player 剧本](../unity_project/Assets/FrameworkShowcase/MiddlewarePlayer.cs) · [宿主与测试插件](../unity_project/Assets/FrameworkShowcase/MiddlewareHost.cs) · [报告校验](../tools/ci/middleware.py) · [反例](../tools/ci/test_middleware.py) · [Unity 回归](https://github.com/gonglei007/GGFramework-Demo/actions/workflows/unity-regression.yml)

在插件初始化或登录还没完成时销毁宿主。等新宿主处于相同状态，再交付旧结果。如果只根据「正在登录」判断回调是否有效，旧帐号就有机会覆盖新帐号。

## 复现

按[构建说明](../tools/ci/README.md)在 Windows 使用 Unity 6000.7.0f1，选择 **GGFramework → Demo → Build Windows Showcase** 重建当前提交的 Win64 Mono Development Player。回到仓库根目录执行以下命令。

```powershell
$dest = Join-Path $env:TEMP ("gg-middleware-" + [guid]::NewGuid().ToString("N"))
python tools/ci/middleware.py --output $dest
if ($LASTEXITCODE) { throw "请检查 $dest/middleware-private/player.log" }
(Get-Content "$dest/public/middleware.json" -Raw | ConvertFrom-Json).trials |
    Format-Table exitAt,posted,pumped,starts,logins,identity,destroyed,disposed,queued
python -m unittest discover -s tools/ci -p test_middleware.py
```

第一条 Python 命令以 `--middleware-regression` 单独启动 D3D11 Player，核验本轮随机标识和完整报告后才发布 JSON。最后一条命令只验证门禁能拒收错误记录。

## 怎样判断通过

| 旧宿主销毁时 | 旧会话已收到的事件 | 工作线程投递 / 主线程处理 | 新会话初始化 / 登录 |
| --- | --- | --- | --- |
| Initializing | 无 | 4 / 4 | 2 / 1 |
| LoggingIn | Initialized | 5 / 5 | 2 / 1 |

1. 两轮都从旧会话的 `Login()` 冷启动。第二轮多交付一次初始化成功，才能让旧会话开始登录。待处理的委托经过销毁和重进后仍会被执行。
2. 新会话忙时拒绝重复启动，初始化失败后回到未初始化。再次调用 `Login()` 触发重试。重放第一次初始化的成功回调，新尝试仍应等待自己的结果。
3. 新会话事件必须依次为 `InitializationFailed`、`Initialized`、`LoginSucceeded`。重复登录结果不得替换已接受的身份对象。测试用的身份标签为 `current`。
4. 每轮两个 Unity 宿主都实际触发 OnDestroy。退出先退订再释放会话，重复释放不应重复关闭插件。排空最后一个回调后，两个会话均关闭、无身份、无在途操作，适配器清空回调字段。

使用 [GGUser Channels preview.2 的真实会话](https://github.com/gonglei007/GGFramework-GGUser/blob/a5af63f08d8e0991881077d2596774a21e53c51e/GGUser/Packages/com.gonglei.ggframework.gguser.channels/Runtime/ChannelSdkSession.cs)和[渠道接口](https://github.com/gonglei007/GGFramework-GGUser/blob/a5af63f08d8e0991881077d2596774a21e53c51e/GGUser/Packages/com.gonglei.ggframework.gguser.channels/Runtime/IChannelSdk.cs)。测试插件保存回调，由驱动控制投递顺序。部分通知经工作线程入队，另有初始化结果直接在主线程交付。没有接入厂商原生库、真实帐号、网络、支付或移动系统退出流程。
