# ViewModel 与生成绑定

`[ViewModule]` 定义生成命名空间与属性模式；`[ViewContract]` 将 ViewModel 连接到命名 View；`[Bind]` 连接 ViewModel 属性和 Element 属性；`[Command]` 连接方法和 Element Command。

```csharp
[ObservableProperty]
[Bind("Title")]
string title = "Settings";

[ObservableProperty]
[Bind("Volume", nameof(ISliderElement.Value), BindingMode.TwoWay)]
float volume = 0.5F;

[Command("Close")]
public void Close() { }
```

## `[Bind("Target")]` 与 `[Command("Target")]` 无歧义简写推断

当绑定值类型（若使用了 Converter 则按 Converter 输出类型判定）或命令参数签名与单一标准契约一一对应时，可直接省略第二个参数：

| 属性值类型 / 方法签名 | 自动推断目标 |
|---|---|
| `ObservableList<T>` 属性 | `IListView.ItemsSource` |
| `ItemScrollRequest` / `ItemScrollRequest?` 属性 | `IListView.ScrollRequest` |
| `FUI.Presentation.ProjectionTemplate` 属性 | `IProjectionTemplateElement.Template` |
| `FUI.Rendering.Rgba` 属性 | `IGraphicElement.Tint` |
| `FUI.RedDot.RedDotKey` 属性（项目引用 `FUI.RedDot` 时） | `IRedDotElement.Key` |
| `string` 属性 | `ITextElement.Text` |
| `()` 无参方法（支持末尾可选 `CancellationToken`） | `IButtonElement.Click` |
| `(bool)` 方法（支持末尾可选 `CancellationToken`） | `IToggleElement.ValueChanged` |
| `(float)` 方法（支持末尾可选 `CancellationToken`） | `ISliderElement.ValueChanged` |
| `(int)` 方法（支持末尾可选 `CancellationToken`） | `IDropdownElement.ValueChanged` |

存在多义性的签名（例如 `bool`/`int`/`float` 属性或 `string` 命令）会触发编译期错误 `FUI0006`，必须显式指定 `nameof(...)`。

## 列表批量更新与原地复用（`ObservableList<T>`）

在批改列表时使用 `DeferNotifications()` 将多次增删改合并为单次通知；需要整表刷新或原地同步数据时使用 `ReplaceAll(...)` 或 `SyncFrom(...)`，避免重建 `ObservableList<T>` 导致的分配与视图整表重刷：

```csharp
using (Items.DeferNotifications())
{
    // 作用域内多次增删只在 Dispose 时合并通知一次（无实际变更时不通知）。
}
```

## Pure / Mixed 模式与 `Unity.FUI.CodeGen`

Pure 模式使用 `[ObservableProperty]` 字段。Mixed 模式支持自动属性，由 Unity 官方 `ILPostProcessor`（`Unity.FUI.CodeGen`）在编译期完成 IL 注入并保留合法 Portable PDB 序列点。新项目默认建议使用 Pure 模式，仅当既有公共契约需要自动属性时使用 Mixed 模式。

Element 名称、类型、成员、有歧义简写、重复 Contract 或 `partial` 声明错误都会触发编译期 Analyzer 诊断（`FUI0001`–`FUI0010`、`FUI0301`）。应直接修复诊断，禁止用运行时反射绕过生成绑定。
