# 后端无关 Element 契约

> `com.fujisheng.fui` 在 `FUI.Rendering` 中定义了 20 个渲染无关的聚合 Element 契约。[`com.fujisheng.fui.ugui`](../../../com.fujisheng.fui.ugui/README.md)（`FUI.Rendering.UGUI`）与 [`com.fujisheng.fui.urui`](../../../com.fujisheng.fui.urui/README.md)（`FUI.Rendering.URUI`）完整实现同一套契约，使相同的 ViewModel 与 Presenter 可同时运行在双后端之上。

Element 将底层渲染控件适配为 FUI 可绑定属性与 Command。底层控件保持视觉状态来源，Element 负责绑定状态、事件方向、资源清理与动态 Lease 托管。

## 20 个聚合契约一览

| 分组 | 接口（`FUI.Rendering`） |
|---|---|
| 基础与外观 | `IElement`、`IGraphicElement`、`ISelectableElement`、`ITransformElement` |
| 显示与滚动 | `ITextElement`、`IImageElement`、`IScrollViewElement` |
| 交互控件 | `IButtonElement`、`IToggleElement`、`IProgressElement`、`ISliderElement`、`IDropdownElement`、`IInputFieldElement` |
| 列表与组合 | `IListView`、`IModelElement`、`IDynamicViewElement`、`IProjectionTemplateElement` |
| 指针与矢量 | `IPointerContactElement`、`IPointerDragElement`、`IConnectionLinesElement` |

> 可选包 [`com.fujisheng.fui.reddot`](../../../com.fujisheng.fui.reddot/README.md) 基于相同契约体系提供 `IRedDotElement`（`FUI.RedDot`）。游戏专属控件契约应隔离在项目侧核心程序集中（如 `Game.UI.Core`），避免污染 FUI Core。

双向控件遵循固定事件方向：

```text
ViewModel → BindableProperty → 后端 SetValueWithoutNotify → 渲染控件
用户输入 → 渲染控件事件 → BindableProperty 与 Command
```

绑定时优先使用渲染无关接口（如 `ITextElement.Text`、`IButtonElement.Click`）或简写 `[Bind("Target")]` / `[Command("Target")]`；仅在确实依赖后端独有能力时（例如 TMP 专属特性 `TMPTextElement.AutoSize`）才直接绑定具体实现类。
