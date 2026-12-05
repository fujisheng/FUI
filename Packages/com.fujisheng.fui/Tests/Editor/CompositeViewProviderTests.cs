using FUI.Navigation;
using FUI.Rendering;
using FUI.Resources;
using FUI.Transitions;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace FUI.Tests
{
    public sealed class CompositeViewProviderTests
    {
        sealed class TransitionTestView : IView, IViewTransitionSource
        {
            public string Name { get; }
            public int Layer { get; set; }
            public int Order { get; set; }
            public bool Visible { get; set; }
            public bool Interactable { get; set; }
            public IReadOnlyList<IElement> Elements => Array.Empty<IElement>();
            public ITransition EnterTransition { get; }
            public ITransition ExitTransition { get; }
            public bool Destroyed { get; private set; }

            public TransitionTestView(string name, ITransition enterTransition, ITransition exitTransition)
            {
                Name = name;
                EnterTransition = enterTransition;
                ExitTransition = exitTransition;
            }

            public T GetElement<T>(string path) where T : IElement => default;
            public IElement GetElement(string path, Type elementType) => null;
            public void Initialize() { }
            public void Destroy() => Destroyed = true;
        }

        sealed class TransitionViewLease : IViewLease
        {
            public IView View { get; }
            public IAssetScope Assets { get; } = new TestAssetScope();

            public TransitionViewLease(IView view)
            {
                View = view;
            }

            public void Dispose()
            {
                View.Destroy();
                Assets.Dispose();
            }
        }

        sealed class StubRoutedProvider : IRoutedViewProvider
        {
            readonly string prefix;
            readonly TestViewProvider inner = new TestViewProvider();
            readonly Func<RouteDescriptor, IViewLease> customCreate;

            public StubRoutedProvider(string prefix, Func<RouteDescriptor, IViewLease> customCreate = null)
            {
                this.prefix = prefix;
                this.customCreate = customCreate;
            }

            public TestViewProvider Inner => inner;
            public bool CanHandle(RouteDescriptor route) => route != null && route.AssetKey.StartsWith(prefix, StringComparison.Ordinal);

            public IViewLease Create(RouteDescriptor route, IPreloadLease preload = null)
            {
                if (customCreate == null)
                {
                    return inner.Create(route, preload);
                }
                var lease = customCreate(route);
                (preload as TestPreloadLease)?.Transfer();
                return lease;
            }

            public ValueTask<IViewLease> CreateAsync(RouteDescriptor route, IPreloadLease preload, CancellationToken token)
            {
                if (customCreate == null)
                {
                    return inner.CreateAsync(route, preload, token);
                }
                token.ThrowIfCancellationRequested();
                var lease = customCreate(route);
                (preload as TestPreloadLease)?.Transfer();
                return new ValueTask<IViewLease>(lease);
            }

            public ValueTask<IPreloadLease> PreloadAsync(RouteDescriptor route, CancellationToken token)
                => inner.PreloadAsync(route, token);
        }

        [Test]
        public void CompositeRoutesTwoProvidersSimultaneouslyInOneNavigator()
        {
            var uguiProvider = new StubRoutedProvider("UGUI/");
            var uruiProvider = new StubRoutedProvider("URUI/");
            var fallback = new TestViewProvider();
            var composite = new CompositeViewProvider(new IRoutedViewProvider[] { uguiProvider, uruiProvider }, fallback);

            var navigator = new Navigator(composite, new TestExecutionContext(), new TestInputGate());
            navigator.Initialize();

            var harness = new RouteHarness();
            var uguiRoute = harness.Create("UGUI/Home", new RoutePolicy(layer: Layer.Panel));
            var uruiRoute = harness.Create("URUI/Overlay", new RoutePolicy(layer: Layer.Overlay));
            var fallbackRoute = harness.Create("Fallback/Popup", new RoutePolicy(layer: Layer.Popup));

            var h1 = navigator.Open(uguiRoute);
            var h2 = navigator.OpenAsync(uruiRoute).AsTask().GetAwaiter().GetResult();
            var h3 = navigator.Open(fallbackRoute);

            Assert.That(uguiProvider.Inner.CreateCount, Is.EqualTo(1));
            Assert.That(uruiProvider.Inner.CreateAsyncCount, Is.EqualTo(1));
            Assert.That(fallback.CreateCount, Is.EqualTo(1));
            Assert.That(navigator.IsAlive(h1), Is.True);
            Assert.That(navigator.IsAlive(h2), Is.True);
            Assert.That(navigator.IsAlive(h3), Is.True);

            navigator.Shutdown();
            Assert.That(uguiProvider.Inner.Leases[0].Disposed, Is.True);
            Assert.That(uruiProvider.Inner.Leases[0].Disposed, Is.True);
            Assert.That(fallback.Leases[0].Disposed, Is.True);
        }

        [Test]
        public void CompositeTransfersAndCleansUpPreloadLeasesSafely()
        {
            var providerA = new StubRoutedProvider("A/");
            var providerB = new StubRoutedProvider("B/");
            var composite = new CompositeViewProvider()
                .Add(providerA)
                .Add(r => r.AssetKey.StartsWith("B/", StringComparison.Ordinal), providerB);

            var routeA = DescriptorOf(new RouteHarness().Create("A/Panel"));
            var routeB = DescriptorOf(new RouteHarness().Create("B/Panel"));

            var preloadA = composite.PreloadAsync(routeA, CancellationToken.None).AsTask().GetAwaiter().GetResult();
            var rawInnerPreload = providerA.Inner.LastPreloadLease;
            Assert.That(rawInnerPreload.Disposed, Is.False);

            // 跨路由与跨后端错配的预热租约必须被拒绝且不被误消耗。
            Assert.Throws<InvalidOperationException>(() => composite.Create(routeB, preloadA));
            Assert.That(rawInnerPreload.Disposed, Is.False);

            // 底层创建抛错后释放外层预热租约必须清理内层预热资源。
            providerA.Inner.ThrowOnCreate.Add("A/Panel");
            Assert.Throws<InvalidOperationException>(() => composite.Create(routeA, preloadA));
            preloadA.Dispose();
            Assert.That(rawInnerPreload.Disposed, Is.True);

            // 正常 CreateAsync 转移预热租约。
            providerA.Inner.ThrowOnCreate.Clear();
            var preloadA2 = composite.PreloadAsync(routeA, CancellationToken.None).AsTask().GetAwaiter().GetResult();
            var rawInnerPreload2 = providerA.Inner.LastPreloadLease;
            var viewLease = composite.CreateAsync(routeA, preloadA2, CancellationToken.None).AsTask().GetAwaiter().GetResult();
            Assert.That(rawInnerPreload2.Transferred, Is.True);
            viewLease.Dispose();
        }

        [Test]
        public void CompositeThrowsWhenNoProviderMatchesAndNoFallback()
        {
            var composite = new CompositeViewProvider();
            var route = DescriptorOf(new RouteHarness().Create("Missing/View"));
            Assert.Throws<InvalidOperationException>(() => composite.Create(route));
        }

        static RouteDescriptor DescriptorOf(Route route)
        {
            return (RouteDescriptor)typeof(Route)
                .GetProperty("Descriptor", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .GetValue(route);
        }

        [Test]
        public void NavigatorFallsBackToViewTransitionSourceWhenPolicyHasNoProvider()
        {
            var viewEnter = new ManualTransition();
            var viewExit = new ManualTransition();
            var viewEnter2 = new ManualTransition();
            var viewExit2 = new ManualTransition();
            var openAttempt = 0;
            TransitionTestView createdView = null;
            var provider = new StubRoutedProvider("ViewTransition/", route =>
            {
                openAttempt++;
                var enter = openAttempt == 1 ? viewEnter : viewEnter2;
                var exit = openAttempt == 1 ? viewExit : viewExit2;
                createdView = new TransitionTestView(route.AssetKey, enter, exit);
                return new TransitionViewLease(createdView);
            });

            var navigator = new Navigator(new CompositeViewProvider().Add(provider), new TestExecutionContext(), new TestInputGate());
            navigator.Initialize();

            var route = new RouteHarness().Create("ViewTransition/Dialog", new RoutePolicy(layer: Layer.Popup));
            var handle = navigator.Open(route);

            Assert.That(navigator.GetState(handle), Is.EqualTo(ViewState.Opening));
            Assert.That(viewEnter.PlayCount, Is.EqualTo(1));
            Assert.That(viewEnter.IsPlaying, Is.True);
            viewEnter.Complete();
            Assert.That(navigator.GetState(handle), Is.EqualTo(ViewState.Open));

            navigator.Close(handle);
            Assert.That(viewEnter.StopCount, Is.Zero);
            Assert.That(navigator.GetState(handle), Is.EqualTo(ViewState.Closing));
            Assert.That(viewExit.PlayCount, Is.EqualTo(1));
            Assert.That(viewExit.IsPlaying, Is.True);
            Assert.That(createdView.Destroyed, Is.False);
            viewExit.Complete();
            Assert.That(navigator.GetState(handle), Is.EqualTo(ViewState.Destroyed));
            Assert.That(createdView.Destroyed, Is.True);

            // 若在入场过渡尚未结束时关闭页面，应中止入场过渡并平滑进入退场。
            var handle2 = navigator.Open(route);
            Assert.That(viewEnter2.PlayCount, Is.EqualTo(1));
            Assert.That(viewEnter2.IsPlaying, Is.True);
            navigator.Close(handle2);
            Assert.That(viewEnter2.StopCount, Is.EqualTo(1));
            Assert.That(viewExit2.PlayCount, Is.EqualTo(1));
            viewExit2.Complete();
            Assert.That(navigator.GetState(handle2), Is.EqualTo(ViewState.Destroyed));
        }

        [Test]
        public void PolicyTransitionProviderOverridesViewTransitionSource()
        {
            var viewEnter = new ManualTransition();
            var viewExit = new ManualTransition();
            var policyEnter = new TestTransitionProvider();
            var policyExit = new TestTransitionProvider();
            var provider = new StubRoutedProvider("Override/", route =>
                new TransitionViewLease(new TransitionTestView(route.AssetKey, viewEnter, viewExit)));

            var navigator = new Navigator(new CompositeViewProvider().Add(provider), new TestExecutionContext(), new TestInputGate());
            navigator.Initialize();

            var route = new RouteHarness().Create("Override/Dialog", new RoutePolicy(
                layer: Layer.Popup,
                enterTransitionProvider: policyEnter,
                exitTransitionProvider: policyExit));
            var handle = navigator.Open(route);
            Assert.That(policyEnter.Transition.PlayCount, Is.EqualTo(1));
            Assert.That(viewEnter.PlayCount, Is.Zero);
            policyEnter.Transition.Complete();

            navigator.Close(handle);
            Assert.That(policyExit.Transition.PlayCount, Is.EqualTo(1));
            Assert.That(viewExit.PlayCount, Is.Zero);
            policyExit.Transition.Complete();
            Assert.That(navigator.GetState(handle), Is.EqualTo(ViewState.Destroyed));
        }

        [Test]
        public void NavigatorBuilderComposesProvidersFallbackDispatcherInputGateAndValidatesEmpty()
        {
            Assert.Throws<InvalidOperationException>(() => new NavigatorBuilder().BuildProvider());

            var fallback = new TestViewProvider();
            var directFallback = new NavigatorBuilder()
                .UseFallbackProvider(fallback)
                .BuildProvider();
            Assert.That(directFallback, Is.SameAs(fallback));

            var providerA = new StubRoutedProvider("A/");
            var providerB = new TestViewProvider();
            var dispatcher = new TestExecutionContext();
            var gate = new TestInputGate();

            var navigator = new NavigatorBuilder()
                .AddProvider(providerA)
                .AddProvider(r => r.AssetKey.StartsWith("B/", StringComparison.Ordinal), providerB)
                .UseFallbackProvider(fallback)
                .UseMainThreadDispatcher(dispatcher)
                .UseInputGate(gate)
                .Build(initialize: true);

            try
            {
                var routes = new RouteHarness();
                var initialAssertCount = dispatcher.AssertCount;
                var hA = navigator.Open(routes.Create("A/View"));
                var hB = navigator.Open(routes.Create("B/View"));
                var hF = navigator.Open(routes.Create("C/Fallback"));

                Assert.That(providerA.Inner.CreateCount, Is.EqualTo(1));
                Assert.That(providerB.CreateCount, Is.EqualTo(1));
                Assert.That(fallback.CreateCount, Is.EqualTo(1));
                Assert.That(initialAssertCount, Is.EqualTo(1));
                Assert.That(dispatcher.AssertCount, Is.GreaterThan(initialAssertCount));
                Assert.That(gate.Acquired.Count, Is.EqualTo(3));
                Assert.That(navigator.IsAlive(hA) && navigator.IsAlive(hB) && navigator.IsAlive(hF), Is.True);
            }
            finally
            {
                navigator.Shutdown();
            }
        }
    }
}
