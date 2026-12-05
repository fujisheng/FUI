using System.Collections.Generic;
using FUI.Binding;

namespace FUI.Rendering
{
    /// <summary>
    /// 下拉框公共契约；Value 保留后端整数语义，多选掩码不转为单一索引。
    /// </summary>
    public interface IDropdownElement : ISelectableElement
    {
        BindableProperty<int> Value { get; }
        BindableProperty<IReadOnlyList<string>> Options { get; }
        BindableProperty<float> AlphaFadeSpeed { get; }
        BindableProperty<bool> MultiSelect { get; }
        Command<int> ValueChanged { get; }
    }

    /// <summary>
    /// 输入框公共契约，三种用户事件分别复用原命令；不同于显示文本的样式契约。
    /// </summary>
    public interface IInputFieldElement : ISelectableElement
    {
        BindableProperty<string> Text { get; }
        BindableProperty<bool> ReadOnly { get; }
        BindableProperty<int> CharacterLimit { get; }
        BindableProperty<float> CaretBlinkRate { get; }
        BindableProperty<int> CaretWidth { get; }
        Command<string> ValueChanged { get; }
        Command<string> EndEdit { get; }
        Command<string> Submit { get; }
    }
}
