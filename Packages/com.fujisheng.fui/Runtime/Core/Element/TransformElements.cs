using System;
using FUI.Binding;

namespace FUI.Rendering
{
    /// <summary>
    /// 原始三轴显示载荷；不转换坐标、布局或渲染。
    /// </summary>
    public readonly struct SpatialValue : IEquatable<SpatialValue>
    {
        public readonly float x;
        public readonly float y;
        public readonly float z;

        public SpatialValue(float x, float y, float z)
        {
            this.x = x;
            this.y = y;
            this.z = z;
        }

        public static SpatialValue zero => new SpatialValue(0f, 0f, 0f);

        public static SpatialValue one => new SpatialValue(1f, 1f, 1f);

        public bool Equals(SpatialValue other) => x.Equals(other.x) && y.Equals(other.y) && z.Equals(other.z);

        public override bool Equals(object value) => value is SpatialValue other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                return ((x.GetHashCode() * 397) ^ y.GetHashCode()) * 397 ^ z.GetHashCode();
            }
        }

        public static bool operator ==(SpatialValue left, SpatialValue right) => left.Equals(right);

        public static bool operator !=(SpatialValue left, SpatialValue right) => !left.Equals(right);
    }

    /// <summary>
    /// 原始四元数，不执行旋转或坐标系转换。
    /// </summary>
    public readonly struct RotationValue : IEquatable<RotationValue>
    {
        public readonly float x;
        public readonly float y;
        public readonly float z;
        public readonly float w;

        public RotationValue(float x, float y, float z, float w)
        {
            this.x = x;
            this.y = y;
            this.z = z;
            this.w = w;
        }

        public bool Equals(RotationValue other) => x.Equals(other.x) && y.Equals(other.y) && z.Equals(other.z) && w.Equals(other.w);

        public override bool Equals(object other) => other is RotationValue value && Equals(value);

        public override int GetHashCode()
        {
            unchecked
            {
                return (((x.GetHashCode() * 397) ^ y.GetHashCode()) * 397 ^ z.GetHashCode()) * 397 ^ w.GetHashCode();
            }
        }

        public static bool operator ==(RotationValue left, RotationValue right) => left.Equals(right);

        public static bool operator !=(RotationValue left, RotationValue right) => !left.Equals(right);
    }

    /// <summary>
    /// 原始屏幕指针坐标，以左下为原点、Y 轴向上。
    /// </summary>
    public readonly struct PointerPosition : IEquatable<PointerPosition>
    {
        public readonly float x;
        public readonly float y;

        public PointerPosition(float x, float y)
        {
            this.x = x;
            this.y = y;
        }

        public bool Equals(PointerPosition other) => x.Equals(other.x) && y.Equals(other.y);

        public override bool Equals(object value) => value is PointerPosition other && Equals(other);

        public override int GetHashCode() => unchecked((x.GetHashCode() * 397) ^ y.GetHashCode());

        public static bool operator ==(PointerPosition left, PointerPosition right) => left.Equals(right);

        public static bool operator !=(PointerPosition left, PointerPosition right) => !left.Equals(right);
    }

    /// <summary>
    /// 汇总元素空间变换、尺寸、锚点及屏幕坐标投影契约；具体坐标换算由渲染后端执行。
    /// </summary>
    public interface ITransformElement : IElement
    {
        /// <summary>世界空间三轴坐标。</summary>
        [ExternalValue] BindableProperty<SpatialValue> WorldPositionValue { get; }

        /// <summary>相对父节点的三轴本地坐标。</summary>
        [ExternalValue] BindableProperty<SpatialValue> LocalPositionValue { get; }

        /// <summary>本地三轴缩放。</summary>
        [ExternalValue] BindableProperty<SpatialValue> LocalScaleValue { get; }

        /// <summary>二维元素尺寸。</summary>
        [ExternalValue] BindableProperty<ScrollPoint> SizeValue { get; }

        /// <summary>相对锚点的二维偏移位置。</summary>
        [ExternalValue] BindableProperty<ScrollPoint> AnchoredPositionValue { get; }

        /// <summary>世界四元数旋转。</summary>
        [ExternalValue] BindableProperty<RotationValue> RotationValue { get; }

        /// <summary>本地四元数旋转。</summary>
        [ExternalValue] BindableProperty<RotationValue> LocalRotationValue { get; }

        /// <summary>将屏幕指针位置投影到元素所在 UI 平面。</summary>
        [ExternalValue] BindableProperty<PointerPosition> ScreenPositionValue { get; }
    }
}
