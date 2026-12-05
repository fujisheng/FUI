using System;
using System.Collections.Generic;
using FUI.Binding;

namespace FUI.Rendering
{
    /// <summary>
    /// 指针屏幕位置与明确参考平面的本地位置；两者均以左下为原点、Y 轴向上。
    /// </summary>
    public readonly struct PointerContact : IEquatable<PointerContact>
    {
        public readonly int pointerId;
        public readonly PointerPosition screen;
        public readonly PointerPosition local;

        public PointerContact(int pointerId, PointerPosition screen, PointerPosition local)
        {
            this.pointerId = pointerId;
            this.screen = screen;
            this.local = local;
        }

        public bool Equals(PointerContact other) => pointerId == other.pointerId && screen.Equals(other.screen) && local.Equals(other.local);

        public override bool Equals(object other) => other is PointerContact value && Equals(value);

        public override int GetHashCode()
        {
            unchecked
            {
                return ((pointerId * 397) ^ screen.GetHashCode()) * 397 ^ local.GetHashCode();
            }
        }

        public static bool operator ==(PointerContact left, PointerContact right) => left.Equals(right);

        public static bool operator !=(PointerContact left, PointerContact right) => !left.Equals(right);
    }

    /// <summary>
    /// 原始三轴端点与颜色；布局和连线绘制由后端执行。
    /// </summary>
    public readonly struct LineSegment : IEquatable<LineSegment>
    {
        public readonly SpatialValue from;
        public readonly SpatialValue to;
        public readonly Rgba color;

        public LineSegment(SpatialValue from, SpatialValue to, Rgba color)
        {
            this.from = from;
            this.to = to;
            this.color = color;
        }

        public bool Equals(LineSegment other) => from.Equals(other.from) && to.Equals(other.to) && color.Equals(other.color);

        public override bool Equals(object other) => other is LineSegment value && Equals(value);

        public override int GetHashCode()
        {
            unchecked
            {
                return ((from.GetHashCode() * 397) ^ to.GetHashCode()) * 397 ^ color.GetHashCode();
            }
        }

        public static bool operator ==(LineSegment left, LineSegment right) => left.Equals(right);

        public static bool operator !=(LineSegment left, LineSegment right) => !left.Equals(right);
    }

    /// <summary>
    /// 单指针接触的按下、移动、释放及取消；释放与取消保持独立。
    /// </summary>
    public interface IPointerContactElement : IElement
    {
        Command<PointerContact> PointerPressed { get; }
        Command<PointerContact> PointerMoved { get; }
        Command<PointerContact> PointerReleased { get; }
        Command<PointerContact> PointerCancelled { get; }
    }

    /// <summary>
    /// 公开屏幕指针拖拽的开始、移动、正常结束与取消四个阶段。
    /// </summary>
    public interface IPointerDragElement : IElement
    {
        Command<PointerPosition> DragStarted { get; }
        Command<PointerPosition> DragMoved { get; }
        Command<PointerPosition> DragEnded { get; }
        Command<PointerPosition> DragCancelled { get; }
    }

    /// <summary>
    /// 接收中立端点与颜色列表的连线控件。
    /// </summary>
    public interface IConnectionLinesElement : IElement
    {
        BindableProperty<IReadOnlyList<LineSegment>> LineSegments { get; }
    }
}
