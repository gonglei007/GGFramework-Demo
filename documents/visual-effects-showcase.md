# 2D、摄像机与全屏特效

在体验大厅打开 **渲染 / 特效**。示例固定到 [Effects 清理修复 `1d0365a`](https://github.com/gonglei007/GGFramework-GGRendering/commit/1d0365a98800b71782f2237b720e64a0d61dd93b)，包含 [Effects v0.1.0-preview.2](https://github.com/gonglei007/GGFramework-GGRendering/releases/tag/v0.1.0-preview.2) 的全部演示功能。

- **2D 场景特效**：命中火花、扩散冲击波、方向火花。监看加载次数、实例 ID 和池中数量，可验证首次加载、提前停止及实例复用。
- **摄像机特效**：震动改变预览摄像机的局部位置，推近改变正交视野。预览中的菱形标记可用于观察幅度；两个效果可以叠加。
- **全屏特效**：闪光、受击暗角和淡黑转场覆盖大厅窗口。新的全屏效果会替代当前效果。

点击 **卸载特效场景** 可结束所有效果并释放资源。Editor 与 Windows Player 的冒烟检查验证两种新 Prefab 的并行读取、Sprite 归池重置、摄像机与全屏效果在时间缩放归零时的运行，以及卸载后的资源清理。

## Windows Player 实拍

下图来自配置版 Demo `5a2d6a5` 的 Windows Player，展示 **2D 冲击波** 与 **摄像机推近** 叠加时的预览和资源租约计数。可用菱形标记观察镜头缩放。全屏覆盖效果的逐像素验证见 [GGRendering D3D11 验收](https://github.com/gonglei007/GGFramework-GGRendering/blob/main/docs/effects-regression.md)。

![冲击波在摄像机预览内扩散，资源租约为 1](images/showcase-effect-shockwave-camera.png)

## 特效配方

[EffectRecipes.json](../unity_project/Assets/FrameworkShowcase/Resources/FrameworkShowcase/EffectRecipes.json) 定义特效按钮和播放参数。每条配方包含唯一的 `id`、按钮 `label`、`kind` 和以秒为单位的 `duration`。

| `kind` | 专用参数 |
| --- | --- |
| `prefab` | `resource` 使用相对于 `Resources` 的 Prefab 路径，省略扩展名。GGResource 加载资源，Effects 管理实例复用。 |
| `shake`、`zoom` | `strength` 是局部位置震动幅度或镜头缩放比例。`zoom` 的值在 0 与 1 之间。 |
| `flash`、`vignette`、`fade` | `color` 使用 HTML 颜色，例如 `#B3E6FFCC`。末两位可指定不透明度。 |

复制一条配方并修改 `id`，可以用同一种效果增加按钮。Prefab 的粒子、Sprite 和材质仍可在 Unity Inspector 中编辑。重新进入 Play Mode 读取修改后的配方，Windows Player 需要重新构建。
