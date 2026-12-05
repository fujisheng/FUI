using System;
using FUI.Binding;

namespace FUI.Rendering
{
    /// <summary>
    /// 不依赖渲染后端的颜色通道；不执行颜色空间转换。
    /// </summary>
    public readonly struct Rgba : IEquatable<Rgba>
    {
        public readonly float r;
        public readonly float g;
        public readonly float b;
        public readonly float a;

        public Rgba(float r, float g, float b, float a)
        {
            this.r = r;
            this.g = g;
            this.b = b;
            this.a = a;
        }

        public bool Equals(Rgba other) => r.Equals(other.r) && g.Equals(other.g) && b.Equals(other.b) && a.Equals(other.a);

        public override bool Equals(object other) => other is Rgba value && Equals(value);

        public override int GetHashCode()
        {
            unchecked
            {
                return (((r.GetHashCode() * 397) ^ g.GetHashCode()) * 397 ^ b.GetHashCode()) * 397 ^ a.GetHashCode();
            }
        }

        public static bool operator ==(Rgba left, Rgba right) => left.Equals(right);

        public static bool operator !=(Rgba left, Rgba right) => !left.Equals(right);
    }

    /// <summary>
    /// 归一化滚动或二维位置值；不包含屏幕或坐标转换。
    /// </summary>
    public readonly struct ScrollPoint : IEquatable<ScrollPoint>
    {
        public readonly float x;
        public readonly float y;

        public ScrollPoint(float x, float y)
        {
            this.x = x;
            this.y = y;
        }

        public bool Equals(ScrollPoint other) => x.Equals(other.x) && y.Equals(other.y);

        public override bool Equals(object other) => other is ScrollPoint point && Equals(point);

        public override int GetHashCode()
        {
            unchecked
            {
                return (x.GetHashCode() * 397) ^ y.GetHashCode();
            }
        }

        public static bool operator ==(ScrollPoint left, ScrollPoint right) => left.Equals(right);

        public static bool operator !=(ScrollPoint left, ScrollPoint right) => !left.Equals(right);
    }

    /// <summary>
    /// 图片控件契约，整合着色、图片资源键、材质键与填充参数；资源实例归后端所有。
    /// </summary>
    public interface IImageElement : IGraphicElement
    {
        BindableProperty<string> SpriteSource { get; }
        BindableProperty<string> MaterialSource { get; }
        BindableProperty<float> FillAmount { get; }
        BindableProperty<bool> PreserveAspect { get; }
        BindableProperty<bool> FillCenter { get; }
        BindableProperty<int> FillOrigin { get; }
        BindableProperty<bool> FillClockwise { get; }
    }

    /// <summary>
    /// 滚动控件契约，整合归一化滚动位置、滚动轴与滚动事件；用户事件与程序写值区分。
    /// </summary>
    public interface IScrollViewElement : IElement
    {
        BindableProperty<ScrollPoint> NormalizedScroll { get; }
        BindableProperty<bool> Horizontal { get; }
        BindableProperty<bool> Vertical { get; }
        Command<ScrollPoint> ScrollChanged { get; }
    }
}
