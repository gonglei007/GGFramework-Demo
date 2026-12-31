# 启动失败后，旧请求还能进大厅吗

[返回 Demo](../README.md) · [Player 实验](../unity_project/Assets/FrameworkShowcase/ClientBootRecoveryPlayer.cs) · [校验器](../tools/ci/boot.py) · [反例测试](../tools/ci/test_boot.py) · [客户端底层通用系统](https://github.com/gonglei007/GameDevMind/blob/main/mds/3.研发能力/3.1.1.客户端底层通用系统.md)

在会话返回前点重试。第四次启动已进入大厅，第三次的结果才送到。这时只看最终界面，会漏掉旧订阅和多余对象。实验在每次采样时广播，并跟踪每个实例的创建批次、释放顺序和跨帧存活数。

## 五次启动

| 尝试 | 输入或操作 | 应观察到的结果 |
| --- | --- | --- |
| 1 | 配置文件中的版本不受支持 | 只调用配置阶段，会话和大厅均未启动 |
| 2 | 修正配置，大厅创建对象后抛错 | 先清理未登记的大厅，再由启动器释放会话和配置 |
| 3 | 暂停会话，取消后保留异步返回 | 配置先释放。第四次启动成功后再送回会话，旧结果当场释放 |
| 4 | 同一启动器重试成功，连续尝试接管两次 | 只接管一次，只有第四轮会话和大厅响应。销毁宿主后两者均释放 |
| 5 | 换宿主，等会话时直接销毁宿主 | 取消中的旧操作返回后没有新页面、监听器或实验对象 |

## 复现

按 [CI 准备说明](../tools/ci/README.md) 在 Unity 6000.7.0f1 构建 Windows x64 Mono Development Player。每次使用新的输出目录，从 Demo 根目录执行。

```powershell
python tools/ci/boot.py --output ./output/boot-01
python -m unittest discover -s tools/ci -p test_boot.py
```

打开 `output/boot-01/public/boot.json`。比较 `ready` 与 `late` 两行，后者的状态描述第三次尝试，广播响应则来自当前存活的对象。两行的 `responses` 都应是 `4.session,4.lobby`。再对照 `exit` 和 `closed`，`objects` 与 `listeners` 都应为零。每行的 `released` 只含自上次采样以来释放的句柄。

## 验证边界

入口由 [StartupShowcase](../unity_project/Assets/FrameworkShowcase/StartupShowcase.cs) 在专用参数下选择。使用锁定的 [StartupFlow](https://github.com/gonglei007/GGFramework-GGClient/blob/74628d0aa0b03358f5da8c00f579762f3ce4746e/ClientStartup/Runtime/StartupFlow.cs) 和 [StartupHandoff](https://github.com/gonglei007/GGFramework-GGClient/blob/74628d0aa0b03358f5da8c00f579762f3ce4746e/ClientStartup/Runtime/StartupHandoff.cs)，用本地配置、受控异步等待和测试对象替代真实登录、资源预载与大厅。未测外网、进程被强杀、显存回落或移动真机。完整业务入口另见 [启动与回归](../tools/ci/README.md)。
