# FUI UGUI

`FUI UGUI` is the uGUI rendering backend for FUI. It provides the `FUI.Rendering.UGUI` runtime assembly: the `View` base class, the built-in `Element` types, asset loader contracts, and uGUI-specific utilities.

## Requirements

- Unity 6000.0 or newer.
- `com.fujisheng.fui` 2.0.0.
- `com.unity.ugui` 2.0.0 (resolved automatically as a package dependency).

## Installation

Install `com.fujisheng.fui.ugui` through the Unity Package Manager. The package depends on `com.fujisheng.fui` and `com.unity.ugui`, so Unity resolves both dependencies when the package is added. Do not add the same package twice through different sources.

## Namespace

Runtime types live in the `FUI.Rendering.UGUI` namespace; built-in Elements live in `FUI.Rendering.UGUI.Elements`.

## Relationship to FUI Core & Dual-Backend Parity

`com.fujisheng.fui` contains the renderer-neutral core: MVVM primitives, source-generated bindings, typed navigation, Transitions, and the 20 consolidated `FUI.Rendering` contracts. This package implements all 20 element contracts and all 8 `IView` capabilities (`IView`, `IViewPreparation`, `IViewUpdate`, `IViewInputFocus`, `IViewInputScope`, `IViewContentLifecycle`, `IExternalValueSynchronizationHost`, `IViewTransitionSource`), enabling shared ViewModels, Presenters, Routes, RedDot keys, and transitions to run side by side across UGUI and URUI.

Out-of-the-box hosting lives directly in `FUI.Rendering.UGUI`:

- `ViewProvider` (`IRoutedViewProvider`) and `ResourcesAssetScope` handle prefab loading, per-page asset lease ownership, preloading, and release without custom provider boilerplate.
- `NavigatorBuilderExtensions` provides `.UseUgui(...)` and `.UseUguiResources(...)` to mount UGUI alongside URUI inside a single `Navigator`.

List bindings use `IListView.ItemsSource`. Assign `IListView.ScrollRequest` from the ViewModel to reveal an item by data index. A `ScrollListElement` with a fixed grid or a fixed-size row layout realizes a bounded window of entries with pooled reuse.

## Documentation

See the `Documentation~` folder shipped with this package for installation, minimal usage, backend selection, and limitations.

## License

MIT. See [Third Party Notices](Third%20Party%20Notices.md) for the Unity Companion License notice and package dependencies.
