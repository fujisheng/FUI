using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FUI.Binding;
using FUI.Infrastructure;
using FUI.Infrastructure.Binding;
using FUI.Navigation;
using FUI.Presentation;
using FUI.Rendering;
using FUI.Resources;
using NUnit.Framework;
using UnityEngine;
using global::URUI.Animation;
using global::URUI.Controls;
using global::URUI.Resources;

namespace FUI.Rendering.URUI.Tests
{
    public sealed class DropdownElementTests
    {
        GameObject cameraObject;
        GameObject stageObject;
        Stage stage;

        static string BuildSelectHtml(string inner = "")
        {
            return "<!doctype html><html><head><style>body{margin:0;}select{width:140px;height:32px;}</style></head><body>" +
                   "<select id='quality'>" + inner + "</select>" +
                   "</body></html>";
        }

        [SetUp]
        public void SetUp()
        {
            cameraObject = new GameObject("Dropdown Test Camera", typeof(Camera));
            cameraObject.tag = "MainCamera";
            stageObject = new GameObject("Dropdown Test Stage");
            stage = stageObject.AddComponent<Stage>();
            stage.Surface.Input.UseUnityInput = false;
            stage.Surface.Viewport = new Vector2Int(400, 300);
        }

        [TearDown]
        public void TearDown()
        {
            if (stageObject != null)
            {
                UnityEngine.Object.DestroyImmediate(stageObject);
            }
            if (cameraObject != null)
            {
                UnityEngine.Object.DestroyImmediate(cameraObject);
            }
        }

        [Test]
        public void SelectResolvesAsIDropdownElementSupportsSilentWritesAndClampsOutOfRange()
        {
            var scope = stage.OpenPage(BuildSelectHtml("<option value='a'>a</option><option value='b'>b</option>"), "tests/select_clamp.html", Layer.Panel);
            var view = View.CreateForBinding("SelectPage", scope);
            try
            {
                ((IView)view).Initialize();
                var dropdownElement = ((IView)view).GetElement<IDropdownElement>("quality");
                Assert.That(dropdownElement, Is.Not.Null);
                Assert.That(dropdownElement, Is.InstanceOf<DropdownElement>());
                Assert.That(dropdownElement, Is.InstanceOf<ISelectableElement>());

                var nativeDropdown = scope.Find("quality") as Dropdown;
                Assert.That(nativeDropdown, Is.Not.Null);

                var changedEvents = new List<int>();
                dropdownElement.ValueChanged.AddListener(changedEvents.Add);

                // null 项应被清洗为空串，并静默重置为合法索引，不触发 ValueChanged。
                dropdownElement.Options.Value = new[] { "Low", null, "High" };
                CollectionAssert.AreEqual(new[] { "Low", string.Empty, "High" }, nativeDropdown.Choices);
                Assert.That(dropdownElement.Value.Value, Is.EqualTo(0));
                Assert.That(nativeDropdown.SelectedIndex, Is.EqualTo(0));
                Assert.That(changedEvents, Is.Empty);

                // 程序化写入合法值及越界值必须静默并钳制，不得抛出 ArgumentOutOfRangeException。
                dropdownElement.Value.Value = 2;
                Assert.That(dropdownElement.Value.Value, Is.EqualTo(2));
                Assert.That(nativeDropdown.SelectedIndex, Is.EqualTo(2));
                Assert.That(changedEvents, Is.Empty);

                dropdownElement.Value.Value = 99;
                Assert.That(dropdownElement.Value.Value, Is.EqualTo(2));
                Assert.That(nativeDropdown.SelectedIndex, Is.EqualTo(2));
                Assert.That(changedEvents, Is.Empty);

                dropdownElement.Value.Value = -5;
                Assert.That(dropdownElement.Value.Value, Is.EqualTo(0));
                Assert.That(nativeDropdown.SelectedIndex, Is.EqualTo(0));
                Assert.That(changedEvents, Is.Empty);

                // 清空选项后保持 -1 安全态，写入任意索引也不得崩溃。
                dropdownElement.Options.Value = null;
                Assert.That(nativeDropdown.Choices, Is.Empty);
                Assert.That(dropdownElement.Value.Value, Is.EqualTo(-1));
                dropdownElement.Value.Value = 3;
                Assert.That(dropdownElement.Value.Value, Is.EqualTo(-1));
                Assert.That(changedEvents, Is.Empty);
            }
            finally
            {
                view.Destroy();
            }
        }

        [Test]
        public void UserSelectionUpdatesValueAndInvokesValueChangedOnceAfterEvent()
        {
            var scope = stage.OpenPage(BuildSelectHtml("<option value='Low'>Low</option><option value='Medium'>Medium</option><option value='High'>High</option>"), "tests/select_user.html", Layer.Panel);
            var view = View.CreateForBinding("SelectUserPage", scope);
            try
            {
                ((IView)view).Initialize();
                var dropdownElement = ((IView)view).GetElement<IDropdownElement>("quality");
                var nativeDropdown = scope.Find("quality") as Dropdown;
                Assert.That(nativeDropdown, Is.Not.Null);

                var changedEvents = new List<int>();
                dropdownElement.ValueChanged.AddListener(changedEvents.Add);

                scope.Document.SynchronizeLayout();
                Assert.That(nativeDropdown.Focus(), Is.True);
                stage.Surface.Input.SendKey(KeyCode.DownArrow, true);

                Assert.That(nativeDropdown.SelectedIndex, Is.EqualTo(1));
                Assert.That(dropdownElement.Value.Value, Is.EqualTo(1));
                CollectionAssert.AreEqual(new[] { 1 }, changedEvents);

                // 用户直接选择不同值同样应更新索引并触发一次命令。
                nativeDropdown.Value = "High";
                Assert.That(nativeDropdown.SelectedIndex, Is.EqualTo(2));
                Assert.That(dropdownElement.Value.Value, Is.EqualTo(2));
                CollectionAssert.AreEqual(new[] { 1, 2 }, changedEvents);
            }
            finally
            {
                view.Destroy();
            }
        }

        [Test]
        public void ViewProviderImplementsIRoutedViewProviderAndRoutesInsideCompositeViewProvider()
        {
            var definition = new ViewDefinition("QualityPage", "tests/quality.html");
            var catalog = new ViewCatalog(new[]
            {
                new KeyValuePair<Type, ViewDefinition>(typeof(QualityViewModel), definition)
            });
            var provider = new ViewProvider(stage, catalog, new NullViewAssets(), new FixedClock());

            var uruiRoute = GeneratedRouteFactory.Create<QualityViewModel>(
                "QualityPage",
                typeof(QualityPresenter),
                () => new QualityViewModel(),
                (view, vm) => new QualityBindingContext(view, vm),
                () => new QualityPresenter(),
                RoutePolicy.Default);

            var otherRoute = GeneratedRouteFactory.Create<OtherViewModel>(
                "OtherPage",
                typeof(OtherPresenter),
                () => new OtherViewModel(),
                (view, vm) => new OtherBindingContext(view, vm),
                () => new OtherPresenter(),
                RoutePolicy.Default);

            var uruiDescriptor = DescriptorOf(uruiRoute);
            var otherDescriptor = DescriptorOf(otherRoute);

            Assert.That(provider.CanHandle(null), Is.False);
            Assert.That(provider.CanHandle(uruiDescriptor), Is.True);
            Assert.That(provider.CanHandle(otherDescriptor), Is.False);

            var secondaryProvider = new StubRoutedProvider(r => r.AssetKey == "OtherPage", "Other");
            var composite = new CompositeViewProvider(new IRoutedViewProvider[] { provider, secondaryProvider });

            using var lease = composite.Create(otherDescriptor);
            Assert.That(secondaryProvider.CreateCount, Is.EqualTo(1));
            Assert.That(lease.View.Name, Is.EqualTo("Other"));

            var navigator = new NavigatorBuilder()
                .UseUrui(stage, catalog, new NullViewAssets(), new FixedClock())
                .AddProvider(secondaryProvider)
                .Build();
            try
            {
                var handle = navigator.Open(otherRoute);
                Assert.That(navigator.GetState(handle), Is.EqualTo(ViewState.Open));
                Assert.That(secondaryProvider.CreateCount, Is.EqualTo(2));
            }
            finally
            {
                navigator.Shutdown();
            }
        }

        static RouteDescriptor DescriptorOf(Route route)
        {
            return (RouteDescriptor)typeof(Route)
                .GetProperty("Descriptor", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .GetValue(route);
        }

        sealed class NullViewAssets : IViewAssets
        {
            public TextAsset LoadText(string uri) => null;
            public CompiledDocumentAsset LoadCompiled(string uri) => null;
            public IReadOnlyList<TextResource> LoadDependencies(string htmlUri) => Array.Empty<TextResource>();
            public ImageLease AcquireImage(string uri) => default;
            public IReadOnlyList<ImageAsset> LoadImageGroup(string key) => Array.Empty<ImageAsset>();
        }

        sealed class FixedClock : IUIClock
        {
            public double Now => 0;
            public float Delta => 0;
        }

        sealed class StubRoutedProvider : IRoutedViewProvider
        {
            readonly Func<RouteDescriptor, bool> predicate;
            readonly string viewName;
            public int CreateCount { get; private set; }

            public StubRoutedProvider(Func<RouteDescriptor, bool> predicate, string viewName)
            {
                this.predicate = predicate;
                this.viewName = viewName;
            }

            public bool CanHandle(RouteDescriptor route) => predicate(route);

            public IViewLease Create(RouteDescriptor route, IPreloadLease preload = null)
            {
                CreateCount++;
                return new StubViewLease(new StubView(viewName));
            }

            public ValueTask<IViewLease> CreateAsync(RouteDescriptor route, IPreloadLease preload, CancellationToken token)
                => new ValueTask<IViewLease>(Create(route, preload));

            public ValueTask<IPreloadLease> PreloadAsync(RouteDescriptor route, CancellationToken token)
                => new ValueTask<IPreloadLease>((IPreloadLease)null);
        }

        sealed class StubViewLease : IViewLease
        {
            public StubViewLease(IView view) => View = view;
            public IView View { get; }
            public IAssetScope Assets => null;
            public void Dispose() => View.Destroy();
        }

        sealed class StubView : IView
        {
            public StubView(string name) => Name = name;
            public string Name { get; }
            public int Layer { get; set; }
            public int Order { get; set; }
            public bool Visible { get; set; }
            public bool Interactable { get; set; }
            public IReadOnlyList<IElement> Elements { get; } = Array.Empty<IElement>();
            public T GetElement<T>(string path) where T : IElement => default;
            public IElement GetElement(string path, Type elementType) => null;
            public void Initialize() { }
            public void Destroy() { }
        }

        sealed class QualityViewModel : ObservableObject { }
        sealed class QualityPresenter : Presenter<QualityViewModel> { }
        sealed class QualityBindingContext : BindingContext<QualityViewModel>
        {
            public QualityBindingContext(IView view, QualityViewModel model) : base(view, model) { }
            protected override void OnSynchronize() { }
        }

        sealed class OtherViewModel : ObservableObject { }
        sealed class OtherPresenter : Presenter<OtherViewModel> { }
        sealed class OtherBindingContext : BindingContext<OtherViewModel>
        {
            public OtherBindingContext(IView view, OtherViewModel model) : base(view, model) { }
            protected override void OnSynchronize() { }
        }
    }
}
