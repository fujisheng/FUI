using FUI.Binding;
using FUI.Diagnostics;
using FUI.Infrastructure;
using FUI.Presentation;
using FUI.Resources;
using FUI.Rendering;
using FUI.Transitions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace FUI.Navigation
{
    /// <summary>
    /// 实现 View 的同步与异步创建、打开、关闭、Transition 提交及失败回滚流程。
    /// </summary>
    public sealed partial class Navigator
    {
        ViewHandle OpenSync(
            Route route,
            ObservableObject viewModel,
            object param,
            OpenOptions options,
            OpenOrigin origin,
            ViewHandle owner,
            HashSet<Route> routePath,
            OpenRequest request = null)
        {
            if (TryReuseActive(route, viewModel, param, options, origin, owner, routePath, request, out var reusedHandle))
            {
                return reusedHandle;
            }

            // RequiredBefore、页面本体和 AttachedAfter 共用同一回滚列表，任一步失败都按所有权逆序释放。
            var dependencies = new List<ViewHandle>();
            NavigationEntry instance = null;
            IViewLease viewLease = null;
            PreparedResource pendingPreload = default;
            try
            {
                BeginNewOpen(route, viewModel, origin, owner, out instance);
                OpenDependenciesSync(route, DependencyTiming.RequiredBefore, instance, routePath, dependencies, request);
                instance.State = ViewState.Loading;
                if (instance.Instance == null)
                {
                    pendingPreload = TakeOpenResource(request, route);
                    viewLease = (request?.Provider ?? viewProvider).Create(route.Descriptor, pendingPreload.Lease)
                        ?? throw new InvalidOperationException($"The provider could not create View '{route.AssetKey}'.");
                    pendingPreload = default;
                    instance.ViewLease = viewLease;
                    viewLease = null;
                }

                PrepareAndEnableOpeningView(instance, route, viewModel, param);

                EnsureOpenRequestCurrent(request);
                if (!CommitOpenAndCheckReentrancy(instance, options, origin, request, out var replaced))
                {
                    routePath.Remove(route);
                    return instance.Handle;
                }

                OpenDependenciesSync(route, DependencyTiming.AttachedAfter, instance, routePath, dependencies, request);
                FinalizeOpenSuccess(instance, replaced, route, routePath, request);
                return instance.Handle;
            }
            catch (Exception exception)
            {
                CleanupFailedOpen(route, instance, viewLease, pendingPreload, dependencies, request, routePath, exception);
                throw;
            }
        }

        async ValueTask<ViewHandle> OpenAsyncCore(
            Route route,
            ObservableObject viewModel,
            object param,
            OpenOptions options,
            OpenOrigin origin,
            ViewHandle owner,
            HashSet<Route> routePath,
            OpenRequest request)
        {
            if (TryReuseActive(route, viewModel, param, options, origin, owner, routePath, request, out var reusedHandle))
            {
                return reusedHandle;
            }

            var dependencies = new List<ViewHandle>();
            NavigationEntry instance = null;
            IViewLease viewLease = null;
            PreparedResource pendingPreload = default;
            try
            {
                BeginNewOpen(route, viewModel, origin, owner, out instance);
                await OpenDependenciesAsync(route, DependencyTiming.RequiredBefore, instance, routePath, dependencies, request);
                EnsureOpenRequestCurrent(request);

                instance.State = ViewState.Loading;
                if (instance.Instance == null)
                {
                    pendingPreload = TakePreparedResource(request, route);
                    var provider = request.Provider ?? viewProvider;
                    var createTask = provider.CreateAsync(route.Descriptor, pendingPreload.Lease, request.Token);
                    if (createTask.IsCompletedSuccessfully)
                    {
                        viewLease = createTask.Result
                            ?? throw new InvalidOperationException($"The provider could not create View '{route.AssetKey}'.");
                    }
                    else
                    {
                        var created = await createTask;
                        await executionContext.SwitchToMainThreadAsync(CancellationToken.None);
                        viewLease = created
                            ?? throw new InvalidOperationException($"The provider could not create View '{route.AssetKey}'.");
                    }
                    pendingPreload = default;
                    EnsureOpenRequestCurrent(request);
                    if (shuttingDown || instance.State == ViewState.Destroyed)
                    {
                        throw new OperationCanceledException("The Navigator was shut down during view creation.");
                    }
                    instance.ViewLease = viewLease;
                    viewLease = null;
                }

                PrepareAndEnableOpeningView(instance, route, viewModel, param);

                EnsureOpenRequestCurrent(request);
                if (!CommitOpenAndCheckReentrancy(instance, options, origin, request, out var replaced))
                {
                    routePath.Remove(route);
                    return instance.Handle;
                }

                await OpenDependenciesAsync(route, DependencyTiming.AttachedAfter, instance, routePath, dependencies, request);
                FinalizeOpenSuccess(instance, replaced, route, routePath, request);
                return instance.Handle;
            }
            catch (Exception exception)
            {
                CleanupFailedOpen(route, instance, viewLease, pendingPreload, dependencies, request, routePath, exception);
                throw;
            }
        }

        bool TryReuseActive(
            Route route,
            ObservableObject viewModel,
            object param,
            OpenOptions options,
            OpenOrigin origin,
            ViewHandle owner,
            HashSet<Route> routePath,
            OpenRequest request,
            out ViewHandle reusedHandle)
        {
            EnsureOpenRequestCurrent(request);
            if (!TryEnterRoute(route, routePath))
            {
                throw new InvalidOperationException($"A dynamic route dependency cycle was detected at {route}.");
            }

            var existing = FindReusableActive(route);
            if (existing == null)
            {
                reusedHandle = ViewHandle.Invalid;
                return false;
            }

            var snapshot = CaptureNavigationSnapshot();
            try
            {
                RebindExistingViewModel(existing, viewModel, options);
                CommitExistingOpen(existing, origin, owner);
                EnsureOpenRequestCurrent(request);
                routePath.Remove(route);
                reusedHandle = existing.Handle;
                return true;
            }
            catch (Exception exception)
            {
                RestoreNavigationSnapshot(snapshot, exception);
                routePath.Remove(route);
                throw;
            }
        }

        void BeginNewOpen(
            Route route,
            ObservableObject viewModel,
            OpenOrigin origin,
            ViewHandle owner,
            out NavigationEntry instance)
        {
            instance = TakeCachedInstance(route, origin, owner) ?? NewInstance(route, origin, owner);
            RebindCachedViewModel(instance, viewModel);
            AcquireOperationGate(instance, OperationPhase.Open);
        }

        PreparedResource TakeOpenResource(OpenRequest request, Route route)
        {
            if (request != null)
            {
                return TakePreparedResource(request, route);
            }

            var shared = TakePreload(route);
            return new PreparedResource(shared, shared != null);
        }

        static void PrepareAndEnableOpeningView(
            NavigationEntry instance,
            Route route,
            ObservableObject viewModel,
            object param)
        {
            // 结构准备、首次绑定与 OnOpen 属于同一次后端更新；几何读取仍可在批次内建立屏障。
            var openingView = instance.Instance?.View ?? instance.ViewLease.View;
            using ((openingView as IViewUpdate)?.BeginUpdate())
            {
                if (instance.Instance == null)
                {
                    (openingView as IViewInputScope)?.SetBlocksInputBehind(route.Descriptor.Settings.BlocksInputBehind);
                    instance.Instance = route.Descriptor.CreateInstance(openingView, viewModel);
                }
                instance.State = ViewState.Opening;
                instance.Instance.Enable(param);
            }
        }

        bool CommitOpenAndCheckReentrancy(
            NavigationEntry instance,
            OpenOptions options,
            OpenOrigin origin,
            OpenRequest request,
            out NavigationEntry replaced)
        {
            if (shuttingDown
                || !CanNavigate(instance.State)
                || !entries.TryGetValue(instance.Handle, out var active)
                || !ReferenceEquals(active, instance))
            {
                replaced = null;
                if (shuttingDown || instance.State != ViewState.Closing)
                {
                    ReleaseDependencies(instance);
                }
                EnsureOpenRequestCurrent(request);
                return false;
            }

            var commitVersion = instance.OperationVersion;
            replaced = CommitOpen(instance, options, origin);
            if (!shuttingDown && IsCurrent(instance, commitVersion) && CanNavigate(instance.State))
            {
                return true;
            }

            // OnFocus 若重入关闭或 Shutdown 当前页面，不再挂接 AttachedAfter 依赖，并清理未闭合依赖。
            if (shuttingDown || instance.State != ViewState.Closing)
            {
                ReleaseDependencies(instance);
            }
            EnsureOpenRequestCurrent(request);
            return false;
        }

        void FinalizeOpenSuccess(
            NavigationEntry instance,
            NavigationEntry replaced,
            Route route,
            HashSet<Route> routePath,
            OpenRequest request)
        {
            if (replaced != null && replaced != instance)
            {
                Close(replaced.Handle);
            }

            EnsureOpenRequestCurrent(request);
            StartEnterTransition(instance);
            EnsureOpenRequestCurrent(request);
            routePath.Remove(route);
        }

        void CleanupFailedOpen(
            Route route,
            NavigationEntry instance,
            IViewLease viewLease,
            PreparedResource pendingPreload,
            List<ViewHandle> dependencies,
            OpenRequest request,
            HashSet<Route> routePath,
            Exception exception)
        {
            if (pendingPreload.Lease != null)
            {
                if (request == null || (pendingPreload.FromSharedPreload && CanRestoreSharedPreload(request)))
                {
                    RestorePreload(route, pendingPreload.Lease);
                }
                else
                {
                    DisposePreparedResource(pendingPreload.Lease);
                }
            }
            viewLease?.Dispose();
            RollbackOpen(instance, dependencies, exception);
            routePath.Remove(route);
        }

        NavigationEntry NewInstance(Route route, OpenOrigin origin, ViewHandle owner)
        {
            var handle = new ViewHandle(++nextHandle);
            var instance = new NavigationEntry
            {
                Handle = handle,
                Route = route,
                State = ViewState.Pending,
                OperationVersion = 1,
                ExplicitOwner = origin == OpenOrigin.Explicit,
            };
            if (owner.IsValid)
            {
                instance.Owners.Add(owner);
            }
            entries.Add(handle, instance);
            return instance;
        }

        IPreloadLease TakePreload(Route route)
        {
            if (!preloads.TryGetValue(route, out var preload))
            {
                return null;
            }

            preloads.Remove(route);
            return preload;
        }

        void RestorePreload(Route route, IPreloadLease preload)
        {
            if (preload == null)
            {
                return;
            }

            if (preloads.ContainsKey(route))
            {
                preload.Dispose();
                return;
            }

            preloads.Add(route, preload);
        }

        NavigationEntry CommitOpen(NavigationEntry instance, OpenOptions options, OpenOrigin origin)
        {
            executionContext.AssertMainThread();
            // 所有页面都参与独立 Canvas 排序；导航历史和焦点只属于显式打开页面。
            activeOrder.Add(instance.Handle);
            ReorderLayer(instance.Route.Descriptor.Settings.Layer);

            if (origin != OpenOrigin.Explicit || !instance.Route.Descriptor.Settings.TakeFocus)
            {
                return null;
            }

            var replaced = options.OpenMode == OpenMode.Replace ? GetFocused() : null;
            if (focusedHandle.IsValid && entries.TryGetValue(focusedHandle, out var previous) && previous != instance)
            {
                var hide = instance.Route.Descriptor.Settings.CoverageMode == CoverageMode.Hide;
                previous.Instance.Interactable = false;
                previous.HiddenByCoverage = hide;
                previous.State = ViewState.Covered;
                previous.Instance.Covered(hide);
            }

            if (instance.Route.Descriptor.Settings.HistoryMode == HistoryMode.Stack)
            {
                history.Add(instance.Handle);
            }

            focusedHandle = instance.Handle;
            instance.Instance.Focus();

            return replaced;
        }

        void StartEnterTransition(NavigationEntry instance)
        {
            var version = instance.OperationVersion;
            var transition = instance.Route.Descriptor.Settings.EnterTransitionProvider?.Get(instance.Instance.View)
                ?? (instance.Instance.View as IViewTransitionSource)?.EnterTransition;
            if (!IsCurrent(instance, version) || !CanNavigate(instance.State))
            {
                return;
            }
            if (instance.State == ViewState.Opening && transition == null)
            {
                instance.State = ViewState.Open;
            }
            if (instance.State != ViewState.Covered)
            {
                instance.Instance.Interactable = true;
            }
            ReleaseOperationGate(instance, version);

            if (transition != null && IsCurrent(instance, version) && CanNavigate(instance.State))
            {
                instance.ActiveTransition = transition;
                _ = CompleteOpenTransitionAsync(instance, version, transition);
            }
        }

        async Task CompleteOpenTransitionAsync(NavigationEntry instance, int version, ITransition transition)
        {
            try
            {
                await PlayTransitionSafelyAsync(instance, version, "OpenTransition", transition, CancellationToken.None);
                await executionContext.SwitchToMainThreadAsync();
                if (IsCurrent(instance, version) && instance.State == ViewState.Opening)
                {
                    instance.State = ViewState.Open;
                }
            }
            finally
            {
                if (ReferenceEquals(instance.ActiveTransition, transition))
                {
                    instance.ActiveTransition = null;
                }
            }
        }

        bool TryBeginClose(ViewHandle handle, out NavigationEntry instance, out int version)
        {
            if (!entries.TryGetValue(handle, out instance)
                || instance.State == ViewState.Closing
                || instance.State == ViewState.Destroyed
                || instance.State == ViewState.Failed)
            {
                version = 0;
                return false;
            }

            // 先使旧异步操作失效，再退出导航，保证 Back 和焦点决策立即生效。
            instance.OperationVersion++;
            version = instance.OperationVersion;
            ReleaseOperationGate(instance);
            AcquireOperationGate(instance, OperationPhase.Close);
            instance.State = ViewState.Closing;
            instance.Instance.Interactable = false;
            try
            {
                StopActiveTransition(instance);
            }
            catch (Exception exception)
            {
                LogFailure(instance, "StopEnterTransition", exception, "Continue closing");
            }
            // 保留退出页面的视觉和指针顺序，直到它变为不可见。
            history.Remove(handle);
            ReleaseFocusAfterClose(instance);
            return true;
        }

        async Task CompleteCloseOperationAsync(
            NavigationEntry instance,
            int version,
            ITransition transition,
            CancellationToken cancellationToken)
        {
            if (transition != null)
            {
                try
                {
                    await PlayTransitionSafelyAsync(instance, version, "CloseTransition", transition, cancellationToken);
                    await executionContext.SwitchToMainThreadAsync(CancellationToken.None);
                }
                finally
                {
                    if (ReferenceEquals(instance.ActiveTransition, transition))
                    {
                        instance.ActiveTransition = null;
                    }
                }
            }
            if (!IsCurrent(instance, version) || instance.State != ViewState.Closing)
            {
                ReleaseOperationGate(instance, version);
                return;
            }

            Exception failure = null;
            var canceledOnly = false;
            try
            {
                await instance.Instance.DisableAsync(cancellationToken, switchToMainThreadNoCancel);
                await executionContext.SwitchToMainThreadAsync(CancellationToken.None);
            }
            catch (Exception exception)
            {
                failure = exception;
                canceledOnly = exception is OperationCanceledException && cancellationToken.IsCancellationRequested;
                if (!canceledOnly)
                {
                    LogFailure(instance, "OnClose", exception, "Continue destruction");
                }
            }

            if (!IsCurrent(instance, version) || instance.State != ViewState.Closing)
            {
                ReleaseOperationGate(instance, version);
                return;
            }

            // 父页面生命周期结束后再释放依赖，避免父 OnClose 执行期间依赖已被销毁。
            ReleaseDependencies(instance);
            ReleaseOperationGate(instance, version);
            var layer = instance.Route.Descriptor.Settings.Layer;
            if ((failure != null && !canceledOnly) || !TryCacheInstance(instance))
            {
                DestroyInstance(instance, failure == null || canceledOnly ? "Close" : "CloseAfterFailure");
            }
            ReorderLayer(layer);
            if (instance.Route.Descriptor.Settings.BlocksInputBehind && GetFocused()?.Instance is { Interactable: true } focused)
            {
                (focused.View as IViewInputFocus)?.FocusInput();
            }
        }

        void DestroyInstance(NavigationEntry instance, string phase)
        {
            try
            {
                // 顶层 View 的资源所有权属于 ViewLease；Instance 只释放绑定与 Presenter。
                // 这样 Provider 在 Dispose 时只销毁一次实例，避免重复 Destroy。
                instance.Instance?.DestroyProjection();
            }
            catch (Exception exception)
            {
                LogFailure(instance, phase, exception, "Instance removed from Navigator");
            }
            finally
            {
                ReleaseOperationGate(instance);
                try
                {
                    instance.ViewLease?.Dispose();
                }
                catch (Exception exception)
                {
                    LogFailure(instance, phase + "Lease", exception, "Instance removed");
                }
                instance.ViewLease = null;
                entries.Remove(instance.Handle);
                activeOrder.Remove(instance.Handle);
                history.Remove(instance.Handle);
                instance.State = ViewState.Destroyed;
                RecordTerminalState(instance.Handle, ViewState.Destroyed);
            }
        }

        void RollbackOpen(NavigationEntry instance, List<ViewHandle> dependencies, Exception exception)
        {
            if (instance != null
                && entries.TryGetValue(instance.Handle, out var current)
                && ReferenceEquals(current, instance))
            {
                instance.OperationVersion++;
                instance.State = ViewState.Failed;
                ReleaseOperationGate(instance);
                LogFailure(instance, "Open", exception, "Roll back view and dependencies");
                var wasFocused = focusedHandle == instance.Handle;
                activeOrder.Remove(instance.Handle);
                history.Remove(instance.Handle);
                if (wasFocused)
                {
                    ReleaseFocusAfterClose(instance);
                }
                ReorderLayer(instance.Route.Descriptor.Settings.Layer);
                try
                {
                    instance.Instance?.DestroyProjection();
                }
                catch (Exception rollbackException)
                {
                    LogFailure(instance, "OpenRollback", rollbackException, "View removed");
                }
                try
                {
                    instance.ViewLease?.Dispose();
                }
                catch (Exception rollbackException)
                {
                    LogFailure(instance, "OpenLeaseRollback", rollbackException, "View removed");
                }
                instance.ViewLease = null;
                entries.Remove(instance.Handle);
                RecordTerminalState(instance.Handle, ViewState.Failed);
            }

            for (var index = dependencies.Count - 1; index >= 0; index--)
            {
                ReleaseOwner(dependencies[index], instance?.Handle ?? ViewHandle.Invalid);
            }
        }

    }
}
