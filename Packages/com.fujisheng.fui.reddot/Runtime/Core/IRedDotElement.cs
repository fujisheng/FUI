using FUI.Binding;
using FUI.Rendering;

namespace FUI.RedDot
{
    /// <summary>红点视觉的显示模式。</summary>
    public enum RedDotVisualMode
    {
        /// <summary>只显示圆点。</summary>
        Dot,
        /// <summary>始终显示数量。</summary>
        Count,
        /// <summary>数量为 1 显示圆点，大于 1 显示数量。</summary>
        Auto,
    }

    /// <summary>跨渲染后端共享的红点绑定元素契约。</summary>
    public interface IRedDotElement : IElement
    {
        /// <summary>当前绑定的红点键。</summary>
        BindableProperty<RedDotKey> Key { get; }
    }
}
