using FUI.Binding;

namespace FUI.Rendering
{
    /// <summary>
    /// 按钮公共契约，提供可交互状态与点击命令。
    /// </summary>
    public interface IButtonElement : ISelectableElement
    {
        /// <summary>按钮被点击时发出的命令。</summary>
        Command Click { get; }
    }

    /// <summary>
    /// 开关公共契约，提供开关状态与用户输入变更命令。
    /// </summary>
    public interface IToggleElement : ISelectableElement
    {
        /// <summary>当前开关状态；程序赋值不触发用户输入命令。</summary>
        BindableProperty<bool> IsOn { get; }

        /// <summary>用户交互导致开关变化时发出的命令。</summary>
        Command<bool> ValueChanged { get; }
    }

    /// <summary>
    /// 通用浮点进度显示契约，供只读进度条与滑块复用。
    /// </summary>
    public interface IProgressElement : IElement
    {
        /// <summary>当前浮点进度或数值。</summary>
        BindableProperty<float> Value { get; }
    }

    /// <summary>
    /// 滑块公共契约；值、范围和步长规则由后端保持。
    /// </summary>
    public interface ISliderElement : ISelectableElement, IProgressElement
    {
        /// <summary>用户输入导致滑块值改变时发出的命令。</summary>
        Command<float> ValueChanged { get; }

        /// <summary>最小值。</summary>
        BindableProperty<float> MinValue { get; }

        /// <summary>最大值。</summary>
        BindableProperty<float> MaxValue { get; }

        /// <summary>是否只允许整数值。</summary>
        BindableProperty<bool> WholeNumbers { get; }
    }
}
