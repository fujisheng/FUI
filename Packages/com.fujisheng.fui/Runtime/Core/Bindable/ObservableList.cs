using System;
using System.Collections;
using System.Collections.Generic;

namespace FUI.Binding
{
    /// <summary>公开只读列表访问和集合变更通知的组合契约。</summary>
    public interface IReadOnlyObservableList<out T> : IReadOnlyList<T>, INotifyCollectionChanged { }

    /// <summary>
    /// 提供 List 风格访问能力，并在内容增删、替换或重排时发布集合变更通知。
    /// </summary>
    /// <typeparam name="T">item类型</typeparam>
    public class ObservableList<T> : IReadOnlyObservableList<T>, IList<T>, IList
    {
        readonly List<T> items;
        int deferDepth;
        bool hasDeferredChanges;

        /// <summary>
        /// 延迟并合并作用域内的集合变更事件，退出最外层作用域后至多触发一次更新通知。
        /// </summary>
        public struct NotificationScope : IDisposable
        {
            ObservableList<T> owner;

            internal NotificationScope(ObservableList<T> owner)
            {
                this.owner = owner;
            }

            /// <inheritdoc />
            public void Dispose()
            {
                var current = owner;
                if (current == null)
                {
                    return;
                }

                owner = null;
                current.EndDefer();
            }
        }

        public ObservableList()
        {
            items = new List<T>();
        }

        public ObservableList(int capacity)
        {
            items = new List<T>(capacity);
        }

        public ObservableList(IEnumerable<T> collection)
        {
            items = new List<T>(collection);
        }

        public event CollectionAddHandler CollectionAdd;
        public event CollectionRemoveHandler CollectionRemove;
        public event CollectionReplaceHandler CollectionReplace;
        public event CollectionUpdateHandler CollectionUpdate;


        public T this[int index]
        {
            get { return items[index]; }
            set
            {
                var previous = items[index];
                items[index] = value;
                NotifyReplace(index, previous, value);
            }
        }
        public int Count { get { return items.Count; } }
        public int Capacity { get { return items.Capacity; } set { items.Capacity = value; } }

        public void Add(T item)
        {
            items.Add(item);
            NotifyAdd(items.Count - 1, item);
        }
        public void AddRange(IEnumerable<T> collection)
        {
            items.AddRange(collection);
            NotifyAdd(null, null);
        }
        public void Clear()
        {
            items.Clear();
            NotifyUpdate();
        }
        public bool Contains(T item) => items.Contains(item);
        public List<TOutput> ConvertAll<TOutput>(Converter<T, TOutput> converter)
        {
            return items.ConvertAll<TOutput>(converter);
        }
        public void CopyTo(T[] array, int arrayIndex) => items.CopyTo(array, arrayIndex);
        public void CopyTo(int index, T[] array, int arrayIndex, int count) => items.CopyTo(index, array, arrayIndex, count);
        public void CopyTo(T[] array) => items.CopyTo(array);
        public bool Exists(Predicate<T> match) => items.Exists(match);
        public T Find(Predicate<T> match) => items.Find(match);
        public List<T> FindAll(Predicate<T> match) => items.FindAll(match);
        public int FindIndex(Predicate<T> match) => items.FindIndex(match);
        public int FindIndex(int startIndex, Predicate<T> match) => items.FindIndex(startIndex, match);
        public int FindIndex(int startIndex, int count, Predicate<T> match) => items.FindIndex(startIndex, count, match);
        public T FindLast(Predicate<T> match) => items.FindLast(match);
        public int FindLastIndex(Predicate<T> match) => items.FindLastIndex(match);
        public int FindLastIndex(int startIndex, Predicate<T> match) => items.FindLastIndex(startIndex, match);
        public int FindLastIndex(int startIndex, int count, Predicate<T> match) => items.FindLastIndex(startIndex, count, match);
        public void ForEach(Action<T> action) => items.ForEach(action);
        public List<T>.Enumerator GetEnumerator() => items.GetEnumerator();
        public List<T> GetRange(int index, int count) => items.GetRange(index, count);
        public int IndexOf(T item, int index, int count) => items.IndexOf(item, index, count);
        public int IndexOf(T item, int index) => items.IndexOf(item, index);
        public int IndexOf(T item) => items.IndexOf(item);
        public void Insert(int index, T item)
        {
            items.Insert(index, item);
            NotifyAdd(index, item);
        }
        public void InsertRange(int index, IEnumerable<T> collection)
        {
            items.InsertRange(index, collection);
            NotifyAdd(null, null);
        }
        public int LastIndexOf(T item) => items.LastIndexOf(item);
        public int LastIndexOf(T item, int index) => items.LastIndexOf(item, index);
        public int LastIndexOf(T item, int index, int count) => items.LastIndexOf(item, index, count);
        public bool Remove(T item)
        {
            var index = items.IndexOf(item);
            if(index < 0)
            {
                return false;
            }

            items.RemoveAt(index);
            NotifyRemove(index, item);
            return true;
        }
        public int RemoveAll(Predicate<T> match)
        {
            var result = items.RemoveAll(match);
            NotifyRemove(null, null);
            return result;
        }
        public void RemoveAt(int index)
        {
            var removed = items[index];
            items.RemoveAt(index);
            NotifyRemove(index, removed);
        }
        public void RemoveRange(int index, int count)
        {
            items.RemoveRange(index, count);
            NotifyRemove(null, null);
        }
        public void Reverse(int index, int count)
        {
            items.Reverse(index, count);
            NotifyUpdate();
        }
        public void Reverse()
        {
            items.Reverse();
            NotifyUpdate();
        }
        public void Sort(int index, int count, IComparer<T> comparer)
        {
            items.Sort(index, count, comparer);
            NotifyUpdate();
        }
        public void Sort(Comparison<T> comparison)
        {
            items.Sort(comparison);
            NotifyUpdate();
        }
        public void Sort()
        {
            items.Sort();
            NotifyUpdate();
        }
        public void Sort(IComparer<T> comparer)
        {
            items.Sort(comparer);
            NotifyUpdate();
        }
        public T[] ToArray()
        {
            return items.ToArray();
        }
        public void TrimExcess()
        {
            items.TrimExcess();
        }
        public bool TrueForAll(Predicate<T> match)
        {
            return items.TrueForAll(match);
        }

        IEnumerator<T> IEnumerable<T>.GetEnumerator()
        {
            return items.GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return items.GetEnumerator();
        }

        public void CopyTo(Array array, int index)
        {
            ((ICollection)items).CopyTo(array, index);
        }

        public int Add(object value)
        {
            Add((T)value);
            return items.Count - 1;
        }

        public bool Contains(object value)
        {
            return ((IList)items).Contains(value);
        }

        public int IndexOf(object value)
        {
            return ((IList)items).IndexOf(value);
        }

        public void Insert(int index, object value)
        {
            Insert(index, (T)value);
        }

        public void Remove(object value)
        {
            if (value is T item)
            {
                Remove(item);
            }
        }

        bool ICollection<T>.IsReadOnly => false;

        public object SyncRoot => ((ICollection)items).SyncRoot;

        public bool IsSynchronized => ((ICollection)items).IsSynchronized;

        public bool IsReadOnly => ((IList)items).IsReadOnly;

        public bool IsFixedSize => ((IList)items).IsFixedSize;

        object IList.this[int index] { get => items[index]; set => this[index] = (T)value; }

        /// <summary>
        /// 推迟后续批量变更的通知广播，在最外层作用域释放时合并为一次 <see cref="CollectionUpdate"/>。
        /// </summary>
        public NotificationScope DeferNotifications()
        {
            deferDepth++;
            return new NotificationScope(this);
        }

        /// <summary>
        /// 使用指定集合内容替换当前全部条目，最多发布一次集合更新事件。
        /// </summary>
        public void ReplaceAll(IEnumerable<T> collection)
        {
            if (ReferenceEquals(collection, this))
            {
                return;
            }

            if (collection == null)
            {
                if (items.Count > 0)
                {
                    Clear();
                }
                return;
            }

            if (collection is ICollection<T> knownEmpty && knownEmpty.Count == 0 && items.Count == 0)
            {
                return;
            }

            using (DeferNotifications())
            {
                var previousCount = items.Count;
                if (collection is ICollection<T> knownCount && items.Capacity < knownCount.Count)
                {
                    items.Capacity = knownCount.Count;
                }

                items.Clear();
                items.AddRange(collection);
                if (previousCount != 0 || items.Count != 0)
                {
                    hasDeferredChanges = true;
                }
            }
        }

        /// <summary>
        /// 根据源数据列表原地复用已有条目并在长度变化时合并通知，减少对象重建与视图重排。
        /// </summary>
        public void SyncFrom<TSource>(
            IReadOnlyList<TSource> source,
            Func<TSource, T> create,
            Action<T, TSource> update,
            Action<T> onRemove = null)
        {
            if (create == null)
            {
                throw new ArgumentNullException(nameof(create));
            }

            var targetCount = source?.Count ?? 0;
            var currentCount = items.Count;
            var sharedCount = currentCount < targetCount ? currentCount : targetCount;

            if (targetCount == currentCount)
            {
                if (update != null)
                {
                    for (var i = 0; i < sharedCount; i++)
                    {
                        update(items[i], source[i]);
                    }
                }
                return;
            }

            using (DeferNotifications())
            {
                if (update != null)
                {
                    for (var i = 0; i < sharedCount; i++)
                    {
                        update(items[i], source[i]);
                    }
                }

                if (targetCount > currentCount)
                {
                    if (items.Capacity < targetCount)
                    {
                        items.Capacity = targetCount;
                    }

                    for (var i = currentCount; i < targetCount; i++)
                    {
                        var item = create(source[i]);
                        update?.Invoke(item, source[i]);
                        items.Add(item);
                    }
                }
                else
                {
                    if (onRemove != null)
                    {
                        for (var i = targetCount; i < currentCount; i++)
                        {
                            onRemove(items[i]);
                        }
                    }

                    items.RemoveRange(targetCount, currentCount - targetCount);
                }

                hasDeferredChanges = true;
            }
        }

        /// <summary>
        /// 根据源数据列表及下标原地复用已有条目并在长度变化时合并通知，减少对象重建与视图重排。
        /// </summary>
        public void SyncFrom<TSource>(
            IReadOnlyList<TSource> source,
            Func<TSource, int, T> create,
            Action<T, TSource, int> update,
            Action<T> onRemove = null)
        {
            if (create == null)
            {
                throw new ArgumentNullException(nameof(create));
            }

            var targetCount = source?.Count ?? 0;
            var currentCount = items.Count;
            var sharedCount = currentCount < targetCount ? currentCount : targetCount;

            if (targetCount == currentCount)
            {
                if (update != null)
                {
                    for (var i = 0; i < sharedCount; i++)
                    {
                        update(items[i], source[i], i);
                    }
                }
                return;
            }

            using (DeferNotifications())
            {
                if (update != null)
                {
                    for (var i = 0; i < sharedCount; i++)
                    {
                        update(items[i], source[i], i);
                    }
                }

                if (targetCount > currentCount)
                {
                    if (items.Capacity < targetCount)
                    {
                        items.Capacity = targetCount;
                    }

                    for (var i = currentCount; i < targetCount; i++)
                    {
                        var item = create(source[i], i);
                        update?.Invoke(item, source[i], i);
                        items.Add(item);
                    }
                }
                else
                {
                    if (onRemove != null)
                    {
                        for (var i = targetCount; i < currentCount; i++)
                        {
                            onRemove(items[i]);
                        }
                    }

                    items.RemoveRange(targetCount, currentCount - targetCount);
                }

                hasDeferredChanges = true;
            }
        }

        void EndDefer()
        {
            if (deferDepth <= 0)
            {
                return;
            }

            deferDepth--;
            if (deferDepth == 0 && hasDeferredChanges)
            {
                hasDeferredChanges = false;
                CollectionUpdate?.Invoke(this);
            }
        }

        void NotifyAdd(int? index, object item)
        {
            if (deferDepth > 0)
            {
                hasDeferredChanges = true;
                return;
            }

            CollectionAdd?.Invoke(this, index, item);
        }

        void NotifyRemove(int? index, object item)
        {
            if (deferDepth > 0)
            {
                hasDeferredChanges = true;
                return;
            }

            CollectionRemove?.Invoke(this, index, item);
        }

        void NotifyReplace(int index, object previous, object value)
        {
            if (deferDepth > 0)
            {
                hasDeferredChanges = true;
                return;
            }

            CollectionReplace?.Invoke(this, index, previous, value);
        }

        void NotifyUpdate()
        {
            if (deferDepth > 0)
            {
                hasDeferredChanges = true;
                return;
            }

            CollectionUpdate?.Invoke(this);
        }
    }
}
