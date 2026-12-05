# Renderer-neutral Elements

> `com.fujisheng.fui` defines the 20 consolidated renderer-neutral `FUI.Rendering` Element contracts. Both [`com.fujisheng.fui.ugui`](../../com.fujisheng.fui.ugui/README.md) (`FUI.Rendering.UGUI`) and [`com.fujisheng.fui.urui`](../../com.fujisheng.fui.urui/README.md) (`FUI.Rendering.URUI`) implement the same 20 contracts, allowing identical ViewModels and Presenters to run on both backends.

Elements adapt backend UI nodes/components to FUI bindable properties and commands. The backend toolkit stays the visual source of truth, while the Element owns binding-facing state, event direction, cleanup, and dynamic resource leases.

## The 20 consolidated contracts

| Group | Interfaces (`FUI.Rendering`) |
|---|---|
| Core & Styling | `IElement`, `IGraphicElement`, `ISelectableElement`, `ITransformElement` |
| Display & Scroll | `ITextElement`, `IImageElement`, `IScrollViewElement` |
| Interactive Controls | `IButtonElement`, `IToggleElement`, `IProgressElement`, `ISliderElement`, `IDropdownElement`, `IInputFieldElement` |
| Lists & Composition | `IListView`, `IModelElement`, `IDynamicViewElement`, `IProjectionTemplateElement` |
| Pointer & Vector | `IPointerContactElement`, `IPointerDragElement`, `IConnectionLinesElement` |

> Extension packages such as [`com.fujisheng.fui.reddot`](../../com.fujisheng.fui.reddot/README.md) provide `IRedDotElement` (`FUI.RedDot`) on top of the same backend-neutral model. Game-specific controls stay isolated in game-level contract assemblies rather than FUI Core.

Two-way controls follow one direction rule:

```text
ViewModel → BindableProperty → Backend SetValueWithoutNotify → Toolkit component
User input → Toolkit event → BindableProperty and Command
```

Always bind against the renderer-neutral interface (or use shorthand `[Bind("Target")]` / `[Command("Target")]`) rather than concrete UGUI/URUI Element classes, unless a page explicitly needs backend-exclusive features such as `TMPTextElement.AutoSize`.
