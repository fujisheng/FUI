using System.Collections.Generic;
using FUI.Binding;
using FUI.Rendering;

namespace FUI.Testing
{
    /// <summary>
    /// 接收后端滚动事件，不模拟布局与惯性算法；事件重复与属性同值去重分离。
    /// </summary>
    public sealed class HeadlessScrollViewElement : HeadlessElement, IScrollViewElement
    {
        public HeadlessScrollViewElement(string name) : base(name) { }
        public BindableProperty<ScrollPoint> NormalizedScroll { get; } = new BindableProperty<ScrollPoint>(new ScrollPoint(0, 1));
        public BindableProperty<bool> Horizontal { get; } = new BindableProperty<bool>(true);
        public BindableProperty<bool> Vertical { get; } = new BindableProperty<bool>(true);
        public Command<ScrollPoint> ScrollChanged { get; } = new Command<ScrollPoint>();

        public void InputScroll(ScrollPoint value)
        {
            if (!CanInput || !Visible.Value)
            {
                return;
            }
            NormalizedScroll.Value = value;
            ScrollChanged.Invoke(value);
        }

        protected override void OnDispose()
        {
            NormalizedScroll.Dispose();
            Horizontal.Dispose();
            Vertical.Dispose();
            ScrollChanged.Dispose();
        }
    }

    /// <summary>
    /// 单指针接触契约的纯托管测试替身。
    /// </summary>
    public sealed class HeadlessPointerContactElement : HeadlessElement, IPointerContactElement
    {
        public HeadlessPointerContactElement(string name) : base(name) { }
        public Command<PointerContact> PointerPressed { get; } = new Command<PointerContact>();
        public Command<PointerContact> PointerMoved { get; } = new Command<PointerContact>();
        public Command<PointerContact> PointerReleased { get; } = new Command<PointerContact>();
        public Command<PointerContact> PointerCancelled { get; } = new Command<PointerContact>();

        protected override void OnDispose()
        {
            PointerPressed.Dispose();
            PointerMoved.Dispose();
            PointerReleased.Dispose();
            PointerCancelled.Dispose();
        }
    }

    /// <summary>
    /// 指针拖拽契约的纯托管测试替身。
    /// </summary>
    public sealed class HeadlessPointerDragElement : HeadlessElement, IPointerDragElement
    {
        public HeadlessPointerDragElement(string name) : base(name) { }
        public Command<PointerPosition> DragStarted { get; } = new Command<PointerPosition>();
        public Command<PointerPosition> DragMoved { get; } = new Command<PointerPosition>();
        public Command<PointerPosition> DragEnded { get; } = new Command<PointerPosition>();
        public Command<PointerPosition> DragCancelled { get; } = new Command<PointerPosition>();

        protected override void OnDispose()
        {
            DragStarted.Dispose();
            DragMoved.Dispose();
            DragEnded.Dispose();
            DragCancelled.Dispose();
        }
    }

    /// <summary>
    /// 连线契约的纯托管测试替身。
    /// </summary>
    public sealed class HeadlessConnectionLinesElement : HeadlessElement, IConnectionLinesElement
    {
        public HeadlessConnectionLinesElement(string name) : base(name) { }
        public BindableProperty<IReadOnlyList<LineSegment>> LineSegments { get; } = new BindableProperty<IReadOnlyList<LineSegment>>();
        protected override void OnDispose() => LineSegments.Dispose();
    }
}
