# ViewModel and generated binding

`[ViewModule]` defines the generated namespace and property mode. `[ViewContract]` connects one ViewModel to one named View. `[Bind]` connects a ViewModel property to an Element bindable property, while `[Command]` connects a method to an Element command.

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

## Shorthand `[Bind("Target")]` and `[Command("Target")]` inference

When the target type or command signature maps unambiguously to a standard contract, omit the second argument:

| Member / Signature | Inferred Target |
|---|---|
| `ObservableList<T>` property | `IListView.ItemsSource` |
| `ItemScrollRequest` / `ItemScrollRequest?` property | `IListView.ScrollRequest` |
| `FUI.Presentation.ProjectionTemplate` property | `IProjectionTemplateElement.Template` |
| `FUI.Rendering.Rgba` property | `IGraphicElement.Tint` |
| `FUI.RedDot.RedDotKey` property (when `FUI.RedDot` is present) | `IRedDotElement.Key` |
| `string` property | `ITextElement.Text` |
| `void Method()` (with optional trailing `CancellationToken`) | `IButtonElement.Click` |
| `void Method(bool)` (with optional trailing `CancellationToken`) | `IToggleElement.ValueChanged` |
| `void Method(float)` (with optional trailing `CancellationToken`) | `ISliderElement.ValueChanged` |
| `void Method(int)` (with optional trailing `CancellationToken`) | `IDropdownElement.ValueChanged` |

Ambiguous signatures (such as `bool`/`int`/`float` properties or `string` commands) emit `FUI0006` and require an explicit `nameof(...)` target.

## Batched list updates (`ObservableList<T>`)

Use `DeferNotifications()` to coalesce multiple list edits into a single notification, or `ReplaceAll(...)` / `SyncFrom(...)` to update items in place without allocating intermediate collections or triggering per-element rebuilds:

```csharp
using (Items.DeferNotifications())
{
    // Add / Remove / Clear emit one coalesced notification on exit.
}
```

## Pure vs Mixed mode & `Unity.FUI.CodeGen`

Pure mode requires `[ObservableProperty]` fields. Mixed mode permits automatic properties using the official Unity `ILPostProcessor` (`Unity.FUI.CodeGen`), preserving valid Portable PDB spans without custom external script hooks. Prefer Pure mode unless an existing public model contract requires automatic properties.

Analyzer diagnostics (`FUI0001`–`FUI0010`, `FUI0301`) catch invalid element names, incompatible types, ambiguous shorthand targets, unsupported members, duplicate contracts, or missing partial declarations at compile time.
