# Changelog

All notable public changes to `com.fujisheng.fui` are documented here. Versions follow Semantic Versioning.

## [Unreleased]

### Added

- `FUI0301` checks ViewModel and Presenter source for renderer-owned objects. Generated binding contexts have assembly and derived-type visibility.
- `Unity.FUI.CodeGen` (`FuiILPostProcessor`) replaces legacy custom IL post-processing scripts using Unity's official `ILPostProcessor` pipeline while preserving valid sequence points in Portable PDBs.
- Consolidated 20 renderer-neutral Element contracts (`IElement`, `IGraphicElement`, `ISelectableElement`, `ITransformElement`, `ITextElement`, `IImageElement`, `IScrollViewElement`, `IButtonElement`, `IToggleElement`, `IProgressElement`, `ISliderElement`, `IDropdownElement`, `IInputFieldElement`, `IListView`, `IModelElement`, `IDynamicViewElement`, `IProjectionTemplateElement`, `IPointerContactElement`, `IPointerDragElement`, `IConnectionLinesElement`) across Core and all rendering backends, with zero `[Obsolete]` compatibility shims.
- `CompositeViewProvider`, `IRoutedViewProvider`, and fluent `NavigatorBuilder` for zero-boilerplate single- or dual-backend `Navigator` composition.
- `IViewTransitionSource` moved with `FUI.Transitions` into `FUI.Core` (`noEngineReferences: true`), enabling automatic view-level transition fallback when `RoutePolicy` specifies no transition provider.
- Unambiguous shorthand `[Bind("Target")]` and `[Command("Target")]` attribute target inference in `FUI.Generators`, with `FUI0006` diagnostics for ambiguous or uninferable signatures.
- `ObservableList<T>.DeferNotifications()`, `ReplaceAll(...)`, and `SyncFrom(...)` overloads for batched collection updates and in-place item reuse without redundant collection notifications or allocations.
- Source-linked .NET Core/Navigation projects and portable contract tests under `tools/dotnet`, verifying Pure/shorthand bindings, zero-GC hot paths, and `ObservableList<T>` batching against the actual runtime.

### Changed

- All Element interfaces consolidated into the 20 unified contracts above (`IListView.ItemsSource`, `IListView.ScrollRequest`, `IButtonElement.Click`, `ITextElement.Text`, etc.); fragmented capability interfaces removed without `[Obsolete]` shims.
- Hardened analyzers `FUI0001`–`FUI0010` and `FUI.Core` hot paths for zero-GC operation while preserving `noEngineReferences: true` on `FUI.Core` and `FUI.Navigation`.

### Fixed

- Dispatch an awaited main-thread switch continuation directly to the captured synchronization context and propagate cancellation/async-flow safely on Mono and Unity.
- Fix transition/open/close race conditions and late-resource cleanup across synchronous and asynchronous navigation queues.

## [2.0.0] - 2026-11-03

### Breaking Changes

- 抽离 uGUI 渲染层到独立的 `com.fujisheng.fui.ugui` 包。`com.fujisheng.fui` 不再声明 `com.unity.ugui` 依赖，也不再内置 `FUI.Rendering.UGUI` 程序集、uGUI Settings Sample 与 uGUI 专用 Editor 工具（Page Wizard、Binding Inspector、View Validator）。
- 命名空间和类型名保持不变（`FUI.Rendering.UGUI`、`FUI.Rendering.UGUI.Elements`、`FUI.Editor.*`）；uGUI 项目升级到 2.0.0 时需同时安装 `com.fujisheng.fui.ugui` 1.0.0。

## [1.0.3] - 2026-09-02

### Fixed

- Rebuilt and verified the packaged Source Generator so `Roslyn~/FUI.Generators.dll` is byte-identical to the checked-in generator source.

## [1.0.2] - 2026-08-31

### Changed

- Moved all FUI editor tools from `Tools/FUI/...` to the top-level `FUI/...` menu.

## [1.0.1] - 2026-08-31

### Fixed

- Rebuilt the packaged Generator after repository normalization so source, Package DLL, and Settings Sample DLL pass the strict identity gate.
- Made repository verification portable when `rg` is unavailable and added an idempotent GitHub Release recovery path.

## [1.0.0] - 2026-08-31

First stable public release.

- Source-generated MVVM binding and diagnostics.
- Typed routes and `ViewHandle` navigation.
- Synchronous and asynchronous navigation with failure rollback.
- Explicit view, asset, preload, and input-gate leases.
- uGUI Elements, list bindings, nested views, and custom Element extension points.
- Page Wizard, Binding Inspector, prefab validation, and build validation.
- Pure and Mixed observable-property modes.

The repository contains earlier internal development history. Version `1.0.0` is the first supported public API baseline.
