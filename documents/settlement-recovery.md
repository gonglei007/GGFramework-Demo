# 回执丢了，结算成功了吗

[返回 Demo](../README.md) · [Windows 客户端](../unity_project/Assets/FrameworkShowcase/SettlementPlayer.cs) · [进程控制与账本](../tools/ci/settlement.py) · [失败反例](../tools/ci/test_settlement.py) · [Unity 主线运行](https://github.com/gonglei007/GGFramework-Demo/actions/workflows/unity-regression.yml)

同一个 Windows Development Player 连续连接三个独立启动的 Python 服务端进程。客户端只发送领取号和场次，服务端从固定样本中取分数。每次换进程都重连回环 TCP，先查权威快照。控制脚本在进程退出后重新打开同一份 SQLite，读取全部流水。

## 看哪一步

| 注入位置 | 客户端看到什么 | 进程退出后核对什么 |
|---|---|---|
| m1 红场插入后、提交前，服务端退出 41 | 连接断开，结果未知，余额 0 | 重开库没有流水。重连后用 m1 原键补交，得到版本 1、余额 10 |
| m2 蓝场提交后、响应前，服务端退出 42 | 连接断开，暂时仍显示 10 | 已有两条流水。快照返回版本 2、余额 17，重投 m2 只返回原回执 |
| 第三次连接故意重取 m1，再把 m2 改成红场 | 旧回执是 10，显示值保持 17。冲突也不改变余额 | 再领 m3 金场后正常退出，恰有三行，余额依次为 10、17、21 |

金额和版本由服务端决定。只接受版本更高的绝对余额。这个规则不适用于只传增量的消息，也没有处理跨帐号版本重置。领取号在固定单帐号样本中唯一，样本没有验证业务方不能另造新领取号。

## 重放

在锁定依赖的 Windows 工作副本中使用 Unity 6000.7.0f1，通过 **GGFramework → Demo → Build Windows Showcase** 重建同一提交的 Player。完整 CI 先执行[桌面回归](../tools/ci/README.md)和[图形对照](player-performance.md)，再执行下列步骤。请给每轮一个全新目录。

```powershell
$dest = Join-Path $env:TEMP ("gg-settlement-" + [guid]::NewGuid().ToString("N"))
python tools/ci/settlement.py --output $dest
Get-Content "$dest/public/settlement.json"
```

控制器仅监听 127.0.0.1 的临时端口，使用独立临时目录交换端口号。通过条件包括同轮标识、两次非正常退出、一次正常退出、全部 11 条客户端观测和三次账本核查。保留本地 `settlement-private/player.log` 排错。公共报告只记录本轮样本，不包含路径、端口或数据库。手工复现时，提交号取自当前 Git 工作树，务必先重建，避免使用旧可执行文件。

仅核对服务端剧本可执行 `python -m unittest discover -s tools/ci -p test_settlement.py`。这会真的启动三次服务端，用 Python 客户端验证协议。完整回归另起一个无图形 Windows Player，检查 Unity Text 组件的值，未验收屏幕画面、移动网络、登录鉴权、支付或生产数据库。此路径独立于大厅 WebSocket 和普通启动流程。
