using FUI.Binding;
using FUI.Diagnostics;
using FUI.Infrastructure.Binding;
using FUI.Rendering;
using NUnit.Framework;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

namespace FUI.Tests
{
    public sealed class BindingPrimitivesTests
    {
        sealed class StubView : IView
        {
            public string Name => "Stub";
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

        sealed class AsyncCommandContext : BindingContext<Item>
        {
            public AsyncCommandContext(IView view, Item viewModel) : base(view, viewModel) { }
            public void Execute(Func<CancellationToken, ValueTask> command) => RunAsyncCommand(command);
            public CancellationTokenSource GetCommandCancellation() =>
                (CancellationTokenSource)typeof(BindingContext<Item>)
                    .GetField("commandCancellation", BindingFlags.Instance | BindingFlags.NonPublic)
                    ?.GetValue(this);
        }

        sealed class RecordingLogSink : ILogSink
        {
            public readonly List<Exception> Exceptions = new List<Exception>();
            public void Log(object message) { }
            public void LogWarning(object message) { }
            public void LogError(object message) { }
            public void LogException(Exception exception) => Exceptions.Add(exception);
        }
        sealed class Item : ObservableObject, IComparable<Item>
        {
            public int Value { get; }

            public Item(int value)
            {
                Value = value;
            }

            public int CompareTo(Item other)
            {
                return other == null ? 1 : Value.CompareTo(other.Value);
            }
        }

        sealed class ListProbe : IListView
        {
            public string Name => "Probe";
            public IElement Parent => null;
            public BindableProperty<bool> Visible { get; } = new BindableProperty<bool>(true);
            public BindableProperty<IReadOnlyObservableList<ObservableObject>> ItemsSource { get; }
                = new BindableProperty<IReadOnlyObservableList<ObservableObject>>();
            public BindableProperty<ItemScrollRequest?> ScrollRequest { get; } = new BindableProperty<ItemScrollRequest?>();
            public int AddCount { get; private set; }
            public int RemoveCount { get; private set; }
            public int ReplaceCount { get; private set; }
            public int UpdateCount { get; private set; }

            public void OnAdd(object sender, int? index, object itemData) => AddCount++;
            public void OnRemove(object sender, int? index, object item) => RemoveCount++;
            public void OnReplace(object sender, int? index, object oldItem, object newItem) => ReplaceCount++;
            public void OnUpdate(object sender) => UpdateCount++;
        }

        [Test]
        public void BindablePropertyNotifiesOnlyWhenValueChanges()
        {
            var changes = new List<(int OldValue, int NewValue)>();
            var property = new BindableProperty<int>(3, (oldValue, newValue) => changes.Add((oldValue, newValue)));

            property.Value = 3;
            property.Value = 7;
            property.SetValue(9);

            Assert.That(property.GetValue(), Is.EqualTo(9));
            Assert.That(changes, Is.EqualTo(new[] { (3, 7), (7, 9) }));
            Assert.That(property.ToString(), Is.EqualTo("Value:9"));
        }

        [Test]
        public void NormalizedPropertyNotifiesCanonicalValueOnceAcrossTypedAndObjectWriters()
        {
            var changes = new List<float>();
            var property = new BindableProperty<float>(0, (_, value) => changes.Add(value), value => (float)Math.Round(value));
            property.Value = 2.6f;
            ((IWriteOnlyBindableProperty<float>)property).SetValue((object)3.4f);
            ((IWriteOnlyBindableProperty<float>)property).SetValue((object)4.6f);
            Assert.That(changes, Is.EqualTo(new[] { 3f, 5f }));
            Assert.That(property.Value, Is.EqualTo(5f));
        }

        [Test]
        public void NormalizerFailureLeavesStoredValueAndNotificationsUnchanged()
        {
            var notifications = 0;
            var property = new BindableProperty<int>(2, (_, value) => notifications++, value =>
            {
                if (value < 0) throw new ArgumentOutOfRangeException(nameof(value));
                return value;
            });
            Assert.Throws<ArgumentOutOfRangeException>(() => property.Value = -1);
            Assert.That(property.Value, Is.EqualTo(2));
            Assert.That(notifications, Is.Zero);
        }

        [Test]
        public void BindablePropertyObjectSetterValidatesTypeAndSupportsNullReset()
        {
            var property = new BindableProperty<int>(5);
            var writer = (IWriteOnlyBindableProperty<int>)property;

            writer.SetValue((object)8);
            Assert.That(property.Value, Is.EqualTo(8));

            writer.SetValue((object)null);
            Assert.That(property.Value, Is.Zero);

            Assert.Throws<Exception>(() => writer.SetValue("invalid"));
        }

        [Test]
        public void DisposingBindablePropertyClearsValueAndListeners()
        {
            var notifications = 0;
            var property = new BindableProperty<string>("before", (oldValue, newValue) => notifications++);

            property.Dispose();
            property.Value = "after";

            Assert.That(property.Value, Is.EqualTo("after"));
            Assert.That(notifications, Is.Zero);
        }

        [Test]
        public void CommandRejectsDuplicateListenersAndSupportsRemovalDuringInvocation()
        {
            var command = new Command();
            var calls = new List<string>();
            Action removable = null;
            removable = () =>
            {
                calls.Add("removable");
                command.RemoveListener(removable);
            };
            Action persistent = () => calls.Add("persistent");

            command.AddListener(removable);
            command.AddListener(removable);
            command.AddListener(persistent);
            command.Invoke();
            command.Invoke();

            Assert.That(calls, Is.EqualTo(new[] { "removable", "persistent", "persistent" }));

            command.ClearListeners();
            command.Invoke();
            Assert.That(calls.Count, Is.EqualTo(3));
        }

        [Test]
        public void GenericCommandsForwardEveryArgument()
        {
            var total = 0;
            var one = new Command<int>();
            var two = new Command<int, int>();
            var three = new Command<int, int, int>();
            var four = new Command<int, int, int, int>();
            var five = new Command<int, int, int, int, int>();
            var six = new Command<int, int, int, int, int, int>();
            var seven = new Command<int, int, int, int, int, int, int>();
            one.AddListener(a => total += a);
            two.AddListener((a, b) => total += a + b);
            three.AddListener((a, b, c) => total += a + b + c);
            four.AddListener((a, b, c, d) => total += a + b + c + d);
            five.AddListener((a, b, c, d, e) => total += a + b + c + d + e);
            six.AddListener((a, b, c, d, e, f) => total += a + b + c + d + e + f);
            seven.AddListener((a, b, c, d, e, f, g) => total += a + b + c + d + e + f + g);

            one.Invoke(1);
            two.Invoke(1, 2);
            three.Invoke(1, 2, 3);
            four.Invoke(1, 2, 3, 4);
            five.Invoke(1, 2, 3, 4, 5);
            six.Invoke(1, 2, 3, 4, 5, 6);
            seven.Invoke(1, 2, 3, 4, 5, 6, 7);

            Assert.That(total, Is.EqualTo(84));
        }

        [Test]
        public void ObservableListReportsPreciseSingleItemMutations()
        {
            var list = new ObservableList<Item>();
            var events = new List<string>();
            list.CollectionAdd += (sender, index, item) => events.Add($"add:{index}:{((Item)item).Value}");
            list.CollectionRemove += (sender, index, item) => events.Add($"remove:{index}:{((Item)item).Value}");
            var first = new Item(1);
            var second = new Item(2);

            list.Add(first);
            list.Insert(0, second);
            Assert.That(list.Remove(new Item(99)), Is.False);
            Assert.That(list.Remove(first), Is.True);
            list.RemoveAt(0);

            Assert.That(events, Is.EqualTo(new[]
            {
                "add:0:1",
                "add:0:2",
                "remove:1:1",
                "remove:0:2",
            }));
            Assert.That(list, Is.Empty);
        }

        [Test]
        public void ObservableListReportsBatchAndOrderChanges()
        {
            var list = new ObservableList<Item>();
            var addCount = 0;
            var removeCount = 0;
            var updateCount = 0;
            list.CollectionAdd += (sender, index, item) => addCount++;
            list.CollectionRemove += (sender, index, item) => removeCount++;
            list.CollectionUpdate += sender => updateCount++;

            list.AddRange(new[] { new Item(3), new Item(1) });
            list.InsertRange(1, new[] { new Item(2) });
            list.Sort();
            list.Reverse();
            list.RemoveRange(0, 1);
            list.RemoveAll(item => item.Value == 1);
            list.Clear();

            Assert.That(addCount, Is.EqualTo(2));
            Assert.That(removeCount, Is.EqualTo(2));
            Assert.That(updateCount, Is.EqualTo(3));
            Assert.That(list, Is.Empty);
        }

        [Test]
        public void ObservableListNonGenericMutationsNotifyAndClearAfterStateChanges()
        {
            var list = new ObservableList<Item>();
            var untyped = (IList)list;
            var events = new List<string>();
            list.CollectionAdd += (sender, index, item) => events.Add($"add:{index}");
            list.CollectionReplace += (sender, index, oldItem, newItem) => events.Add($"replace:{index}");
            list.CollectionRemove += (sender, index, item) => events.Add($"remove:{index}");
            list.CollectionUpdate += sender => events.Add($"clear:{list.Count}");

            untyped.Add(new Item(1));
            untyped.Insert(0, new Item(2));
            untyped[1] = new Item(3);
            untyped.Remove(untyped[0]);
            list.ConvertAll(item => item.Value);
            untyped.Clear();

            Assert.That(events, Is.EqualTo(new[]
            {
                "add:0",
                "add:0",
                "replace:1",
                "remove:0",
                "clear:0",
            }));
        }

        [Test]
        public void ObservableListQueryOperationsMatchListSemantics()
        {
            var one = new Item(1);
            var two = new Item(2);
            var three = new Item(3);
            var list = new ObservableList<Item>(new[] { one, two, three, two });
            var copied = new Item[4];
            var visited = 0;

            list.CopyTo(copied);
            list.ForEach(item => visited += item.Value);

            Assert.That(list.Contains(two), Is.True);
            Assert.That(list.Exists(item => item.Value == 3), Is.True);
            Assert.That(list.Find(item => item.Value == 2), Is.SameAs(two));
            Assert.That(list.FindAll(item => item.Value == 2), Has.Count.EqualTo(2));
            Assert.That(list.FindIndex(item => item.Value == 2), Is.EqualTo(1));
            Assert.That(list.FindIndex(2, item => item.Value == 2), Is.EqualTo(3));
            Assert.That(list.FindIndex(1, 2, item => item.Value == 3), Is.EqualTo(2));
            Assert.That(list.FindLast(item => item.Value == 2), Is.SameAs(two));
            Assert.That(list.FindLastIndex(item => item.Value == 2), Is.EqualTo(3));
            Assert.That(list.GetRange(1, 2), Is.EqualTo(new[] { two, three }));
            Assert.That(list.IndexOf(two), Is.EqualTo(1));
            Assert.That(list.LastIndexOf(two), Is.EqualTo(3));
            Assert.That(list.TrueForAll(item => item.Value > 0), Is.True);
            Assert.That(list.ToArray(), Is.EqualTo(copied));
            Assert.That(visited, Is.EqualTo(8));
        }

        [Test]
        public void BindingListConnectsAndDisconnectsCollectionNotifications()
        {
            var probe = new ListProbe();
            var list = new ObservableList<Item>();

            BindingContextUtility.BindingList(probe, null, list);
            list.Add(new Item(1));
            list.RemoveAt(0);
            list.Clear();
            BindingContextUtility.UnbindingList(probe, list);
            list.Add(new Item(2));

            Assert.That(probe.AddCount, Is.EqualTo(1));
            Assert.That(probe.RemoveCount, Is.EqualTo(1));
            Assert.That(probe.UpdateCount, Is.EqualTo(1));
            Assert.That(probe.ReplaceCount, Is.Zero);
        }

        [Test]
        public void PrimitiveConvertersRoundTripSupportedValues()
        {
            Assert.That(new InvertBoolConverter().Convert(true), Is.False);
            Assert.That(new InvertBoolConverter().ConvertBack(false), Is.True);
            Assert.That(new IntToBoolConverter().Convert(2), Is.True);
            Assert.That(new IntToBoolConverter().ConvertBack(false), Is.Zero);
            Assert.That(new FloatToBoolConverter().Convert(0f), Is.False);
            Assert.That(new FloatToBoolConverter().ConvertBack(true), Is.EqualTo(1f));
            Assert.That(new DoubleToBoolConverter().Convert(0.5d), Is.True);
            Assert.That(new DoubleToBoolConverter().ConvertBack(false), Is.Zero);
            Assert.That(new StringToBoolConverter().Convert(string.Empty), Is.False);
            Assert.That(new StringToBoolConverter().ConvertBack(true), Is.EqualTo("true"));
            Assert.That(new IntToStringConverter().ConvertBack("12"), Is.EqualTo(12));
            Assert.That(new LongToStringConverter().ConvertBack("12"), Is.EqualTo(12L));
            Assert.That(new ShortToStringConverter().ConvertBack("12"), Is.EqualTo((short)12));
            Assert.That(new ByteToStringConverter().ConvertBack("12"), Is.EqualTo((byte)12));
            Assert.That(new FloatToStringConverter().ConvertBack("12"), Is.EqualTo(12f));
            Assert.That(new DoubleToStringConverter().ConvertBack("12"), Is.EqualTo(12d));
            Assert.That(new DecimalToStringConverter().ConvertBack("12"), Is.EqualTo(12m));
            Assert.That(new BoolToStringConverter().ConvertBack("true"), Is.True);
        }

        [Test]
        public void UntypedConverterValidatesRequestedTypes()
        {
            IValueConverter converter = new IntToStringConverter();

            Assert.That(converter.Convert(42, typeof(string)), Is.EqualTo("42"));
            Assert.That(converter.ConvertBack("42", typeof(int)), Is.EqualTo(42));
            Assert.Throws<Exception>(() => converter.Convert(42, typeof(int)));
            Assert.Throws<Exception>(() => converter.ConvertBack("42", typeof(string)));
            Assert.Throws<Exception>(() => new IntToStringConverter().ConvertBack("invalid"));
            Assert.Throws<Exception>(() => new ObjectToStringConverter().ConvertBack("value"));
        }

        [Test]
        public void CommandDispatchesInFifoOrderAndHandlesRemovalAndAdditionDuringInvoke()
        {
            var command = new Command<int>();
            var calls = new List<string>();
            Action<int> first = null;
            Action<int> second = null;
            Action<int> third = null;
            Action<int> late = value => calls.Add("late:" + value);

            first = value =>
            {
                calls.Add("first:" + value);
                command.RemoveListener(third);
            };
            second = value =>
            {
                calls.Add("second:" + value);
                command.RemoveListener(first);
                command.AddListener(late);
            };
            third = value => calls.Add("third:" + value);

            command.AddListener(first);
            command.AddListener(second);
            command.AddListener(third);
            command.Invoke(1);
            Assert.That(calls, Is.EqualTo(new[] { "first:1", "second:1" }));

            calls.Clear();
            command.Invoke(2);
            Assert.That(calls, Is.EqualTo(new[] { "second:2", "late:2" }));
        }

        [Test]
        public void GenericCommandInvokeAllocatesZeroBytesAfterWarmup()
        {
            var command = new Command<int>();
            var sum = 0;
            command.AddListener(value => sum += value);
            command.Invoke(1);

            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 64; i++)
            {
                command.Invoke(1);
            }
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.That(sum, Is.EqualTo(65));
            Assert.That(allocated, Is.Zero);
        }

        [Test]
        public void ObservableListSupportsPrimitiveAndStringElements()
        {
            var numbers = new ObservableList<int>();
            var added = 0;
            numbers.CollectionAdd += (_, _, item) => added = (int)item;
            numbers.Add(42);

            var labels = new ObservableList<string> { "alpha", "beta" };
            Assert.That(added, Is.EqualTo(42));
            Assert.That(labels, Is.EqualTo(new[] { "alpha", "beta" }));
        }

        [Test]
        public void ElementValueTypesImplementStructuralEqualityAndOperators()
        {
            Assert.That(new ScrollPoint(0.25f, 0.75f) == new ScrollPoint(0.25f, 0.75f), Is.True);
            Assert.That(new ScrollPoint(0.25f, 0.75f) != new ScrollPoint(0.5f, 0.75f), Is.True);
            Assert.That(new ItemScrollRequest(3, 9) == new ItemScrollRequest(3, 9), Is.True);
            Assert.That(new ItemScrollRequest(3, 9) != new ItemScrollRequest(3, 10), Is.True);
            Assert.That(new PointerContact(1, new PointerPosition(2, 3), new PointerPosition(4, 5))
                == new PointerContact(1, new PointerPosition(2, 3), new PointerPosition(4, 5)), Is.True);
            Assert.That(new LineSegment(SpatialValue.zero, SpatialValue.one, new Rgba(1, 0, 0, 1))
                == new LineSegment(SpatialValue.zero, SpatialValue.one, new Rgba(1, 0, 0, 1)), Is.True);
            Assert.That(new RotationValue(0, 0, 0, 1) == new RotationValue(0, 0, 0, 1), Is.True);
        }

        [Test]
        public void BindingContextDefersCancellationTokenCreationAndFastPathsSyncValueTask()
        {
            var context = new AsyncCommandContext(new StubView(), new Item(1));
            var bindingInterface = Array.Find(
                typeof(BindingContext<Item>).GetInterfaces(),
                item => item.FullName == "FUI.Infrastructure.Binding.IBindingContext");
            var interfaceMap = typeof(BindingContext<Item>).GetInterfaceMap(bindingInterface);
            var bindingMethod = Array.Find(interfaceMap.TargetMethods, method => method.Name.EndsWith(".Binding", StringComparison.Ordinal));
            var unbindingMethod = Array.Find(interfaceMap.TargetMethods, method => method.Name.EndsWith(".Unbinding", StringComparison.Ordinal));
            bindingMethod.Invoke(context, null);

            Assert.That(context.GetCommandCancellation(), Is.Null);

            var invocations = 0;
            Func<CancellationToken, ValueTask> syncCommand = _ =>
            {
                invocations++;
                return default;
            };
            context.Execute(syncCommand);
            Assert.That(context.GetCommandCancellation(), Is.Not.Null);

            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 32; i++)
            {
                context.Execute(syncCommand);
            }
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.That(invocations, Is.EqualTo(33));
            Assert.That(allocated, Is.Zero);

            var sink = new RecordingLogSink();
            var previousLoggerField = typeof(Log).GetField("logger", BindingFlags.Instance | BindingFlags.NonPublic);
            var previousLogger = (ILogSink)previousLoggerField?.GetValue(Log.Instance);
            Log.Instance.SetLogger(sink);
            try
            {
                context.Execute(_ => new ValueTask(Task.FromException(new InvalidOperationException("sync fault"))));
                Assert.That(sink.Exceptions, Has.Count.EqualTo(1));
                Assert.That(sink.Exceptions[0].Message, Is.EqualTo("sync fault"));
            }
            finally
            {
                Log.Instance.SetLogger(previousLogger);
                unbindingMethod.Invoke(context, null);
                Assert.That(context.GetCommandCancellation(), Is.Null);
            }
        }

        [Test]
        public void ObservableListDeferNotificationsCoalescesNestedScopesAndSkipsNoOp()
        {
            var list = new ObservableList<int>();
            var adds = 0;
            var removes = 0;
            var replaces = 0;
            var updates = 0;
            list.CollectionAdd += (_, _, _) => adds++;
            list.CollectionRemove += (_, _, _) => removes++;
            list.CollectionReplace += (_, _, _, _) => replaces++;
            list.CollectionUpdate += _ => updates++;

            // 无真实变更时不应触发任何更新事件。
            using (list.DeferNotifications())
            {
            }

            Assert.That(adds + removes + replaces + updates, Is.Zero);

            // 嵌套作用域 + 重复 Dispose 只能触发 1 次 CollectionUpdate。
            using (var outer = list.DeferNotifications())
            {
                list.Add(1);
                list.Add(2);
                using (list.DeferNotifications())
                {
                    list[0] = 10;
                    list.RemoveAt(1);
                    list.Add(20);
                }

                Assert.That(updates, Is.Zero);
                outer.Dispose();
                outer.Dispose();
                Assert.That(updates, Is.EqualTo(1));
            }

            Assert.That(adds, Is.Zero);
            Assert.That(removes, Is.Zero);
            Assert.That(replaces, Is.Zero);
            Assert.That(updates, Is.EqualTo(1));
            Assert.That(list, Is.EqualTo(new[] { 10, 20 }));
        }

        sealed class SyncRow
        {
            public int Value;

            public SyncRow(int value)
            {
                Value = value;
            }
        }

        [Test]
        public void ObservableListReplaceAllAndSyncFromReuseItemsAndCoalesceEvents()
        {
            var list = new ObservableList<SyncRow>();
            var addCount = 0;
            var removeCount = 0;
            var updateCount = 0;
            list.CollectionAdd += (_, _, _) => addCount++;
            list.CollectionRemove += (_, _, _) => removeCount++;
            list.CollectionUpdate += _ => updateCount++;

            // SyncFrom 扩容：逐项创建并仅触发 1 次 CollectionUpdate。
            var createdIndices = new List<int>();
            list.SyncFrom(
                new[] { 10, 20, 30 },
                (src, idx) =>
                {
                    createdIndices.Add(idx);
                    return new SyncRow(src);
                },
                (item, src, idx) => item.Value = src + idx);

            Assert.That(updateCount, Is.EqualTo(1));
            Assert.That(addCount, Is.Zero);
            Assert.That(createdIndices, Is.EqualTo(new[] { 0, 1, 2 }));
            Assert.That(list.ConvertAll(item => item.Value), Is.EqualTo(new[] { 10, 21, 32 }));

            var firstInstance = list[0];
            var secondInstance = list[1];
            var thirdInstance = list[2];

            // 等长 SyncFrom：原地刷新、0 次结构事件、0 次对象新建。
            createdIndices.Clear();
            list.SyncFrom(
                new[] { 100, 200, 300 },
                src =>
                {
                    createdIndices.Add(src);
                    return new SyncRow(src);
                },
                (item, src) => item.Value = src);

            Assert.That(createdIndices, Is.Empty);
            Assert.That(updateCount, Is.EqualTo(1));
            Assert.That(list[0], Is.SameAs(firstInstance));
            Assert.That(list[1], Is.SameAs(secondInstance));
            Assert.That(list[2], Is.SameAs(thirdInstance));
            Assert.That(list.ConvertAll(item => item.Value), Is.EqualTo(new[] { 100, 200, 300 }));

            // SyncFrom 缩容：原地复用保留条目，调用 onRemove，1 次 CollectionUpdate。
            var removed = new List<SyncRow>();
            list.SyncFrom(
                new[] { 5 },
                src => new SyncRow(src),
                (item, src) => item.Value = src,
                onRemove: item => removed.Add(item));

            Assert.That(removed, Is.EqualTo(new[] { secondInstance, thirdInstance }));
            Assert.That(updateCount, Is.EqualTo(2));
            Assert.That(removeCount, Is.Zero);
            Assert.That(list.Count, Is.EqualTo(1));
            Assert.That(list[0], Is.SameAs(firstInstance));
            Assert.That(list[0].Value, Is.EqualTo(5));

            // ReplaceAll 自身无操作、空清空及整表替换。
            list.ReplaceAll(list);
            Assert.That(updateCount, Is.EqualTo(2));
            list.ReplaceAll(new[] { new SyncRow(7), new SyncRow(8) });
            Assert.That(updateCount, Is.EqualTo(3));
            Assert.That(list.ConvertAll(item => item.Value), Is.EqualTo(new[] { 7, 8 }));
            list.SyncFrom<int>(null, src => new SyncRow(src), (item, src) => item.Value = src);
            Assert.That(list, Is.Empty);
            Assert.That(updateCount, Is.EqualTo(4));
            list.ReplaceAll(null);
            Assert.That(updateCount, Is.EqualTo(4));
        }
    }
}
