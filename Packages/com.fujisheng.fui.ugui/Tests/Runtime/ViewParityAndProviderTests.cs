using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FUI.Binding;
using FUI.Infrastructure;
using FUI.Infrastructure.Binding;
using FUI.Navigation;
using FUI.Presentation;
using FUI.Rendering;
using FUI.Rendering.UGUI.Elements;
using FUI.Resources;
using FUI.Transitions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace FUI.Rendering.UGUI.Tests
{
    public sealed class ViewParityAndProviderTests
    {
        readonly List<Object> createdObjects = new List<Object>();

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            for (var index = createdObjects.Count - 1; index >= 0; index--)
            {
                var target = createdObjects[index];
                if (target != null)
                {
                    Object.DestroyImmediate(target);
                }
            }

            createdObjects.Clear();
            yield return null;
        }

        T TrackObject<T>(T target) where T : Object
        {
            if (target != null)
            {
                createdObjects.Add(target);
            }

            return target;
        }

        [UnityTest]
        public IEnumerator ViewImplementsAllEightCapabilitiesAndSupportsLifecycleAndFocus()
        {
            var eventHost = TrackObject(new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule)));
            var eventSystem = eventHost.GetComponent<EventSystem>();
            EventSystem.current = eventSystem;

            var root = TrackObject(new GameObject("TestView", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster), typeof(CanvasGroup), typeof(View)));
            root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var view = root.GetComponent<View>();

            var buttonAObject = new GameObject("ButtonA", typeof(RectTransform), typeof(Image), typeof(Button));
            buttonAObject.transform.SetParent(root.transform, false);
            var buttonA = buttonAObject.GetComponent<Button>();

            var buttonBObject = new GameObject("ButtonB", typeof(RectTransform), typeof(Image), typeof(Button));
            buttonBObject.transform.SetParent(root.transform, false);
            var buttonB = buttonBObject.GetComponent<Button>();

            view.InitialFocusTarget = buttonA;

            Assert.That(view, Is.InstanceOf<IView>());
            Assert.That(view, Is.InstanceOf<IViewPreparation>());
            Assert.That(view, Is.InstanceOf<IViewUpdate>());
            Assert.That(view, Is.InstanceOf<IViewInputFocus>());
            Assert.That(view, Is.InstanceOf<IViewInputScope>());
            Assert.That(view, Is.InstanceOf<IViewContentLifecycle>());
            Assert.That(view, Is.InstanceOf<IExternalValueSynchronizationHost>());
            Assert.That(view, Is.InstanceOf<IViewTransitionSource>());

            var lifecycle = (IViewContentLifecycle)view;
            var availableCount = 0;
            var unavailableCount = 0;
            lifecycle.ContentAvailable += () => availableCount++;
            lifecycle.ContentUnavailable += () => unavailableCount++;

            Assert.That(lifecycle.IsContentAvailable, Is.False);
            ((IViewPreparation)view).PrepareForBinding();
            Assert.That(lifecycle.IsContentAvailable, Is.True);
            Assert.That(availableCount, Is.EqualTo(1));

            var syncSource = new CountingExternalValueSource();
            var syncHost = (IExternalValueSynchronizationHost)view;
            syncHost.SetExternalValueSources(new[] { syncSource });
            syncHost.ExternalValueSynchronizationEnabled = true;

            using (((IViewUpdate)view).BeginUpdate())
            {
                buttonA.image.SetAllDirty();
                Canvas.ForceUpdateCanvases();
                Canvas.ForceUpdateCanvases();
                Assert.That(syncSource.Count, Is.Zero, "BeginUpdate should coalesce external sync until scope disposal.");
            }

            Assert.That(syncSource.Count, Is.EqualTo(1), "EndUpdate should flush deferred external sync once.");

            var iView = (IView)view;
            ((IViewInputFocus)view).FocusInput();
            yield return null;
            Assert.That(eventSystem.currentSelectedGameObject, Is.EqualTo(buttonA.gameObject));

            eventSystem.SetSelectedGameObject(buttonB.gameObject);
            iView.Interactable = false;
            ((IViewInputFocus)view).FocusInput();
            yield return null;
            Assert.That(eventSystem.currentSelectedGameObject, Is.EqualTo(buttonB.gameObject));

            eventSystem.SetSelectedGameObject(buttonA.gameObject);
            iView.Visible = false;
            eventSystem.SetSelectedGameObject(null);
            iView.Visible = true;
            iView.Interactable = true;
            ((IViewInputFocus)view).FocusInput();
            yield return null;
            Assert.That(eventSystem.currentSelectedGameObject, Is.EqualTo(buttonA.gameObject));

            // 停用再启用，验证恢复之前记录的焦点。
            eventSystem.SetSelectedGameObject(buttonB.gameObject);
            iView.Visible = false;
            eventSystem.SetSelectedGameObject(buttonA.gameObject);
            iView.Visible = true;
            ((IViewInputFocus)view).FocusInput();
            yield return null;
            Assert.That(eventSystem.currentSelectedGameObject, Is.EqualTo(buttonB.gameObject));

            Object.DestroyImmediate(root);
            Assert.That(unavailableCount, Is.EqualTo(1));
            Assert.That(lifecycle.IsContentAvailable, Is.False);
        }

        [Test]
        public void AssetScopeLoaderTracksDirectLoadsAndLeavesScopeIntactOnRelease()
        {
            var fakeScope = new FakeAssetScope();
            var spriteA = TrackObject(CreateTestSprite("SpriteA"));
            var spriteB = TrackObject(CreateTestSprite("SpriteB"));
            var prefab = TrackObject(new GameObject("ItemPrefab"));
            prefab.SetActive(false);

            fakeScope.RegisterAsset("sprite_a", spriteA);
            fakeScope.RegisterAsset("sprite_b", spriteB);
            fakeScope.RegisterAsset("item", prefab);

            var loader = new AssetScopeLoader(fakeScope);
            var loadedSprite = loader.Load<Sprite>("sprite_a");
            Assert.That(loadedSprite, Is.SameAs(spriteA));
            Assert.That(fakeScope.ActiveLeaseCount, Is.EqualTo(1));

            var directLease = loader.LoadLease<Sprite>("sprite_b");
            Assert.That(directLease.Value, Is.SameAs(spriteB));
            Assert.That(fakeScope.ActiveLeaseCount, Is.EqualTo(2));

            var instance = loader.CreateGameObject("item");
            Assert.That(instance, Is.Not.Null);
            TrackObject(instance);
            Assert.That(fakeScope.ActiveLeaseCount, Is.EqualTo(3));

            loader.DestroyGameObject(instance);
            Assert.That(fakeScope.ActiveLeaseCount, Is.EqualTo(2));

            loader.Release();
            Assert.That(fakeScope.ActiveLeaseCount, Is.EqualTo(1), "Direct leases stay owned by caller until disposed.");
            Assert.That(fakeScope.Disposed, Is.False, "AssetScopeLoader.Release must not dispose external IAssetScope.");

            directLease.Dispose();
            Assert.That(fakeScope.ActiveLeaseCount, Is.Zero);
            Assert.That(fakeScope.Disposed, Is.False);
        }

        [UnityTest]
        public IEnumerator ViewProviderPreloadTransferRollbackAndNavigatorTransitionsWorkEndToEnd()
        {
            var prefab = TrackObject(new GameObject("HeroCardPage", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster), typeof(CanvasGroup), typeof(View)));
            prefab.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            prefab.SetActive(false);

            var imageObject = new GameObject("HeroIcon", typeof(RectTransform), typeof(Image), typeof(ImageElement));
            imageObject.transform.SetParent(prefab.transform, false);

            var heroSprite = TrackObject(CreateTestSprite("HeroSprite"));
            var createdScopes = new List<FakeAssetScope>();
            var activeEnterTransition = new FakeTransition();
            var activeExitTransition = new FakeTransition();
            var shouldFailConfigure = false;

            var provider = new ViewProvider(
                () =>
                {
                    var scope = new FakeAssetScope();
                    scope.RegisterAsset("HeroCardPage", prefab);
                    scope.RegisterAsset("hero_icon", heroSprite);
                    createdScopes.Add(scope);
                    return scope;
                },
                canHandle: candidate => candidate.AssetKey == "HeroCardPage",
                configureInstance: (candidate, go) =>
                {
                    if (shouldFailConfigure)
                    {
                        throw new InvalidOperationException("Simulated configure failure.");
                    }

                    var uguiView = go.GetComponent<View>();
                    uguiView.EnterTransition = activeEnterTransition;
                    uguiView.ExitTransition = activeExitTransition;
                },
                persistAcrossSceneLoads: false);

            var route = GeneratedRouteFactory.Create<ImageRouteViewModel>(
                "HeroCardPage",
                typeof(ImageRoutePresenter),
                () => new ImageRouteViewModel { IconKey = "hero_icon" },
                (view, vm) => new ImageRouteBindingContext(view, vm),
                () => new ImageRoutePresenter(),
                RoutePolicy.Default);

            Assert.That(provider.CanHandle(route.DescriptorForTest()), Is.True);

            var foreignPreload = new ForeignPreloadLease(route.DescriptorForTest());
            Assert.Throws<ArgumentException>(() => provider.Create(route.DescriptorForTest(), foreignPreload));

            var preloadTask = provider.PreloadAsync(route.DescriptorForTest(), CancellationToken.None).AsTask();
            Assert.That(preloadTask.IsCompleted, Is.True);
            var preloadLease = preloadTask.Result;
            Assert.That(createdScopes.Count, Is.EqualTo(1));
            var preloadedScope = createdScopes[0];
            Assert.That(preloadedScope.LoadCalls, Is.EqualTo(1));
            Assert.That(preloadedScope.InstantiateCalls, Is.Zero, "Preload must not instantiate any GameObject.");

            var otherRoute = route.CreateViewVariant("OtherPage", RoutePolicy.Default);
            Assert.Throws<InvalidOperationException>(() => provider.Create(otherRoute.DescriptorForTest(), preloadLease));

            // 模拟配置阶段失败回滚：预热租约及预热 Scope 应保持可用，且不得重查 Load。
            shouldFailConfigure = true;
            Assert.Throws<InvalidOperationException>(() => provider.Create(route.DescriptorForTest(), preloadLease));
            Assert.That(preloadedScope.Disposed, Is.False);
            Assert.That(preloadedScope.LoadCalls, Is.EqualTo(1));
            Assert.That(preloadedScope.InstantiateCalls, Is.Zero);
            shouldFailConfigure = false;

            // 通过 Navigator 真正消费预热，验证 IViewTransitionSource 回退与 SpriteSource 租约回收。
            var navigator = new Navigator(provider);
            navigator.Initialize();
            try
            {
                var preloadedRoute = route;
                yield return WaitForTask(navigator.PreloadAsync(preloadedRoute).AsTask());
                Assert.That(createdScopes.Count, Is.EqualTo(2));
                var navScope = createdScopes[1];
                Assert.That(navScope.InstantiateCalls, Is.Zero);

                var openTask = navigator.OpenAsync(preloadedRoute).AsTask();
                yield return WaitForTask(openTask);
                var handle = openTask.Result;

                Assert.That(navScope.LoadCalls, Is.EqualTo(2), "One prefab preload + one dynamic sprite load.");
                Assert.That(navScope.InstantiateCalls, Is.Zero, "Create with preload instantiates preloaded prefab directly.");
                Assert.That(activeEnterTransition.IsPlaying, Is.True, "Navigator should trigger IViewTransitionSource.EnterTransition.");

                var activeView = FindActiveTestView("HeroCardPage");
                Assert.That(activeView, Is.Not.Null);
                var imageElement = ((IView)activeView).GetElement<ImageElement>("HeroIcon");
                Assert.That(imageElement, Is.Not.Null);
                Assert.That(imageElement.SpriteSource.Value, Is.EqualTo("hero_icon"));
                Assert.That(imageElement.Sprite.Value, Is.SameAs(heroSprite));

                activeEnterTransition.Complete();
                yield return null;
                Assert.That(navigator.GetState(handle), Is.EqualTo(ViewState.Open));

                Assert.That(navigator.Close(handle), Is.True);
                Assert.That(activeExitTransition.IsPlaying, Is.True, "Navigator should trigger IViewTransitionSource.ExitTransition.");
                Assert.That(navigator.GetState(handle), Is.EqualTo(ViewState.Closing));

                activeExitTransition.Complete();
                yield return null;
                yield return null;

                Assert.That(navigator.GetState(handle), Is.EqualTo(ViewState.Destroyed));
                Assert.That(navScope.Disposed, Is.True);
                Assert.That(navScope.ActiveLeaseCount, Is.Zero);
            }
            finally
            {
                navigator.Shutdown();
                preloadLease.Dispose();
            }
        }

        [Test]
        public void NavigatorBuilderUseUguiMountsRoutedUguiProvider()
        {
            var prefab = TrackObject(new GameObject("BuilderUguiPage", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup), typeof(View)));
            prefab.SetActive(false);
            var scopes = new List<FakeAssetScope>();
            var navigator = new NavigatorBuilder()
                .UseUgui(
                    () =>
                    {
                        var scope = new FakeAssetScope();
                        scope.RegisterAsset("BuilderUguiPage", prefab);
                        scopes.Add(scope);
                        return scope;
                    },
                    canHandle: route => route.AssetKey == "BuilderUguiPage",
                    persistAcrossSceneLoads: false)
                .Build();

            try
            {
                var route = GeneratedRouteFactory.Create<ImageRouteViewModel>(
                    "BuilderUguiPage",
                    typeof(ImageRoutePresenter),
                    () => new ImageRouteViewModel(),
                    (view, vm) => new ImageRouteBindingContext(view, vm),
                    () => new ImageRoutePresenter(),
                    RoutePolicy.Default);

                var handle = navigator.Open(route);
                Assert.That(navigator.GetState(handle), Is.EqualTo(ViewState.Open));
                Assert.That(scopes.Count, Is.EqualTo(1));
                Assert.That(navigator.Close(handle), Is.True);
                Assert.That(navigator.GetState(handle), Is.EqualTo(ViewState.Destroyed));
                Assert.That(scopes[0].Disposed, Is.True);
            }
            finally
            {
                navigator.Shutdown();
            }
        }

        static View FindActiveTestView(string viewName)
        {
            var views = Object.FindObjectsByType<View>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (var index = 0; index < views.Length; index++)
            {
                var candidate = views[index];
                if (((IViewContentLifecycle)candidate).IsContentAvailable && ((IView)candidate).Name == viewName)
                {
                    return candidate;
                }
            }

            return null;
        }

        static IEnumerator WaitForTask(Task task)
        {
            while (!task.IsCompleted)
            {
                yield return null;
            }

            if (task.IsFaulted && task.Exception != null)
            {
                throw task.Exception.InnerException ?? task.Exception;
            }
        }

        static Sprite CreateTestSprite(string name)
        {
            var texture = new Texture2D(2, 2);
            texture.name = name + "_Tex";
            var sprite = Sprite.Create(texture, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f));
            sprite.name = name;
            return sprite;
        }

        sealed class CountingExternalValueSource : IExternalValueSource
        {
            public int Count { get; private set; }

            public void SynchronizeExternalValues()
            {
                Count++;
            }
        }

        sealed class ForeignPreloadLease : IPreloadLease
        {
            public ForeignPreloadLease(RouteDescriptor route)
            {
                Route = route;
            }

            public RouteDescriptor Route { get; }

            public void Dispose()
            {
            }
        }

        sealed class FakeTransition : ITransition
        {
            TaskCompletionSource<bool> completion;

            public bool IsPlaying => completion != null;

            public ValueTask PlayAsync(CancellationToken ct)
            {
                completion = new TaskCompletionSource<bool>();
                if (ct.CanBeCanceled)
                {
                    ct.Register(Stop);
                }

                return new ValueTask(completion.Task);
            }

            public void Stop()
            {
                var current = completion;
                completion = null;
                current?.TrySetCanceled();
            }

            public void Complete()
            {
                var current = completion;
                completion = null;
                current?.TrySetResult(true);
            }
        }

        sealed class FakeAssetScope : IAssetScope
        {
            sealed class FakeLease<T> : IAssetLease<T>
            {
                readonly FakeAssetScope owner;
                readonly Action<T> onDispose;
                T value;
                bool disposed;

                public FakeLease(FakeAssetScope owner, T value, Action<T> onDispose = null)
                {
                    this.owner = owner;
                    this.value = value;
                    this.onDispose = onDispose;
                }

                public T Value => disposed ? default : value;

                public void Dispose()
                {
                    if (disposed)
                    {
                        return;
                    }

                    disposed = true;
                    var current = value;
                    value = default;
                    onDispose?.Invoke(current);
                    owner.activeLeases.Remove(this);
                }
            }

            readonly Dictionary<string, Object> assets = new Dictionary<string, Object>();
            readonly List<IDisposable> activeLeases = new List<IDisposable>();

            public int LoadCalls { get; private set; }

            public int InstantiateCalls { get; private set; }

            public int ActiveLeaseCount => activeLeases.Count;

            public bool Disposed { get; private set; }

            public void RegisterAsset(string key, Object asset)
            {
                assets[key] = asset;
            }

            public IAssetLease<T> Load<T>(string key)
            {
                if (Disposed)
                {
                    throw new ObjectDisposedException(nameof(FakeAssetScope));
                }

                LoadCalls++;
                assets.TryGetValue(key, out var raw);
                var lease = new FakeLease<T>(this, (T)(object)raw);
                activeLeases.Add(lease);
                return lease;
            }

            public ValueTask<IAssetLease<T>> LoadAsync<T>(string key, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                return new ValueTask<IAssetLease<T>>(Load<T>(key));
            }

            public IAssetLease<T> Instantiate<T>(string key)
            {
                if (Disposed)
                {
                    throw new ObjectDisposedException(nameof(FakeAssetScope));
                }

                InstantiateCalls++;
                assets.TryGetValue(key, out var raw);
                var instance = Object.Instantiate((GameObject)raw);
                var lease = new FakeLease<T>(this, (T)(object)instance, target =>
                {
                    if (target is GameObject go && go != null)
                    {
                        Object.DestroyImmediate(go);
                    }
                });
                activeLeases.Add(lease);
                return lease;
            }

            public ValueTask<IAssetLease<T>> InstantiateAsync<T>(string key, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                return new ValueTask<IAssetLease<T>>(Instantiate<T>(key));
            }

            public void Dispose()
            {
                if (Disposed)
                {
                    return;
                }

                Disposed = true;
                var snapshot = activeLeases.ToArray();
                for (var index = snapshot.Length - 1; index >= 0; index--)
                {
                    snapshot[index].Dispose();
                }

                activeLeases.Clear();
            }
        }

        sealed class ImageRouteViewModel : ObservableObject
        {
            string iconKey;

            public string IconKey
            {
                get => iconKey;
                set
                {
                    if (iconKey == value)
                    {
                        return;
                    }

                    iconKey = value;
                    OnPropertyChanged(nameof(IconKey));
                }
            }
        }

        sealed class ImageRoutePresenter : Presenter<ImageRouteViewModel>
        {
        }

        sealed class ImageRouteBindingContext : BindingContext<ImageRouteViewModel>
        {
            IImageElement icon;

            public ImageRouteBindingContext(IView view, ImageRouteViewModel viewModel) : base(view, viewModel)
            {
            }

            protected override void OnBinding()
            {
                icon = View.GetElement<IImageElement>("HeroIcon");
                if (icon != null)
                {
                    icon.SpriteSource.Value = ViewModel.IconKey;
                }
            }

            protected override void OnUnbinding()
            {
                icon = null;
            }
        }
    }

    static class RouteTestExtensions
    {
        public static RouteDescriptor DescriptorForTest(this Route route)
        {
            return (RouteDescriptor)typeof(Route)
                .GetProperty("Descriptor", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .GetValue(route);
        }
    }
}
