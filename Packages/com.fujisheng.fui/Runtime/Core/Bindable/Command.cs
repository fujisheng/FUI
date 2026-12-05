using System;
using System.Collections.Generic;

namespace FUI.Binding
{
    /// <summary>
    /// 命令模板
    /// </summary>
    /// <typeparam name="T">命令签名类型</typeparam>
    public abstract class CommandTemplate<T> : IDisposable where T : Delegate
    {
        protected readonly List<T> invocationList;
        int dispatchDepth;
        bool hasNullSlots;

        protected CommandTemplate()
        {
            this.invocationList = new List<T>();
        }

        /// <summary>
        /// 添加一个回调
        /// </summary>
        /// <param name="invocation">回调</param>
        public void AddListener(T invocation)
        {
            if (invocation == null)
            {
                return;
            }

            var comparer = EqualityComparer<T>.Default;
            for (var i = 0; i < invocationList.Count; i++)
            {
                var current = invocationList[i];
                if (current != null && comparer.Equals(current, invocation))
                {
                    return;
                }
            }

            invocationList.Add(invocation);
        }

        /// <summary>
        /// 移除一个回调
        /// </summary>
        /// <param name="invocation">移除回调</param>
        public void RemoveListener(T invocation)
        {
            if (invocation == null)
            {
                return;
            }

            var comparer = EqualityComparer<T>.Default;
            for (var i = 0; i < invocationList.Count; i++)
            {
                var current = invocationList[i];
                if (current == null || !comparer.Equals(current, invocation))
                {
                    continue;
                }

                if (dispatchDepth > 0)
                {
                    invocationList[i] = null;
                    hasNullSlots = true;
                }
                else
                {
                    invocationList.RemoveAt(i);
                }
                return;
            }
        }

        /// <summary>
        /// 清空执行列表
        /// </summary>
        public void ClearListeners()
        {
            if (dispatchDepth > 0)
            {
                for (var i = 0; i < invocationList.Count; i++)
                {
                    invocationList[i] = null;
                }
                hasNullSlots = true;
                return;
            }

            invocationList.Clear();
        }

        /// <summary>
        /// 释放命令持有的全部监听器。
        /// </summary>
        public void Dispose()
        {
            ClearListeners();
        }

        protected int BeginDispatch()
        {
            dispatchDepth++;
            return invocationList.Count;
        }

        protected void EndDispatch()
        {
            dispatchDepth--;
            if (dispatchDepth == 0 && hasNullSlots)
            {
                CompactListeners();
            }
        }

        void CompactListeners()
        {
            var write = 0;
            for (var read = 0; read < invocationList.Count; read++)
            {
                var listener = invocationList[read];
                if (listener != null)
                {
                    invocationList[write++] = listener;
                }
            }

            if (write < invocationList.Count)
            {
                invocationList.RemoveRange(write, invocationList.Count - write);
            }
            hasNullSlots = false;
        }

        /// <summary>
        /// 安全执行  因为有可能在委托执行过程中修改集合
        /// </summary>
        /// <param name="action">要执行的内容</param>
        protected void SafeInvoke(Action<T> action)
        {
            if (action == null || invocationList.Count == 0)
            {
                return;
            }

            var count = BeginDispatch();
            try
            {
                for (var i = 0; i < count; i++)
                {
                    var listener = invocationList[i];
                    if (listener != null)
                    {
                        action.Invoke(listener);
                    }
                }
            }
            finally
            {
                EndDispatch();
            }
        }
    }

    /// <summary>表示不接收参数的可绑定命令。</summary>
    public class Command : CommandTemplate<Action>
    {
        public void Invoke()
        {
            if (invocationList.Count == 0)
            {
                return;
            }

            var count = BeginDispatch();
            try
            {
                for (var i = 0; i < count; i++)
                {
                    invocationList[i]?.Invoke();
                }
            }
            finally
            {
                EndDispatch();
            }
        }
    }

    /// <summary>表示接收一个参数的可绑定命令。</summary>
    public class Command<TArgs> : CommandTemplate<Action<TArgs>>
    {
        public void Invoke(TArgs args)
        {
            if (invocationList.Count == 0)
            {
                return;
            }

            var count = BeginDispatch();
            try
            {
                for (var i = 0; i < count; i++)
                {
                    invocationList[i]?.Invoke(args);
                }
            }
            finally
            {
                EndDispatch();
            }
        }
    }

    /// <summary>表示接收两个参数的可绑定命令。</summary>
    public class Command<TArgs1, TArgs2> : CommandTemplate<Action<TArgs1, TArgs2>>
    {
        public void Invoke(TArgs1 args1, TArgs2 args2)
        {
            if (invocationList.Count == 0)
            {
                return;
            }

            var count = BeginDispatch();
            try
            {
                for (var i = 0; i < count; i++)
                {
                    invocationList[i]?.Invoke(args1, args2);
                }
            }
            finally
            {
                EndDispatch();
            }
        }
    }

    /// <summary>表示接收三个参数的可绑定命令。</summary>
    public class Command<TArgs1, TArgs2, TArgs3> : CommandTemplate<Action<TArgs1, TArgs2, TArgs3>>
    {
        public void Invoke(TArgs1 args1, TArgs2 args2, TArgs3 args3)
        {
            if (invocationList.Count == 0)
            {
                return;
            }

            var count = BeginDispatch();
            try
            {
                for (var i = 0; i < count; i++)
                {
                    invocationList[i]?.Invoke(args1, args2, args3);
                }
            }
            finally
            {
                EndDispatch();
            }
        }
    }

    /// <summary>表示接收四个参数的可绑定命令。</summary>
    public class Command<TArgs1, TArgs2, TArgs3, TArgs4> : CommandTemplate<Action<TArgs1, TArgs2, TArgs3, TArgs4>>
    {
        public void Invoke(TArgs1 args1, TArgs2 args2, TArgs3 args3, TArgs4 args4)
        {
            if (invocationList.Count == 0)
            {
                return;
            }

            var count = BeginDispatch();
            try
            {
                for (var i = 0; i < count; i++)
                {
                    invocationList[i]?.Invoke(args1, args2, args3, args4);
                }
            }
            finally
            {
                EndDispatch();
            }
        }
    }

    /// <summary>表示接收五个参数的可绑定命令。</summary>
    public class Command<TArgs1, TArgs2, TArgs3, TArgs4, TArgs5> : CommandTemplate<Action<TArgs1, TArgs2, TArgs3, TArgs4, TArgs5>>
    {
        public void Invoke(TArgs1 args1, TArgs2 args2, TArgs3 args3, TArgs4 args4, TArgs5 args5)
        {
            if (invocationList.Count == 0)
            {
                return;
            }

            var count = BeginDispatch();
            try
            {
                for (var i = 0; i < count; i++)
                {
                    invocationList[i]?.Invoke(args1, args2, args3, args4, args5);
                }
            }
            finally
            {
                EndDispatch();
            }
        }
    }

    /// <summary>表示接收六个参数的可绑定命令。</summary>
    public class Command<TArgs1, TArgs2, TArgs3, TArgs4, TArgs5, TArgs6> : CommandTemplate<Action<TArgs1, TArgs2, TArgs3, TArgs4, TArgs5, TArgs6>>
    {
        public void Invoke(TArgs1 args1, TArgs2 args2, TArgs3 args3, TArgs4 args4, TArgs5 args5, TArgs6 args6)
        {
            if (invocationList.Count == 0)
            {
                return;
            }

            var count = BeginDispatch();
            try
            {
                for (var i = 0; i < count; i++)
                {
                    invocationList[i]?.Invoke(args1, args2, args3, args4, args5, args6);
                }
            }
            finally
            {
                EndDispatch();
            }
        }
    }

    /// <summary>表示接收七个参数的可绑定命令。</summary>
    public class Command<TArgs1, TArgs2, TArgs3, TArgs4, TArgs5, TArgs6, TArgs7> : CommandTemplate<Action<TArgs1, TArgs2, TArgs3, TArgs4, TArgs5, TArgs6, TArgs7>>
    {
        public void Invoke(TArgs1 args1, TArgs2 args2, TArgs3 args3, TArgs4 args4, TArgs5 args5, TArgs6 args6, TArgs7 args7)
        {
            if (invocationList.Count == 0)
            {
                return;
            }

            var count = BeginDispatch();
            try
            {
                for (var i = 0; i < count; i++)
                {
                    invocationList[i]?.Invoke(args1, args2, args3, args4, args5, args6, args7);
                }
            }
            finally
            {
                EndDispatch();
            }
        }
    }
}
