# GGNetwork WebSocket 长连接

下列步骤适用于离线启动或独立大厅。联机启动时大厅已建立连接，同一条连接也用于回显与推送。服务断开时改由 [联机恢复面板](client-startup-showcase.md#联机恢复) 所用的 ClientRecovery 协调会话检查、握手、订阅和补拉，独立示例的重连计时器不会同时执行。

1. 在 Unity 运行体验大厅，打开「HTTP 网络」，点击「连接本地 WebSocket」。完成握手后会显示会话编号，并收到欢迎推送。
2. 输入一条消息并点击「发送并接收回显」，检查服务返回相同内容。点击「请求服务端推送」，观察单独的推送结果。
3. 点击「模拟服务端断线」。本地服务关闭连接，Demo 会短暂等待并自动重连。看到新的会话编号后再发送一条消息。
4. 再次模拟断线，在「等待自动重连」时点击「主动断开」。等待超过重连间隔，界面保持「已断开」。

WebSocket/Pomelo 客户端通过 UPM 安装 [GGNetwork WebSocket 0.1.0-preview.1](https://github.com/gonglei007/GGFramework-GGNetwork/tree/websocket-v0.1.0-preview.1/GGNetwork/Packages/com.gonglei.ggframework.ggnetwork.websocket)，项目固定到 [`faaf563`](https://github.com/gonglei007/GGFramework-GGNetwork/commit/faaf563ac508046e2b88c02e8c33be65392bfa4e)。Demo 管理重连间隔、尝试上限和界面状态。服务监听 `127.0.0.1` 的临时端口，支持示例握手、心跳、回显和推送，随体验退出一起关闭。运行无需外部服务器或构建样例资源包。

## 收发与重连时序

```mermaid
sequenceDiagram
    participant Demo as Demo 界面与重连调度
    participant Client as GGNetwork 客户端
    participant Server as 本机 WebSocket 服务
    Demo->>Client: 连接本机服务
    Client->>Server: 建立连接并完成 Pomelo 握手
    Server-->>Client: 握手响应携带会话编号
    Client-->>Demo: 显示本次会话
    Server-->>Client: 发送欢迎推送
    Client-->>Demo: 更新最近推送
    Demo->>Client: 发送回显请求
    Client->>Server: 发送消息
    Server-->>Client: 回显相同内容
    Client-->>Demo: 更新回显结果
    Note over Server: 模拟服务端断线
    Server-->>Client: 关闭当前连接
    Client-->>Demo: 通知断开
    Note over Demo: 在重连次数上限内等待后重试
    Demo->>Client: 发起下一次连接
    Client->>Server: 建立新连接并握手
    Server-->>Client: 握手响应携带新会话编号
    Client-->>Demo: 恢复收发，显示新会话编号
```

主动断开会取消后续重连。图中展示从一次服务端关闭恢复成功的路径。

Editor 和 Windows Player 的主冒烟回归都会启动本地回环服务，验证握手与欢迎推送、Unicode 回显、单独推送、自动重连和重连后继续通信。回归还会在等待重连时主动断开，并暂存一条来自旧会话的真实推送，在新会话建立后投递，检查它没有更改当前会话和推送计数。
