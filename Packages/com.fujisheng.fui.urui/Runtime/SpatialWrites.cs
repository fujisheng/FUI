using System.Collections.Generic;
using System.Runtime.CompilerServices;
using URUI.Documents;
using Element = global::URUI.Elements.Element;

namespace FUI.Rendering.URUI
{
    /// <summary>
    /// 只登记尚未落实的空间写入，让子世界坐标等待受控祖先稳定。
    /// </summary>
    internal sealed class SpatialWrites
    {
        static readonly ConditionalWeakTable<Document, SpatialWrites> contexts = new ConditionalWeakTable<Document, SpatialWrites>();
        readonly Document document;
        readonly Dictionary<Element, HashSet<ElementAdapter>> pending = new Dictionary<Element, HashSet<ElementAdapter>>();
        readonly List<ElementAdapter> active = new List<ElementAdapter>();
        readonly Stack<HashSet<ElementAdapter>> reusable = new Stack<HashSet<ElementAdapter>>();
        readonly Stack<List<ElementAdapter>> dispatchScratch = new Stack<List<ElementAdapter>>();
        bool subscribed;

        SpatialWrites(Document document)
        {
            this.document = document;
        }
        internal static SpatialWrites For(Document document) => contexts.GetValue(document, value => new SpatialWrites(value));

        internal void Add(ElementAdapter owner)
        {
            if (!pending.TryGetValue(owner.Element, out var writers))
            {
                writers = reusable.Count == 0 ? new HashSet<ElementAdapter>() : reusable.Pop();
                pending.Add(owner.Element, writers);
            }
            if (writers.Add(owner))
            {
                active.Add(owner);
            }
            if (!subscribed)
            {
                document.LayoutUpdated += DispatchLayoutUpdated;
                document.Unloaded += Clear;
                subscribed = true;
            }
        }

        internal void Remove(ElementAdapter owner)
        {
            var removed = false;
            if (owner.Element != null && pending.TryGetValue(owner.Element, out var writers))
            {
                removed = writers.Remove(owner);
                if (writers.Count == 0)
                {
                    pending.Remove(owner.Element);
                    reusable.Push(writers);
                }
            }
            if (removed || active.Count > 0)
            {
                active.Remove(owner);
            }
        }

        internal bool HasPendingAncestor(Element element)
        {
            for (var parent = element.Parent; parent != null; parent = parent.Parent)
            {
                if (pending.ContainsKey(parent))
                {
                    return true;
                }
            }
            return false;
        }

        void DispatchLayoutUpdated(Document owner)
        {
            if (active.Count == 0)
            {
                return;
            }
            var snapshot = dispatchScratch.Count > 0 ? dispatchScratch.Pop() : new List<ElementAdapter>();
            snapshot.AddRange(active);
            try
            {
                for (var i = 0; i < snapshot.Count; i++)
                {
                    snapshot[i].ApplyPendingSpatial(owner);
                }
            }
            finally
            {
                snapshot.Clear();
                if (dispatchScratch.Count < 8)
                {
                    dispatchScratch.Push(snapshot);
                }
            }
        }

        void Clear(Document owner)
        {
            var snapshot = dispatchScratch.Count > 0 ? dispatchScratch.Pop() : new List<ElementAdapter>();
            snapshot.AddRange(active);
            pending.Clear();
            active.Clear();
            reusable.Clear();
            document.LayoutUpdated -= DispatchLayoutUpdated;
            document.Unloaded -= Clear;
            subscribed = false;
            try
            {
                for (var i = 0; i < snapshot.Count; i++)
                {
                    snapshot[i].CancelPendingSpatial(owner);
                }
            }
            finally
            {
                snapshot.Clear();
                dispatchScratch.Clear();
            }
        }
    }
}
