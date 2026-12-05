using System;
using System.Collections.Generic;
using FUI.Binding;

namespace FUI.Rendering
{
    /// <summary>
    /// 与原 Unity TextAnchor 九个数值对应的中性对齐值。
    /// </summary>
    public enum TextAlignment
    {
        UpperLeft = 0,
        UpperCenter = 1,
        UpperRight = 2,
        MiddleLeft = 3,
        MiddleCenter = 4,
        MiddleRight = 5,
        LowerLeft = 6,
        LowerCenter = 7,
        LowerRight = 8,
    }

    /// <summary>
    /// 格式化文本的只读语义值；后端保留其原格式化与本地化流程。
    /// </summary>
    public interface IFormattedTextValue
    {
        string Format { get; }
        IReadOnlyList<object> Arguments { get; }
        IFormatProvider FormatProvider { get; }
    }

    /// <summary>
    /// 无后端程序集的文本请求；只保存参数，不执行翻译或绘制。
    /// </summary>
    public readonly struct FormattedTextRequest : IFormattedTextValue, IEquatable<FormattedTextRequest>
    {
        readonly object[] arguments;

        public string Format { get; }

        public IReadOnlyList<object> Arguments => arguments ?? Array.Empty<object>();

        public IFormatProvider FormatProvider { get; }

        public FormattedTextRequest(string format, params object[] arguments)
            : this(format, null, arguments)
        {
        }

        public FormattedTextRequest(string format, IFormatProvider provider, params object[] arguments)
        {
            Format = format;
            FormatProvider = provider;
            this.arguments = arguments == null || arguments.Length == 0
                ? Array.Empty<object>()
                : (object[])arguments.Clone();
        }

        public bool Equals(FormattedTextRequest other)
        {
            if (!string.Equals(Format, other.Format, StringComparison.Ordinal)
                || !Equals(FormatProvider, other.FormatProvider)
                || Arguments.Count != other.Arguments.Count)
            {
                return false;
            }

            for (var i = 0; i < Arguments.Count; i++)
            {
                if (!Equals(Arguments[i], other.Arguments[i]))
                {
                    return false;
                }
            }

            return true;
        }

        public override bool Equals(object value) => value is FormattedTextRequest other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                var hash = (Format?.GetHashCode() ?? 0) * 397 ^ (FormatProvider?.GetHashCode() ?? 0);
                foreach (var argument in Arguments)
                {
                    hash = hash * 397 ^ (argument?.GetHashCode() ?? 0);
                }

                return hash;
            }
        }

        public static bool operator ==(FormattedTextRequest left, FormattedTextRequest right) => left.Equals(right);

        public static bool operator !=(FormattedTextRequest left, FormattedTextRequest right) => !left.Equals(right);
    }

    /// <summary>
    /// 提供与具体渲染后端无关的统一文本绑定目标，整合文本内容、格式化请求与排版对齐。
    /// </summary>
    public interface ITextElement : IGraphicElement
    {
        /// <summary>节点展示的纯文本值。</summary>
        BindableProperty<string> Text { get; }

        /// <summary>保留任意对象文本绑定及后端的文化格式化语义。</summary>
        BindableProperty<object> Content { get; }

        /// <summary>传递格式与参数请求；不规定实际本地化或字体。</summary>
        BindableProperty<IFormattedTextValue> FormattedTextValue { get; }

        /// <summary>通用字号；具体字体资源由后端管理。</summary>
        BindableProperty<float> FontSize { get; }

        /// <summary>后端沿用既有富文本开关语义。</summary>
        BindableProperty<bool> RichText { get; }

        /// <summary>中性九宫格对齐值。</summary>
        BindableProperty<TextAlignment> TextAlignment { get; }
    }
}
