using FUI.Navigation;
using FUI.Infrastructure;
using FUI.Presentation;
using FUI.Resources;
using FUI.Rendering;
using FUI.Transitions;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace FUI.Tests
{
    public sealed class NavigatorTests
    {
        TestViewProvider provider;
        TestExecutionContext executionContext;
        TestInputGate inputGate;
        Navigator manager;

        [SetUp]
        public void SetUp()
        {
            ReusableBindingContext.Reset();
            GeneratedBindingRegistry.Register<ReusableViewModel>(
                (view, viewModel) => new ReusableBindingContext(view, viewModel),
                () => new EmptyPresenter());
            provider = new TestViewProvider();
            executionContext = new TestExecutionContext();
            inputGate = new TestInputGate();
            manager = new Navigator(provider, executionContext, inputGate);
            manager.Initialize();
        }

        static RoutePolicy NonFocusingPolicy()
        {
            var method = typeof(RoutePolicy).GetMethod("WithFocus");
            Assert.IsNotNull(method, "路由应支持不获取导航焦点的提示覆盖层。");
            return (RoutePolicy)method.Invoke(new RoutePolicy(historyMode: HistoryMode.Transient), new object[] { false });
        }

        [Test]
        public void EnteringViewAcceptsBackOnceItsBindingsAreReady()
        {
            var transition = new TestTransitionProvider();
            var routes = new RouteHarness();
            var home = manager.Open(routes.Create("Home"));
            var page = routes.Create("Page", new RoutePolicy(
                coverageMode: CoverageMode.Hide, enterTransitionProvider: transition));
            var handle = manager.Open(page);

            Assert.That(manager.GetState(handle), Is.EqualTo(ViewState.Opening));
            Assert.That(transition.Transition.IsPlaying, Is.True);
            Assert.That(provider.Leases.Single(item => item.View.Name == "Page").View.Interactable, Is.True);
            Assert.That(manager.Back(), Is.True);
            Assert.That(manager.GetState(handle), Is.EqualTo(ViewState.Destroyed));
            Assert.That(transition.Transition.StopCount, Is.EqualTo(1));
            transition.Transition.Complete();
            Assert.That(manager.GetState(handle), Is.EqualTo(ViewState.Destroyed));
            Assert.That(manager.GetState(home), Is.EqualTo(ViewState.Open));
            Assert.That(provider.Leases.Single(item => item.View.Name == "Home").View.Interactable, Is.True);
        }

        [Test]
        public void NonFocusingOverlayLeavesPageInteractiveOnFirstAndRepeatedOpen()
        {
            var pageHarness = new RouteHarness();
            var overlayHarness = new RouteHarness();
            var page = pageHarness.Create("Page");
            var overlay = overlayHarness.Create("Overlay", NonFocusingPolicy());
            var pageHandle = manager.Open(page);
            var overlayHandle = manager.Open(overlay);
            Assert.That(manager.Open(overlay), Is.EqualTo(overlayHandle));
            Assert.That(manager.BringToFront(overlayHandle), Is.True);
            Assert.That(provider.Leases.Single(item => item.View.Name == "Page").View.Interactable, Is.True);
            Assert.That(pageHarness.Presenters.Single().CoveredCount, Is.Zero);
            Assert.That(overlayHarness.Presenters.Single().FocusCount, Is.Zero);
            Assert.That(manager.GetState(pageHandle), Is.EqualTo(ViewState.Open));
            Assert.That(manager.Back(), Is.True);
            Assert.That(manager.IsAlive(pageHandle), Is.False);
            Assert.That(manager.IsAlive(overlayHandle), Is.True);
            Assert.That(manager.Back(), Is.False);
        }

        [Test]
        public void ClosingFocusedPageSkipsNonFocusingOverlayWhenRestoringFocus()
        {
            var firstHarness = new RouteHarness();
            var secondHarness = new RouteHarness();
            var overlayHarness = new RouteHarness();
            var first = firstHarness.Create("First");
            var second = secondHarness.Create("Second");
            var overlay = overlayHarness.Create("Overlay", NonFocusingPolicy());
            manager.Open(first);
            manager.Open(overlay);
            var secondHandle = manager.Open(second);
            manager.Close(secondHandle);
            Assert.That(provider.Leases.Single(item => item.View.Name == "First").View.Interactable, Is.True);
            Assert.That(overlayHarness.Presenters.Single().FocusCount, Is.Zero);
        }

        [Test]
        public void SameViewModelCanBindIndependentViewsAndDetachSeparately()
        {
            var viewModel = new ReusableViewModel();
            var firstView = new TestView("FirstProjection");
            var secondView = new TestView("SecondProjection");
            var first = Projection.Create(firstView, viewModel);
            var second = Projection.Create(secondView, viewModel);

            first.Activate();
            second.Activate();

            Assert.That(first.ViewModel, Is.SameAs(viewModel));
            Assert.That(second.ViewModel, Is.SameAs(viewModel));
            Assert.That(firstView.InitializeCount, Is.EqualTo(1));
            Assert.That(secondView.InitializeCount, Is.EqualTo(1));
            Assert.That(firstView.SynchronizeCount, Is.EqualTo(1));
            Assert.That(secondView.SynchronizeCount, Is.EqualTo(1));
            Assert.That(ReusableBindingContext.ActiveBindings, Is.EqualTo(2));

            first.Dispose();

            Assert.That(ReusableBindingContext.ActiveBindings, Is.EqualTo(1));
            Assert.That(second.ViewModel, Is.SameAs(viewModel));

            second.Dispose();
            Assert.That(ReusableBindingContext.ActiveBindings, Is.Zero);
        }

        [Test]
        public void ViewModelFactorySupportsCompatibleProjectionWithDifferentViewName()
        {
            GeneratedBindingRegistry.Register<NamedProjectionViewModel>(
                (view, viewModel) => new NamedProjectionBindingContext(view, viewModel),
                () => new EmptyPresenter());
            var viewModel = new NamedProjectionViewModel();
            var projectedView = new TestView("CompatibleNestedView");
            var projection = Projection.Create(projectedView, viewModel);

            projection.Activate();

            Assert.That(projection.ViewModel, Is.SameAs(viewModel));
            Assert.That(projectedView.InitializeCount, Is.EqualTo(1));

            projection.Dispose();
        }

        [Test]
        public void TopLevelRouteCanBindExistingViewModel()
        {
            var route = new RouteHarness().Create("AssignedViewModel");
            var assigned = new TestViewModel();

            var handle = manager.OpenWithViewModel(route, assigned);

            Assert.That(manager.TryGetViewModel<TestViewModel>(handle, out var actual), Is.True);
            Assert.That(actual, Is.SameAs(assigned));
        }

        [Test]
        public void SameDataContractSupportsIndependentViewVariantsAndPolicies()
        {
            var harness = new RouteHarness();
            var full = harness.Create("StatusFull", new RoutePolicy(layer: Layer.Panel));
            var compact = full.CreateViewVariant(
                "StatusCompact",
                new RoutePolicy(layer: Layer.Popup, coverageMode: CoverageMode.KeepVisible));
            var shared = new TestViewModel();

            var fullHandle = manager.OpenWithViewModel(full, shared);
            var compactHandle = manager.OpenWithViewModel(compact, shared);

            Assert.That(full, Is.Not.EqualTo(compact));
            Assert.That(full.Settings.Layer, Is.EqualTo(Layer.Panel));
            Assert.That(compact.Settings.Layer, Is.EqualTo(Layer.Popup));
            Assert.That(manager.TryGetViewModel<TestViewModel>(fullHandle, out var fullViewModel), Is.True);
            Assert.That(manager.TryGetViewModel<TestViewModel>(compactHandle, out var compactViewModel), Is.True);
            Assert.That(fullViewModel, Is.SameAs(shared));
            Assert.That(compactViewModel, Is.SameAs(shared));
        }

        [Test]
        public void NonMultipleRouteRequiresExplicitRebindForDifferentViewModel()
        {
            var route = new RouteHarness().Create("RebindExisting");
            var first = new TestViewModel();
            var second = new TestViewModel();
            var handle = manager.OpenWithViewModel(route, first);

            Assert.Throws<InvalidOperationException>(() => manager.OpenWithViewModel(route, second));
            var reboundHandle = manager.OpenWithViewModel(route, second, options: OpenOptions.Rebind);

            Assert.That(reboundHandle, Is.EqualTo(handle));
            Assert.That(manager.TryGetViewModel<TestViewModel>(handle, out var actual), Is.True);
            Assert.That(actual, Is.SameAs(second));
            Assert.That(provider.CreateCount, Is.EqualTo(1));
        }

        [Test]
        public void DerivedViewModelFallsBackToBaseBindingFactory()
        {
            var viewModel = new DerivedReusableViewModel();
            var projection = Projection.Create(new TestView("DerivedProjection"), viewModel);

            projection.Activate();

            Assert.That(projection.ViewModel, Is.SameAs(viewModel));
            Assert.That(ReusableBindingContext.ActiveBindings, Is.EqualTo(1));

            projection.Dispose();
            Assert.That(ReusableBindingContext.ActiveBindings, Is.Zero);
        }

        [TearDown]
        public void TearDown()
        {
            manager.Shutdown();
        }

        [Test]
        public void CoverAndRevealDoNotRepeatOpenOrCloseAndHiddenViewBecomesInvisible()
        {
            var firstHarness = new RouteHarness();
            var secondHarness = new RouteHarness();
            var first = firstHarness.Create("First");
            var second = secondHarness.Create("Second", new RoutePolicy(coverageMode: CoverageMode.Hide));

            var firstHandle = manager.Open(first);
            var secondHandle = manager.Open(second);

            Assert.That(manager.GetState(firstHandle), Is.EqualTo(ViewState.Covered));
            Assert.That(provider.Leases[0].View.Visible, Is.False);
            Assert.That(firstHarness.Presenters[0].OpenCount, Is.EqualTo(1));
            Assert.That(firstHarness.Presenters[0].CoveredCount, Is.EqualTo(1));
            Assert.That(firstHarness.Presenters[0].CloseCount, Is.Zero);

            manager.Close(secondHandle);

            Assert.That(manager.GetState(firstHandle), Is.EqualTo(ViewState.Open));
            Assert.That(provider.Leases[0].View.Visible, Is.True);
            Assert.That(firstHarness.Presenters[0].RevealedCount, Is.EqualTo(1));
            Assert.That(firstHarness.Presenters[0].OpenCount, Is.EqualTo(1));
        }

        [Test]
        public void AllowMultipleSupportsExactCloseBringToFrontAndBack()
        {
            var harness = new RouteHarness();
            var route = harness.Create("Multi", new RoutePolicy(allowMultiple: true));
            var first = manager.Open(route);
            var second = manager.Open(route);

            Assert.That(first, Is.Not.EqualTo(second));
            Assert.That(provider.Leases[0].View.Order, Is.EqualTo(0));
            Assert.That(provider.Leases[1].View.Order, Is.EqualTo(1));
            Assert.That(manager.BringToFront(first), Is.True);
            Assert.That(provider.Leases[0].View.Order, Is.EqualTo(1));
            Assert.That(provider.Leases[1].View.Order, Is.EqualTo(0));

            Assert.That(manager.Close(first), Is.True);
            Assert.That(manager.IsAlive(first), Is.False);
            Assert.That(manager.IsAlive(second), Is.True);
            Assert.That(manager.Back(), Is.True);
            Assert.That(manager.IsAlive(second), Is.False);
        }

        [Test]
        public void KeepAliveReuseSkipsProviderAndInvalidatesOldHandlePermanently()
        {
            var harness = new RouteHarness();
            var route = harness.Create("Cached", new RoutePolicy(cacheMode: CacheMode.KeepAlive));
            var oldHandle = manager.Open(route);
            Assert.That(manager.TryGetViewModel<TestViewModel>(oldHandle, out var oldViewModel), Is.True);

            manager.Close(oldHandle);
            var newHandle = manager.Open(route);

            Assert.That(manager.GetState(oldHandle), Is.EqualTo(ViewState.Cached));
            Assert.That(manager.IsAlive(oldHandle), Is.False);
            Assert.That(newHandle, Is.Not.EqualTo(oldHandle));
            Assert.That(provider.CreateCount, Is.EqualTo(1));
            Assert.That(manager.TryGetViewModel<TestViewModel>(newHandle, out var newViewModel), Is.True);
            Assert.That(newViewModel, Is.SameAs(oldViewModel));
        }

        [Test]
        public void KeepAliveViewCanRebindToNewViewModel()
        {
            var route = new RouteHarness().Create(
                "CachedRebind",
                new RoutePolicy(cacheMode: CacheMode.KeepAlive));
            var first = new TestViewModel();
            var second = new TestViewModel();
            var oldHandle = manager.OpenWithViewModel(route, first);

            manager.Close(oldHandle);
            var newHandle = manager.OpenWithViewModel(route, second);

            Assert.That(newHandle, Is.Not.EqualTo(oldHandle));
            Assert.That(provider.CreateCount, Is.EqualTo(1));
            Assert.That(manager.TryGetViewModel<TestViewModel>(newHandle, out var actual), Is.True);
            Assert.That(actual, Is.SameAs(second));
        }

        [Test]
        public async System.Threading.Tasks.Task AsyncRouteCanBindExistingViewModel()
        {
            var route = new RouteHarness().Create("AssignedAsync");
            var assigned = new TestViewModel();

            var handle = await manager.OpenAsyncWithViewModel(route, assigned);

            Assert.That(manager.TryGetViewModel<TestViewModel>(handle, out var actual), Is.True);
            Assert.That(actual, Is.SameAs(assigned));
            await manager.CloseAsync(handle);
        }

        [Test]
        public void LruCapacityEvictsOldestCachedView()
        {
            var route = new RouteHarness().Create(
                "LRU",
                new RoutePolicy(cacheMode: CacheMode.KeepAlive, allowMultiple: true, cacheCapacity: 1));
            var first = manager.Open(route);
            var second = manager.Open(route);

            manager.Close(first);
            manager.Close(second);

            Assert.That(provider.Leases[0].Disposed, Is.True);
            Assert.That(provider.Leases[1].Disposed, Is.False);
            manager.Open(route);
            Assert.That(provider.CreateCount, Is.EqualTo(2));
        }

        [Test]
        public void ClosingTopLevelViewDestroysItExactlyOnceThroughLease()
        {
            var route = new RouteHarness().Create("SingleOwner");
            var handle = manager.Open(route);

            manager.Close(handle);

            Assert.That(((TestView)provider.Leases.Single().View).DestroyCount, Is.EqualTo(1));
            Assert.That(provider.Leases.Single().Disposed, Is.True);
        }

        [Test]
        public void TimedCacheExpiresAndDisposesLeaseOnTick()
        {
            var route = new RouteHarness().Create(
                "Timed",
                new RoutePolicy(cacheMode: CacheMode.Timed, cacheDuration: 2f));
            var handle = manager.Open(route);
            manager.Close(handle);

            manager.Tick(1.9f);
            Assert.That(provider.Leases[0].Disposed, Is.False);
            manager.Tick(0.1f);
            Assert.That(provider.Leases[0].Disposed, Is.True);
        }

        [Test]
        public void PreloadDoesNotCreateViewAndTransfersLeaseOnOpen()
        {
            var harness = new RouteHarness();
            var route = harness.Create("Preloaded");

            manager.PreloadAsync(route).AsTask().GetAwaiter().GetResult();
            Assert.That(provider.PreloadCount, Is.EqualTo(1));
            Assert.That(provider.CreateCount + provider.CreateAsyncCount, Is.Zero);
            Assert.That(harness.Presenters, Is.Empty);

            manager.Open(route);
            Assert.That(provider.CreateCount, Is.EqualTo(1));
            Assert.That(provider.LastCreatePreload, Is.Not.Null);
            Assert.That(harness.Presenters.Count, Is.EqualTo(1));
        }

        [Test]
        public void CancelledPreloadDisposesUncommittedLeaseAfterThreadSwitch()
        {
            var route = new RouteHarness().Create("CancelledPreload");
            executionContext.CancelOnSwitch = true;

            Assert.That(
                async () => await manager.PreloadAsync(route, CancellationToken.None).AsTask(),
                Throws.InstanceOf<OperationCanceledException>());

            Assert.That(provider.LastPreloadLease, Is.Not.Null);
            Assert.That(provider.LastPreloadLease.Disposed, Is.True);
            Assert.That(provider.LastPreloadLease.Transferred, Is.False);
        }

        [Test]
        public void ReplaceFailurePreservesExistingView()
        {
            var oldRoute = new RouteHarness().Create("Old");
            var failedRoute = new RouteHarness().Create("Failed");
            provider.ThrowOnCreate.Add("Failed");
            var oldHandle = manager.Open(oldRoute);

            Assert.Throws<InvalidOperationException>(() => manager.Open(failedRoute, options: OpenOptions.Replace));
            Assert.That(manager.GetState(oldHandle), Is.EqualTo(ViewState.Open));
            Assert.That(manager.IsAlive(oldHandle), Is.True);
        }

        [Test]
        public void BindingFailureRollsBackInReverseOrderWithoutListeners()
        {
            FailingBindingContext.Reset();
            var presenter = new TestPresenter();
            var route = GeneratedRouteFactory.Create<TestViewModel>(
                "BindingFailure",
                typeof(TestPresenter),
                () => new TestViewModel(),
                (view, viewModel) => new FailingBindingContext(view, viewModel),
                () => presenter,
                RoutePolicy.Default);

            Assert.Throws<InvalidOperationException>(() => manager.Open(route));
            Assert.That(FailingBindingContext.ActiveListeners, Is.Zero);
            Assert.That(provider.Leases.Single().Disposed, Is.True);
            Assert.That(presenter.DestroyCount, Is.EqualTo(1));
        }

        [Test]
        public void BindingFailureDoesNotReuseTransferredPreloadLease()
        {
            FailingBindingContext.Reset();
            var route = GeneratedRouteFactory.Create<TestViewModel>(
                "PreloadedBindingFailure",
                typeof(TestPresenter),
                () => new TestViewModel(),
                (view, viewModel) => new FailingBindingContext(view, viewModel),
                () => new TestPresenter(),
                RoutePolicy.Default);

            manager.PreloadAsync(route).AsTask().GetAwaiter().GetResult();
            var preload = provider.LastPreloadLease;
            Assert.Throws<InvalidOperationException>(() => manager.Open(route));
            Assert.That(preload.Transferred, Is.True);

            Assert.Throws<InvalidOperationException>(() => manager.Open(route));
            Assert.That(provider.LastCreatePreload, Is.Null);
            Assert.That(provider.Leases.Count, Is.EqualTo(2));
            Assert.That(provider.Leases.All(lease => lease.Disposed), Is.True);
        }

        [Test]
        public void SharedDependencyReleasesAfterLastParentCloses()
        {
            var dependency = new RouteHarness().Create("Dependency");
            var dependencySettings = new[]
            {
                new RouteDependency(DependencyTiming.RequiredBefore, () => dependency),
            };
            var firstParent = new RouteHarness().Create("ParentA", new RoutePolicy(dependencies: dependencySettings));
            var secondParent = new RouteHarness().Create("ParentB", new RoutePolicy(dependencies: dependencySettings));

            var first = manager.Open(firstParent);
            var dependencyHandle = inputGate.Acquired.Single(item => item.phase == OperationPhase.Open && item.handle != first).handle;
            var second = manager.Open(secondParent);

            Assert.That(provider.CreateCount, Is.EqualTo(3));
            manager.Close(first);
            Assert.That(manager.IsAlive(dependencyHandle), Is.True);
            manager.Close(second);
            Assert.That(manager.IsAlive(dependencyHandle), Is.False);
        }

        [Test]
        public void AttachedAfterDependencySkipsHistoryAndClosesWithParentOnBack()
        {
            var statusHarness = new RouteHarness();
            var shopHarness = new RouteHarness();
            var status = statusHarness.Create("Status");
            var dependencies = new[]
            {
                new RouteDependency(DependencyTiming.AttachedAfter, () => status),
            };
            var shop = shopHarness.Create("Shop", new RoutePolicy(dependencies: dependencies));

            var shopHandle = manager.Open(shop);
            var statusHandle = inputGate.Acquired
                .Single(item => item.phase == OperationPhase.Open && item.handle != shopHandle)
                .handle;

            Assert.That(manager.GetState(shopHandle), Is.EqualTo(ViewState.Open));
            Assert.That(shopHarness.Presenters.Single().FocusCount, Is.EqualTo(1));
            Assert.That(shopHarness.Presenters.Single().CoveredCount, Is.Zero);
            Assert.That(statusHarness.Presenters.Single().FocusCount, Is.Zero);
            Assert.That(provider.Leases.Single(item => item.View.Name == "Shop").View.Order, Is.EqualTo(0));
            Assert.That(provider.Leases.Single(item => item.View.Name == "Status").View.Order, Is.EqualTo(1));

            Assert.That(manager.Back(), Is.True);
            Assert.That(manager.IsAlive(shopHandle), Is.False);
            Assert.That(manager.IsAlive(statusHandle), Is.False);
            Assert.That(manager.Back(), Is.False);
        }

        [Test]
        public void RequiredBeforeDependencyDoesNotTakeFocusOrEnterBackHistory()
        {
            var statusHarness = new RouteHarness();
            var parentHarness = new RouteHarness();
            var status = statusHarness.Create("RequiredStatus");
            var dependencies = new[]
            {
                new RouteDependency(DependencyTiming.RequiredBefore, () => status),
            };
            var parent = parentHarness.Create("Parent", new RoutePolicy(dependencies: dependencies));

            var parentHandle = manager.Open(parent);
            var statusHandle = inputGate.Acquired
                .Single(item => item.phase == OperationPhase.Open && item.handle != parentHandle)
                .handle;

            Assert.That(statusHarness.Presenters.Single().FocusCount, Is.Zero);
            Assert.That(parentHarness.Presenters.Single().FocusCount, Is.EqualTo(1));
            Assert.That(provider.Leases.Single(item => item.View.Name == "RequiredStatus").View.Order, Is.EqualTo(0));
            Assert.That(provider.Leases.Single(item => item.View.Name == "Parent").View.Order, Is.EqualTo(1));

            Assert.That(manager.Back(), Is.True);
            Assert.That(manager.IsAlive(parentHandle), Is.False);
            Assert.That(manager.IsAlive(statusHandle), Is.False);
            Assert.That(manager.Back(), Is.False);
        }

        [Test]
        public void ExplicitlyOpenedDependencySurvivesParentClosure()
        {
            var statusHarness = new RouteHarness();
            var parentHarness = new RouteHarness();
            var status = statusHarness.Create("ExplicitStatus");
            var dependencies = new[]
            {
                new RouteDependency(DependencyTiming.AttachedAfter, () => status),
            };
            var parent = parentHarness.Create("ParentWithStatus", new RoutePolicy(dependencies: dependencies));

            var statusHandle = manager.Open(status);
            var parentHandle = manager.Open(parent);

            Assert.That(statusHarness.Presenters.Single().FocusCount, Is.EqualTo(1));
            Assert.That(parentHarness.Presenters.Single().FocusCount, Is.EqualTo(1));
            Assert.That(parentHarness.Presenters.Single().CoveredCount, Is.Zero);

            Assert.That(manager.Back(), Is.True);
            Assert.That(manager.IsAlive(parentHandle), Is.False);
            Assert.That(manager.IsAlive(statusHandle), Is.True);
            Assert.That(manager.GetState(statusHandle), Is.EqualTo(ViewState.Open));
            Assert.That(statusHarness.Presenters.Single().RevealedCount, Is.EqualTo(1));
        }

        [Test]
        public void LateTransitionCompletionCannotReviveHandleClosedDuringOpening()
        {
            var transitionProvider = new TestTransitionProvider();
            var route = new RouteHarness().Create(
                "Opening",
                new RoutePolicy(enterTransitionProvider: transitionProvider));
            var handle = manager.Open(route);

            Assert.That(manager.GetState(handle), Is.EqualTo(ViewState.Opening));
            Assert.That(manager.Close(handle), Is.True);
            Assert.That(manager.GetState(handle), Is.EqualTo(ViewState.Destroyed));
            transitionProvider.Transition.Complete();

            Assert.That(manager.GetState(handle), Is.EqualTo(ViewState.Destroyed));
            Assert.That(transitionProvider.Transition.StopCount, Is.EqualTo(1));
            Assert.That(inputGate.Released, Is.EqualTo(inputGate.Acquired.Count));
        }

        [Test]
        public async Task CloseAsyncCancellationPreservesKeepAliveAndTimedCache()
        {
            var route = GeneratedRouteFactory.Create<TestViewModel>(
                "CancellableKeepAlive",
                typeof(TestPresenter),
                () => new TestViewModel(),
                (view, vm) => new TestBindingContext(view, vm),
                () => new TestPresenter
                {
                    CloseAsyncAction = async ct => await Task.Delay(Timeout.Infinite, ct),
                },
                new RoutePolicy(cacheMode: CacheMode.KeepAlive));
            var handle = manager.Open(route);
            using var cts = new CancellationTokenSource();

            var closeTask = manager.CloseAsync(handle, cts.Token).AsTask();
            cts.Cancel();
            await closeTask;

            Assert.That(manager.GetState(handle), Is.EqualTo(ViewState.Cached));
            Assert.That(provider.Leases.Single().Disposed, Is.False);
        }

        [Test]
        public void DisableAsyncResumingOnBackgroundThreadStillRunsDisableOnMainThread()
        {
            var previousContext = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(null);
            try
            {
                var dispatcher = new SingleThreadPumpDispatcher();
                var localProvider = new TestViewProvider();
                var localNavigator = new Navigator(localProvider, dispatcher);
                localNavigator.Initialize();

                var onCloseThreadId = -1;
                var route = GeneratedRouteFactory.Create<TestViewModel>(
                    "BgClose",
                    typeof(TestPresenter),
                    () => new TestViewModel(),
                    (view, vm) => new TestBindingContext(view, vm),
                    () => new TestPresenter
                    {
                        CloseAsyncAction = async _ => await Task.Run(() => { }).ConfigureAwait(false),
                        CloseAction = () => onCloseThreadId = Environment.CurrentManagedThreadId,
                    },
                    RoutePolicy.Default);

                var handle = localNavigator.Open(route);
                var closeTask = localNavigator.CloseAsync(handle).AsTask();
                var deadline = Environment.TickCount + 5000;
                while (!closeTask.IsCompleted && Environment.TickCount < deadline)
                {
                    dispatcher.PumpPending();
                    Thread.Sleep(5);
                }
                dispatcher.PumpPending();
                Assert.That(closeTask.IsCompleted, Is.True, "CloseAsync did not complete within 5000ms.");
                closeTask.GetAwaiter().GetResult();

                Assert.That(onCloseThreadId, Is.EqualTo(dispatcher.MainThreadId));
                localNavigator.Shutdown();
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(previousContext);
            }
        }

        [Test]
        public void NonSingletonEnterTransitionIsStoppedOnCloseAndShutdown()
        {
            var transitionProvider = new PerCallTransitionProvider();
            var routeA = new RouteHarness().Create("FreshEnterA", new RoutePolicy(enterTransitionProvider: transitionProvider));
            var routeB = new RouteHarness().Create("FreshEnterB", new RoutePolicy(enterTransitionProvider: transitionProvider));

            var handleA = manager.Open(routeA);
            Assert.That(transitionProvider.Created[0].IsPlaying, Is.True);
            Assert.That(manager.Close(handleA), Is.True);
            Assert.That(transitionProvider.Created[0].StopCount, Is.EqualTo(1));
            transitionProvider.Created[0].Complete();

            manager.Open(routeB);
            Assert.That(transitionProvider.Created[1].IsPlaying, Is.True);
            manager.Shutdown();
            Assert.That(transitionProvider.Created[1].StopCount, Is.EqualTo(1));
            transitionProvider.Created[1].Complete();
        }

        [Test]
        public void SameAssetKeyWithDifferentPolicyFormsDistinctVariants()
        {
            var baseRoute = new RouteHarness().Create("SharedAsset", new RoutePolicy(layer: Layer.Panel));
            var popupVariant = baseRoute.CreateViewVariant("SharedAsset", new RoutePolicy(layer: Layer.Popup));
            var shared = new TestViewModel();

            var panelHandle = manager.OpenWithViewModel(baseRoute, shared);
            var popupHandle = manager.OpenWithViewModel(popupVariant, shared);

            Assert.That(baseRoute, Is.Not.EqualTo(popupVariant));
            Assert.That(panelHandle, Is.Not.EqualTo(popupHandle));
            Assert.That(provider.CreateCount, Is.EqualTo(2));
        }

        [Test]
        public void ReentrantCloseDuringOnFocusDoesNotAttachAfterDependencies()
        {
            var childHarness = new RouteHarness();
            var childRoute = childHarness.Create("OrphanedChild");
            var gateCountBefore = inputGate.Acquired.Count;
            var routeWithGateCapture = GeneratedRouteFactory.Create<TestViewModel>(
                "FocusClosingParent",
                typeof(TestPresenter),
                () => new TestViewModel(),
                (view, vm) => new TestBindingContext(view, vm),
                () => new TestPresenter
                {
                    FocusAction = () =>
                    {
                        var activeHandle = inputGate.Acquired[gateCountBefore].handle;
                        manager.Close(activeHandle);
                    },
                },
                new RoutePolicy(dependencies: new[]
                {
                    new RouteDependency(DependencyTiming.AttachedAfter, () => childRoute),
                }));

            var openedHandle = manager.Open(routeWithGateCapture);

            Assert.That(manager.IsAlive(openedHandle), Is.False);
            Assert.That(childHarness.Presenters, Is.Empty);
            Assert.That(provider.CreateCount, Is.EqualTo(1));
            Assert.That(provider.Leases.All(lease => lease.Disposed), Is.True);
        }

        sealed class PerCallTransitionProvider : ITransitionProvider
        {
            public List<ManualTransition> Created { get; } = new List<ManualTransition>();

            public ITransition Get(IView view)
            {
                var transition = new ManualTransition();
                Created.Add(transition);
                return transition;
            }
        }

        sealed class SingleThreadPumpDispatcher : IMainThreadDispatcher
        {
            readonly object gate = new object();
            readonly Queue<(Action<object> Callback, object State)> queue = new Queue<(Action<object>, object)>();

            public int MainThreadId { get; } = Environment.CurrentManagedThreadId;

            public bool IsMainThread => Environment.CurrentManagedThreadId == MainThreadId;

            public void AssertMainThread()
            {
                if (!IsMainThread)
                {
                    throw new InvalidOperationException($"Not on main thread: {Environment.CurrentManagedThreadId}");
                }
            }

            public ValueTask SwitchToMainThreadAsync(CancellationToken cancellationToken = default)
            {
                if (IsMainThread)
                {
                    return default;
                }

                var tcs = new TaskCompletionSource<bool>();
                lock (gate)
                {
                    queue.Enqueue((static state => ((TaskCompletionSource<bool>)state).TrySetResult(true), tcs));
                }
                return new ValueTask(tcs.Task);
            }

            public void PumpPending()
            {
                while (true)
                {
                    (Action<object> Callback, object State) item;
                    lock (gate)
                    {
                        if (queue.Count == 0)
                        {
                            return;
                        }
                        item = queue.Dequeue();
                    }
                    item.Callback(item.State);
                }
            }
        }
    }
}
