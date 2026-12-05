using FUI.Binding;

namespace FUI.Rendering
{
    /// <summary>
    /// 定义可由绑定系统寻址的渲染节点名称、父级关系与显隐状态。
    /// </summary>
    public interface IElement
    {
        /// <summary>
        /// 名字
        /// </summary>
        string Name { get; }

        /// <summary>
        /// 父节点
        /// </summary>
        IElement Parent { get; }

        /// <summary>
        /// 节点自身可见性。
        /// </summary>
        BindableProperty<bool> Visible { get; }
    }

    /// <summary>
    /// 图形控件基类契约，提供与渲染后端无关的中性着色能力。
    /// </summary>
    public interface IGraphicElement : IElement
    {
        /// <summary>
        /// 中性颜色通道，不执行颜色空间转换。
        /// </summary>
        BindableProperty<Rgba> Tint { get; }
    }

    /// <summary>
    /// 可交互控件基类契约，汇总自身可交互状态。
    /// </summary>
    public interface ISelectableElement : IElement
    {
        /// <summary>
        /// 控件自身是否允许交互。
        /// </summary>
        BindableProperty<bool> Interactable { get; }
    }
}
