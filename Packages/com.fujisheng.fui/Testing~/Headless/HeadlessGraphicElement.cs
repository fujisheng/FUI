using FUI.Binding;
using FUI.Rendering;

namespace FUI.Testing
{
    /// <summary>
    /// 管理图片与文本显示契约的无引擎测试实现，不加载资源。
    /// </summary>
    public sealed class HeadlessGraphicElement : HeadlessElement, IImageElement, ITextElement, IButtonElement, IDynamicViewElement
    {
        public HeadlessGraphicElement(string name) : base(name)
        {
            Content = new BindableProperty<object>(
                string.Empty,
                (_, newValue) => Text.Value = newValue is System.IFormattable formattable
                    ? formattable.ToString(null, System.Globalization.CultureInfo.CurrentCulture)
                    : newValue?.ToString() ?? string.Empty);
        }

        public BindableProperty<float> FontSize { get; } = new BindableProperty<float>(16);
        public BindableProperty<bool> RichText { get; } = new BindableProperty<bool>(true);
        public BindableProperty<string> Text { get; } = new BindableProperty<string>(string.Empty);
        public BindableProperty<object> Content { get; }
        public BindableProperty<string> SpriteSource { get; } = new BindableProperty<string>();
        public BindableProperty<string> MaterialSource { get; } = new BindableProperty<string>();
        public BindableProperty<float> FillAmount { get; } = new BindableProperty<float>();
        public BindableProperty<Rgba> Tint { get; } = new BindableProperty<Rgba>();
        public BindableProperty<bool> PreserveAspect { get; } = new BindableProperty<bool>();
        public BindableProperty<bool> FillCenter { get; } = new BindableProperty<bool>();
        public BindableProperty<int> FillOrigin { get; } = new BindableProperty<int>();
        public BindableProperty<bool> FillClockwise { get; } = new BindableProperty<bool>();
        public BindableProperty<TextAlignment> TextAlignment { get; } = new BindableProperty<TextAlignment>();
        public BindableProperty<IFormattedTextValue> FormattedTextValue { get; } = new BindableProperty<IFormattedTextValue>();
        public BindableProperty<string> Source { get; } = new BindableProperty<string>();
        public BindableProperty<ObservableObject> ViewModel { get; } = new BindableProperty<ObservableObject>();
        public BindableProperty<bool> Interactable { get; } = new BindableProperty<bool>(true);
        public Command Click { get; } = new Command();

        public void InputAlignment(TextAlignment value)
        {
            if (CanInput && Visible.Value)
            {
                TextAlignment.Value = value;
            }
        }

        public void Input()
        {
            if (CanInput && Visible.Value && Interactable.Value)
            {
                Click.Invoke();
            }
        }

        protected override void OnDispose()
        {
            PreserveAspect.Dispose();
            FillCenter.Dispose();
            FillOrigin.Dispose();
            FillClockwise.Dispose();
            Text.Dispose();
            Content.Dispose();
            FontSize.Dispose();
            RichText.Dispose();
            SpriteSource.Dispose();
            MaterialSource.Dispose();
            FillAmount.Dispose();
            Tint.Dispose();
            TextAlignment.Dispose();
            FormattedTextValue.Dispose();
            Source.Dispose();
            ViewModel.Dispose();
            Interactable.Dispose();
            Click.Dispose();
        }
    }
}
