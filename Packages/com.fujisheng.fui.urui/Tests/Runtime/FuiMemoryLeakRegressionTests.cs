using System;
using System.Collections;
using System.Reflection;
using FUI.Binding;
using FUI.Infrastructure;
using FUI.Infrastructure.Binding;
using FUI.Navigation;
using FUI.Presentation;
using FUI.Rendering;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Template = global::URUI.Controls.Template;

namespace FUI.Rendering.URUI.Tests
{
    public sealed class FuiMemoryLeakRegressionTests
    {
        static readonly BindingFlags InstancePrivate = BindingFlags.Instance | BindingFlags.NonPublic;

        sealed class ItemModel : ObservableObject
        {
            public readonly BindableProperty<string> Label;
            public ItemModel(string label)
            {
                Label = new BindableProperty<string>(label);
            }
        }

        sealed class ItemContext : BindingContext<ItemModel>
        {
            public ItemContext(IView view, ItemModel model) : base(view, model) { }
        }

        [UnityTest]
        public IEnumerator ScrollListElementPositionedItemsDoesNotRetainDestroyedRows()
        {
            GeneratedBindingRegistry.Register<ItemModel>((view, model) => new ItemContext(view, model), () => new EmptyPresenter());
            var camera = new GameObject("ScrollList leak camera", typeof(Camera));
            camera.tag = "MainCamera";
            var root = new GameObject("ScrollList leak stage");
            ScrollListElement list = null;
            ViewScope page = null;
            try
            {
                var stage = root.AddComponent<Stage>();
                const string html =
                    "<!doctype html><html><head><style>" +
                    "body{margin:0;width:300px;height:300px;}" +
                    "#vp{width:200px;height:200px;overflow-y:auto;}" +
                    "#list{position:relative;width:200px;}" +
                    ".row{width:200px;height:24px;}" +
                    "</style></head><body>" +
                    "<div id='vp'><div id='list'><template id='tpl'><div class='row'></div></template></div></div>" +
                    "</body></html>";
                page = stage.OpenPage(html, "/scroll-list-leak.html", Layer.Panel);
                var vp = page.Root.Q("vp");
                var listEl = page.Root.Q("list");
                var tpl = page.Root.Q<Template>("tpl");
                list = new ScrollListElement(listEl, "list", tpl, scope => View.CreateForBinding("row", scope), vp);

                var items = new ObservableList<ObservableObject>();
                for (int i = 0; i < 12; i++)
                {
                    items.Add(new ItemModel("a-" + i));
                }
                list.ItemsSource.Value = items;
                for (int f = 0; f < 5; f++)
                {
                    yield return null;
                }

                var positionedField = typeof(ScrollListElement).GetField("positionedItems", InstancePrivate);
                Assert.That(positionedField, Is.Not.Null);
                var positioned = (IDictionary)positionedField.GetValue(list);
                Assert.That(positioned.Count, Is.GreaterThan(0));

                // Shrink list repeatedly to force row eviction and recycle-drain.
                for (int round = 0; round < 3; round++)
                {
                    items.Clear();
                    list.OnUpdate(items);
                    yield return null;
                    yield return null;
                    Assert.That(listEl.ChildCount, Is.Zero, "Clearing ItemsSource + OnUpdate must destroy realized rows.");
                    Assert.That(positioned.Count, Is.Zero,
                        "ScrollListElement.positionedItems must remove destroyed row Elements when rows are evicted/drained (round=" + round + ").");
                    for (int i = 0; i < 10; i++)
                    {
                        items.Add(new ItemModel("b-" + round + "-" + i));
                    }
                    list.OnUpdate(items);
                    yield return null;
                    yield return null;
                    Assert.That(listEl.ChildCount, Is.GreaterThan(0));
                    Assert.That(positioned.Count, Is.EqualTo(listEl.ChildCount));
                }
            }
            finally
            {
                list?.Dispose();
                page?.Destroy();
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(camera);
            }
        }

        [UnityTest]
        public IEnumerator ElementAdapterSpatialDetachesDocumentListenersAfterWriteCompletes()
        {
            var camera = new GameObject("Spatial detach camera", typeof(Camera));
            camera.tag = "MainCamera";
            var root = new GameObject("Spatial detach stage");
            ElementAdapter adapter = null;
            ViewScope page = null;
            try
            {
                var stage = root.AddComponent<Stage>();
                const string html =
                    "<!doctype html><html><head><style>" +
                    "body{margin:0;width:300px;height:300px;}" +
                    "#box{position:relative;width:200px;height:200px;}" +
                    "#child{width:40px;height:40px;}" +
                    "</style></head><body><div id='box'><div id='child'></div></div></body></html>";
                page = stage.OpenPage(html, "/spatial-detach.html", Layer.Panel);
                adapter = new ElementAdapter(page.Root.Q("child"), "child");

                var subscribedField = typeof(ElementAdapter).GetField("spatialSubscribed", InstancePrivate);
                var pendingProp = typeof(ElementAdapter).GetProperty("HasPendingSpatialWrite", InstancePrivate);
                var spatialWritesType = typeof(ElementAdapter).Assembly.GetType("FUI.Rendering.URUI.SpatialWrites", true);
                var writesForDoc = spatialWritesType.GetMethod("For", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { page.Root.Document });
                var activeWriters = (ICollection)spatialWritesType.GetField("active", InstancePrivate).GetValue(writesForDoc);
                var pendingWriters = (IDictionary)spatialWritesType.GetField("pending", InstancePrivate).GetValue(writesForDoc);
                Assert.That(subscribedField, Is.Not.Null);
                Assert.That(pendingProp, Is.Not.Null);

                adapter.LocalPositionValue.Value = new SpatialValue(24, -12, 0);
                Assert.That((bool)subscribedField.GetValue(adapter), Is.True, "Spatial write should register with SpatialWrites while pending.");
                Assert.That(activeWriters.Count, Is.EqualTo(1));

                for (int f = 0; f < 6 && (bool)pendingProp.GetValue(adapter); f++)
                {
                    yield return null;
                }
                Assert.That((bool)pendingProp.GetValue(adapter), Is.False);
                Assert.That((bool)subscribedField.GetValue(adapter), Is.False,
                    "ElementAdapter must unregister from SpatialWrites once the pending spatial write completes.");
                Assert.That(activeWriters.Count, Is.Zero, "SpatialWrites must not retain completed ElementAdapters.");
                Assert.That(pendingWriters.Count, Is.Zero, "SpatialWrites pending map must be empty after completion.");
            }
            finally
            {
                adapter?.Dispose();
                page?.Destroy();
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(camera);
            }
        }
    }
}
