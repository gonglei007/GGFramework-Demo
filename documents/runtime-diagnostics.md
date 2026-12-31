# 运行诊断

可选裁剪使用 `GG_DEMO_NO_DIAGNOSTICS`，移除面板、F3 入口、采样与故障演练。默认正式版仍保留只读面板。参见[双端裁剪验证](../tools/ci/README.md#星轨挑战跨进程回归)。

在[星轨挑战](star-flight.md)中按 **F3** 暂停对局。查看「页面栈 → 星轨结算 / 目标」，准备和游玩阶段持有 1，结算后持有归零，窗口归属 Home。返回大厅后归属清空。

在 Editor 或开发构建的启动页点 **开发者工具 → 运行诊断**，或在晴空港点 **全部模块 → 运行诊断**。模块的操作记录旁也能打开。键盘按 **F3** 开关，按 **Esc** 返回原画面。诊断面板覆盖当前界面，保留原来的商店、页面、窗口和切场任务。

## 先看一次切场

进入 **场景切换**，先到补给站。再去训练场，在 2/5 处按 F3。此时两个场景共存。**冻结快照** 只停止刷新，后台任务仍能完成。恢复刷新后核对最新状态。关面板，取消切场，再按 F3 对比。

| 时点 | 共享徽标 | 已进入场景的资源 | 候选资源 |
| --- | ---: | ---: | ---: |
| 大厅首页，无练习场景 | 3 | 0 | 0 |
| 已进入补给站 | 4 | 5 | 0 |
| 训练场准备到 2/5 | 5 | 5 | 2 |
| 取消后 | 4 | 5 | 0 |

徽标由全局持有一份。账号、可见页面以及每个已进入或正在准备的练习场景各持有一份。下方的专属卡片另计。场景资源数按各作用域归属的句柄计数，同一资源可被两个场景各持有一次。详见[场景资源预加载](client-startup-showcase.md#场景资源预加载)。

## 四个区域怎么读

| 区域 | 可以复现的操作 | 观察结果 |
| --- | --- | --- |
| 客户端阶段 | 在启动调试里暂停预加载，或在客户端运行期执行挂起、恢复 | 启动时显示 GGClient 步骤和已完成数。进大厅后显示模块数、运行状态、本地会话序号和练习场景。独立大厅没有启动交接 |
| 资源持有 | 在资源管理中点两次 **加载 / 获取引用**，再点两次 **释放一个引用** | `showcase` 中配置持有数从 0 到 2 再回到 0。双组示例先释放 lobby，room 的共享持有仍为 1。另列启动预载、商店已交付图标和特效租约 |
| 请求与重试 | 在 HTTP 网络中点 **服务不可用 503**，再点 **重试** | 同一请求链的手动重试从 0 变 1，HTTP 与业务码均为 503。取消后新发成功请求，手动次数归零 |
| 页面栈 | 进入 UI 导航，点 **进入背包 → 打开详情窗口**，再返回主页 | 页面栈从 `Home → Inventory` 回到 `Home`，Details 跟随 Inventory 关闭。HTTP 提示单列，不计入 GGUI 窗口 |

资料与联机恢复分别显示最近一轮 GGClient 的重试数，首次尝试不算重试。WebSocket 显示独立连接当前连续重试数，握手成功归零。启动更新单列传输重试。未挂载的功能可能显示 0 或横线。面板只汇总 Demo 已接入的分组、请求和大厅注册的两个 GGUI 页面。

## 生命周期与隐私

[采样代码](../unity_project/Assets/FrameworkShowcase/RuntimeDiagnostics.cs)只读取状态、`Inspect` 返回的计数和现有持有者记录。不开新请求，不获取资源句柄，不注册回调，也不读取图标或资源正文。请求名只取三个固定回环路由，面板不收集地址、请求头、Token、业务响应或用户 ID。

[面板](../unity_project/Assets/FrameworkShowcase/RuntimePanel.cs)在显示时每 250 ms 采样一次。每个宿主只保留最新一帧的文本、整数和布尔值。冻结时不再采样，关闭、换号、宿主退出时清空。启动页与大厅各自管理面板，跨场景不继承冻结状态。更细的任务和内存信息仍在 **异步任务监控**、**内存监控 / 压测** 中查看。

## 开发版故障演练

在 Editor 或 **Build Windows Showcase** 开发版中，进入晴空港后按 **F3**。故障操作在四张只读卡片上方。启动页只观察启动过程。每次只执行一项，冻结时禁止发起新演练。按钮变灰表示前置条件未满足或上一项还在运行。

| 按钮 | 触发的路径 | 验收读数 |
| --- | --- | --- |
| 任务超时 | 本地任务占用一个后台名额，暂留回调直至 750 ms 截止时间，再投递迟到回调 | `LimitedBatch` 超时一次、忽略迟到回调一次，任务预算归还，重新读取配置成功 |
| 资源缺失 | 在独立的 `diagnostic-probe` 分组读取不存在的 Resources 条目，再读取真实配置 | 重试 1 次，临时持有 1 → 0。资源管理页原有配置和持有数不变 |
| 资料 503 | 回环服务拒绝第一次资料读取，GGClient 按当前策略重试 | 两次读取，重试 1 次，原订阅仍有效。重试上限为 0 时不可用 |
| Token 过期 | 本地认证服务让当前访问凭据失效，GGUser 收到 401 后刷新并重放一次受保护的读取 | 刷新 1 次，无额外登录。新一轮 GGClient 恢复重试为 0 |
| 断开连接 | 服务端断开当前 WebSocket。GGClient 校验会话、重新订阅并补拉 | 补回 2 条积分记录，共加 5 分，只有 1 个有效订阅 |

前两项可离线操作。后三项要求从 **联机探索 → 启程** 进入，等待首次订阅完成。建议按表中顺序测试。第一项模拟任务回调延误，不改变系统网络或 HTTP 超时设置。临时配置由与大厅相同的 Resources 后端加载，用独立的 GGResource 实例隔离。卡片内的 HTTP 手动重试、资料重试、联机重试和本次演练结果分别计数。

[故障控制代码](../unity_project/Assets/FrameworkShowcase/RuntimeFaults.cs)只操作本机演示服务。面板不订阅业务事件。关闭、换号或退出会取消观察和本地任务、清除结果。已触发的联机恢复由大厅继续管理，重新打开不会收到上一轮结果。记录只含演练名、计数、状态或异常类型，不输出请求正文、访问凭据或异常消息。

## 正式构建隔离

新增控制器、故障按钮和演练断言由 `UNITY_EDITOR || DEVELOPMENT_BUILD` 控制。旧的启动故障选项、模块故障按钮及自动注入的 Player 回归参数也限制到开发环境。正式版按 F3 或点击启动页的「运行诊断」仍可查看和冻结快照。

在同一份源码上依次使用 **GGFramework → Demo → Build Windows Showcase** 和 **Build Windows Release Showcase**。在仓库根目录用下面的命令核对 Windows Mono 程序集。脚本要求开发版中存在全部标记，正式版中没有这些标记，且两端都保留只读面板。两份产物分目录存放。正式版沿用 Unity 的 `DevelopmentOnly` 明文 HTTP 策略，联机回环体验请使用开发版。

```powershell
$managed = 'GGFrameworkDemo_Data/Managed/Assembly-CSharp.dll'
python tools/ci/check_fault_build.py "unity_project/output/showcase/$managed" "unity_project/output/showcase-release/$managed"
```

## 自动验证

完整回归两端都要求 8 条冒烟和 6 条启动诊断断言，另有 [12 条故障演练断言](../unity_project/Assets/FrameworkShowcase/RuntimeFaultVerification.cs)计入启动报告。[I5-02 验收记录](showcase-verification.md#i5-02-故障注入)。Windows 构建还可以在独立输出目录复现[云海航线](../unity_project/Assets/FrameworkShowcase/SkyportVerification.cs)。图形模式需要可见窗口与 D3D11，在启动页、背包详情、切场准备和取消后各保留一张诊断图。自动试购先核对启动交接的 V2，再明确切到 V1 购买星露药剂。

```powershell
# 在 Demo 根目录执行，使用已构建的 Player
$player = '.\unity_project\output\showcase\GGFrameworkDemo.exe'
& $player -force-d3d11 -screen-fullscreen 0 -screen-width 1280 -screen-height 720 --showcase-skyport --showcase-output "$PWD\skyport-frames"
```

隐藏窗口的运行器可额外传 `--showcase-route-only`，仍需图形设备。这个模式只走交互流程和状态断言，显式调用与界面相同的采样方法，不生成图片。截图验收必须省略这个标志并检查非空图片。

[双端回归记录](showcase-verification.md#i5-01-运行诊断) · [CI 对应断言](../ci/unity-regression.json)
