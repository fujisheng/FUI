using System;
using FUI.Binding;

namespace FUI.Rendering
{
    /// <summary>
    /// 描述将列表数据源中指定索引条目滚动到可见区域的一次请求。
    /// </summary>
    public readonly struct ItemScrollRequest : IEquatable<ItemScrollRequest>
    {
        public int Index { get; }
        public long Sequence { get; }

        public ItemScrollRequest(int index, long sequence)
        {
            Index = index;
            Sequence = sequence;
        }

        public bool Equals(ItemScrollRequest other)
        {
            return Index == other.Index && Sequence == other.Sequence;
        }

        public override bool Equals(object obj)
        {
            return obj is ItemScrollRequest other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                return (Index * 397) ^ Sequence.GetHashCode();
            }
        }

        public static bool operator ==(ItemScrollRequest left, ItemScrollRequest right) => left.Equals(right);

        public static bool operator !=(ItemScrollRequest left, ItemScrollRequest right) => !left.Equals(right);
    }

    /// <summary>
    /// 适用于列表与虚拟化列表的统一视图元素契约。
    /// </summary>
    public interface IListView : IElement
    {
        /// <summary>
        /// 数据
        /// </summary>
        BindableProperty<IReadOnlyObservableList<ObservableObject>> ItemsSource { get; }

        /// <summary>
        /// 请求定位到指定数据索引；不支持定位的列表可为 null，传 null 清除待处理请求。
        /// </summary>
        BindableProperty<ItemScrollRequest?> ScrollRequest { get; }

        /// <summary>
        /// 当有元素被添加时
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="index">被添加的元素的index</param>
        /// <param name="itemData">被添加的元素</param>
        void OnAdd(object sender, int? index, object itemData);

        /// <summary>
        /// 当有元素被移除时
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="index">被移除的元素index</param>
        /// <param name="item">被移除的元素</param>
        void OnRemove(object sender, int? index, object item);

        /// <summary>
        /// 当有元素被替换时
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="index">被替换的元素index</param>
        /// <param name="oldItem">被替换的元素</param>
        /// <param name="newItem">替换后的元素</param>
        void OnReplace(object sender, int? index, object oldItem, object newItem);

        /// <summary>
        /// 当整个列表被更新时
        /// </summary>
        void OnUpdate(object sender);
    }
}
