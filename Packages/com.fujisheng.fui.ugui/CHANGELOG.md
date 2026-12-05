# Changelog

All notable public changes to `com.fujisheng.fui.ugui` are documented here. Versions follow Semantic Versioning.

## [Unreleased]

### Changed

- Migrated all built-in UGUI Element components to the 20 consolidated renderer-neutral `FUI.Rendering` contracts with zero `[Obsolete]` shims.
- Updated `View` to implement all 8 `IView` capability interfaces (`IView`, `IViewPreparation`, `IViewUpdate`, `IViewInputFocus`, `IViewInputScope`, `IViewContentLifecycle`, `IExternalValueSynchronizationHost`, `IViewTransitionSource`) with pre-initialization property buffering and safe destruction cleanup.

### Added

- Built-in UGUI hosting layer (`ViewProvider`, `ResourcesAssetScope`, `AssetScopeLoader`, `PreloadLease`, `ViewLease`) and `NavigatorBuilderExtensions` (`UseUgui`, `UseUguiResources`).
- Pooled virtualization and zero-GC hot-path improvements in list and element bindings.

## [1.0.0] - 2026-11-03

### Added

- 从 com.fujisheng.fui 抽离 uGUI 运行时渲染层，建立独立的 `com.fujisheng.fui.ugui` 包。
- 包含 `FUI.Rendering.UGUI` 程序集：`View` 基类、内置 `Element`、资源加载契约与 uGUI 工具。
- 依赖 `com.fujisheng.fui` 2.0.0 与 `com.unity.ugui` 2.0.0。
