using System;
using System.Collections.Generic;
using FUI.Binding;
using FUI.Rendering.URUI;
using UnityEngine;
using UruiElement = global::URUI.Elements.Element;

namespace FUI.RedDot.URUI
{
    /// <summary>把一个强类型 Key 的已提交状态映射到 URUI 节点树的红点视觉。</summary>
    public class UruiRedDotElement : ElementAdapter, IRedDotElement
    {
        readonly UruiElement visualRoot;
        readonly UruiElement countLabel;
        readonly RedDotVisualMode mode;
        readonly int countLimit;
        readonly DisplayToggle visualToggle = new DisplayToggle();
        readonly DisplayToggle countToggle = new DisplayToggle();

        IDisposable subscription;
        IRedDotReader explicitReader;
        IRedDotReader reader;
        bool runtimeContextAttached;
        bool disposed;

        /// <summary>创建 URUI 红点视觉适配器，绑定到宿主节点及其子级视觉/计数节点。</summary>
        public UruiRedDotElement(
            UruiElement element,
            string name,
            UruiElement visualRoot,
            UruiElement countLabel = null,
            RedDotVisualMode mode = RedDotVisualMode.Auto,
            int countLimit = 99,
            IRedDotReader explicitReader = null) : base(element, name)
        {
            if (visualRoot == null)
            {
                throw new ArgumentNullException(nameof(visualRoot));
            }
            if (ReferenceEquals(visualRoot, element))
            {
                throw new ArgumentException($"UruiRedDotElement '{Name}' cannot use its own Element as visual root.", nameof(visualRoot));
            }
            if (!visualRoot.IsValid || !ReferenceEquals(visualRoot.Document, element.Document))
            {
                throw new ArgumentException("红点视觉根节点必须属于同一有效文档。", nameof(visualRoot));
            }
            if (countLabel != null && (!countLabel.IsValid || !ReferenceEquals(countLabel.Document, element.Document)))
            {
                throw new ArgumentException("红点数量节点必须属于同一有效文档。", nameof(countLabel));
            }
            if (countLimit < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(countLimit), "红点上限必须大于或等于 1。");
            }

            this.visualRoot = visualRoot;
            this.countLabel = countLabel;
            this.mode = mode;
            this.countLimit = countLimit;
            this.explicitReader = explicitReader;
            Key = new BindableProperty<RedDotKey>(default, OnKeyChanged);

            HideVisual();
            ResolveContext();
        }

        /// <summary>当前绑定节点；变化后会精确切换订阅。</summary>
        public BindableProperty<RedDotKey> Key { get; }

        /// <summary>指定显式局部只读端口，与全局默认上下文隔离。</summary>
        public void SetReader(IRedDotReader value)
        {
            if (disposed)
            {
                throw new ObjectDisposedException(nameof(UruiRedDotElement));
            }
            if (value == null)
            {
                throw new ArgumentNullException(nameof(value));
            }
            if (ReferenceEquals(explicitReader, value))
            {
                return;
            }
            explicitReader = value;
            ResolveContext();
        }

        /// <summary>清除显式局部只读端口，恢复跟随默认运行时上下文。</summary>
        public void ClearReader()
        {
            if (disposed)
            {
                throw new ObjectDisposedException(nameof(UruiRedDotElement));
            }
            if (explicitReader == null)
            {
                return;
            }
            explicitReader = null;
            ResolveContext();
        }

        void OnKeyChanged(RedDotKey oldKey, RedDotKey newKey)
        {
            if (disposed)
            {
                return;
            }
            Unsubscribe();
            HideVisual();
            TrySubscribe();
        }

        void ResolveContext()
        {
            if (disposed)
            {
                return;
            }
            DetachContext();
            Unsubscribe();
            // 切换上下文时先清空旧视觉，防止跨账号/跨作用域残留红点。
            HideVisual();

            if (explicitReader != null)
            {
                reader = explicitReader;
            }
            else
            {
                RedDotRuntime.ContextChanged += OnContextChanged;
                runtimeContextAttached = true;
                RedDotRuntime.TryGetReader(out reader);
            }
            TrySubscribe();
        }

        void OnContextChanged()
        {
            if (!disposed)
            {
                ResolveContext();
            }
        }

        void DetachContext()
        {
            if (!runtimeContextAttached)
            {
                return;
            }
            RedDotRuntime.ContextChanged -= OnContextChanged;
            runtimeContextAttached = false;
            reader = null;
        }

        void TrySubscribe()
        {
            if (disposed || subscription != null || reader == null || !Key.Value.IsValid)
            {
                return;
            }
            try
            {
                subscription = reader.Subscribe(Key.Value, ApplyState);
            }
            catch (KeyNotFoundException exception)
            {
                HideVisual();
                Debug.LogException(exception);
            }
        }

        void Unsubscribe()
        {
            subscription?.Dispose();
            subscription = null;
        }

        void HideVisual()
        {
            if (visualRoot != null && visualRoot.IsValid)
            {
                visualToggle.Apply(visualRoot, false);
            }
            if (countLabel != null && countLabel.IsValid)
            {
                countToggle.Apply(countLabel, false);
            }
        }

        /// <summary>应用已提交状态；子类可扩展动画或样式，但不得反向修改红点状态。</summary>
        protected virtual void ApplyState(RedDotState state)
        {
            if (disposed || visualRoot == null || !visualRoot.IsValid)
            {
                return;
            }
            visualToggle.Apply(visualRoot, state.IsVisible);
            if (!state.IsVisible || countLabel == null || !countLabel.IsValid)
            {
                if (countLabel != null && countLabel.IsValid)
                {
                    countToggle.Apply(countLabel, false);
                }
                return;
            }

            var showCount = mode == RedDotVisualMode.Count || (mode == RedDotVisualMode.Auto && state.Count > 1);
            countToggle.Apply(countLabel, showCount);
            if (!showCount)
            {
                return;
            }
            countLabel.Text = state.Count > countLimit ? countLimit + "+" : state.Count.ToString();
        }

        public override void Dispose()
        {
            if (disposed)
            {
                return;
            }
            disposed = true;
            DetachContext();
            explicitReader = null;
            reader = null;
            Unsubscribe();
            Key.Dispose();
            base.Dispose();
        }

        sealed class DisplayToggle
        {
            string previousDisplay;

            internal void Apply(UruiElement target, bool visible)
            {
                if (visible && target.HasAttribute("hidden"))
                {
                    target.RemoveAttribute("hidden");
                }
                var current = target.Style.Get("display");
                if (!visible)
                {
                    if (current != "none")
                    {
                        previousDisplay = current;
                    }
                    target.Style.Set("display", "none");
                }
                else if (current == "none")
                {
                    if (previousDisplay == null)
                    {
                        target.Style.Remove("display");
                    }
                    else
                    {
                        target.Style.Set("display", previousDisplay);
                    }
                }
            }
        }
    }
}
