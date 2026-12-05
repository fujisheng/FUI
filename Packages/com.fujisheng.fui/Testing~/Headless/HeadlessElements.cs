using System;
using System.Collections.Generic;
using FUI.Binding;
using FUI.Rendering;

namespace FUI.Testing
{
    /// <summary>
    /// 在无引擎测试视图中持有一个命名托管元素，统一提供显隐及空间变换契约。
    /// </summary>
    public abstract class HeadlessElement : IElement, ITransformElement, IDisposable
    {
        BindableProperty<SpatialValue> worldPositionValue;
        BindableProperty<SpatialValue> localPositionValue;
        BindableProperty<SpatialValue> localScaleValue;
        BindableProperty<ScrollPoint> sizeValue;
        BindableProperty<ScrollPoint> anchoredPositionValue;
        BindableProperty<RotationValue> rotationValue;
        BindableProperty<RotationValue> localRotationValue;
        BindableProperty<PointerPosition> screenPositionValue;

        protected HeadlessElement(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException("Element name is required.", nameof(name));
            }
            Name = name;
        }

        public string Name { get; }
        public IElement Parent => null;
        public BindableProperty<bool> Visible { get; } = new BindableProperty<bool>(true);
        public BindableProperty<SpatialValue> WorldPositionValue => worldPositionValue ??= new BindableProperty<SpatialValue>();
        public BindableProperty<SpatialValue> LocalPositionValue => localPositionValue ??= new BindableProperty<SpatialValue>();
        public BindableProperty<SpatialValue> LocalScaleValue => localScaleValue ??= new BindableProperty<SpatialValue>(SpatialValue.one);
        public BindableProperty<ScrollPoint> SizeValue => sizeValue ??= new BindableProperty<ScrollPoint>();
        public BindableProperty<ScrollPoint> AnchoredPositionValue => anchoredPositionValue ??= new BindableProperty<ScrollPoint>();
        public BindableProperty<RotationValue> RotationValue => rotationValue ??= new BindableProperty<RotationValue>(new RotationValue(0f, 0f, 0f, 1f));
        public BindableProperty<RotationValue> LocalRotationValue => localRotationValue ??= new BindableProperty<RotationValue>(new RotationValue(0f, 0f, 0f, 1f));
        public BindableProperty<PointerPosition> ScreenPositionValue => screenPositionValue ??= new BindableProperty<PointerPosition>();
        public bool IsDisposed { get; private set; }
        internal HeadlessView Owner { get; set; }
        protected bool CanInput => !IsDisposed && (Owner == null || (Owner.Visible && Owner.Interactable));

        public void Dispose()
        {
            if (IsDisposed)
            {
                return;
            }
            IsDisposed = true;
            Visible.Dispose();
            worldPositionValue?.Dispose();
            localPositionValue?.Dispose();
            localScaleValue?.Dispose();
            sizeValue?.Dispose();
            anchoredPositionValue?.Dispose();
            rotationValue?.Dispose();
            localRotationValue?.Dispose();
            screenPositionValue?.Dispose();
            OnDispose();
        }

        internal virtual void SetVisibility(bool visible) { }
        internal virtual void SetInteractable(bool interactable) { }
        protected virtual void OnDispose() { }
    }

    /// <summary>
    /// 提供与渲染后端无关的托管文本绑定目标。
    /// </summary>
    public sealed class HeadlessTextElement : HeadlessElement, ITextElement
    {
        public HeadlessTextElement(string name) : base(name)
        {
            Content = new BindableProperty<object>(
                string.Empty,
                (_, newValue) => Text.Value = newValue is IFormattable formattable
                    ? formattable.ToString(null, System.Globalization.CultureInfo.CurrentCulture)
                    : newValue?.ToString() ?? string.Empty);
        }

        public BindableProperty<string> Text { get; } = new BindableProperty<string>(string.Empty);
        public BindableProperty<object> Content { get; }
        public BindableProperty<float> FontSize { get; } = new BindableProperty<float>(16);
        public BindableProperty<bool> RichText { get; } = new BindableProperty<bool>(true);
        public BindableProperty<Rgba> Tint { get; } = new BindableProperty<Rgba>();
        public BindableProperty<TextAlignment> TextAlignment { get; } = new BindableProperty<TextAlignment>();
        public BindableProperty<IFormattedTextValue> FormattedTextValue { get; } = new BindableProperty<IFormattedTextValue>();

        protected override void OnDispose()
        {
            Text.Dispose();
            Content.Dispose();
            FontSize.Dispose();
            RichText.Dispose();
            Tint.Dispose();
            TextAlignment.Dispose();
            FormattedTextValue.Dispose();
        }
    }

    /// <summary>
    /// 提供受所属测试视图门控的托管按钮点击命令。
    /// </summary>
    public sealed class HeadlessClickElement : HeadlessElement, IButtonElement
    {
        public HeadlessClickElement(string name) : base(name) { }
        public Command Click { get; } = new Command();
        public BindableProperty<bool> Interactable { get; } = new BindableProperty<bool>(true);
        public void Input()
        {
            if (CanInput && Visible.Value && Interactable.Value)
            {
                Click.Invoke();
            }
        }
        protected override void OnDispose()
        {
            Click.Dispose();
            Interactable.Dispose();
        }
    }

    /// <summary>
    /// 区分模拟用户输入变更与程序直接赋值的托管值控件基类。
    /// </summary>
    public abstract class HeadlessValueElement<T> : HeadlessElement, ISelectableElement
    {
        protected HeadlessValueElement(string name) : base(name) { }
        public BindableProperty<T> Value { get; } = new BindableProperty<T>();
        public Command<T> ValueChanged { get; } = new Command<T>();
        public BindableProperty<bool> Interactable { get; } = new BindableProperty<bool>(true);

        public void Input(T value)
        {
            if (!CanInput || !Visible.Value || !Interactable.Value || EqualityComparer<T>.Default.Equals(Value.Value, value))
            {
                return;
            }
            Value.Value = value;
            ValueChanged.Invoke(value);
        }

        protected override void OnDispose()
        {
            Value.Dispose();
            ValueChanged.Dispose();
            Interactable.Dispose();
        }
    }

    /// <summary>
    /// 提供浮点滑块契约的托管实现。
    /// </summary>
    public sealed class HeadlessFloatElement : HeadlessValueElement<float>, ISliderElement
    {
        public HeadlessFloatElement(string name) : base(name) { }
        public BindableProperty<float> MinValue { get; } = new BindableProperty<float>(0);
        public BindableProperty<float> MaxValue { get; } = new BindableProperty<float>(1);
        public BindableProperty<bool> WholeNumbers { get; } = new BindableProperty<bool>(false);
        protected override void OnDispose()
        {
            base.OnDispose();
            MinValue.Dispose();
            MaxValue.Dispose();
            WholeNumbers.Dispose();
        }
    }

    /// <summary>
    /// 提供只读浮点进度契约的托管实现。
    /// </summary>
    public sealed class HeadlessProgressElement : HeadlessElement, IProgressElement
    {
        public HeadlessProgressElement(string name) : base(name) { }
        public BindableProperty<float> Value { get; } = new BindableProperty<float>();
        protected override void OnDispose() => Value.Dispose();
    }

    /// <summary>
    /// 提供布尔开关契约的托管实现。
    /// </summary>
    public sealed class HeadlessBoolElement : HeadlessValueElement<bool>, IToggleElement
    {
        public HeadlessBoolElement(string name) : base(name) { }
        public BindableProperty<bool> IsOn => Value;
    }
}
