using FUI.Binding;
using FUI.Presentation;

namespace FUI.Rendering
{
    /// <summary>
    /// 提供真实子视图模型绑定，具体投影由渲染后端拥有。
    /// </summary>
    public interface IModelElement : IElement
    {
        BindableProperty<ObservableObject> ViewModel { get; }
    }

    /// <summary>
    /// 提供动态资源键与子 ViewModel 绑定，实例加载及子投影由后端负责。
    /// </summary>
    public interface IDynamicViewElement : IModelElement
    {
        BindableProperty<string> Source { get; }
    }

    /// <summary>
    /// 通过既有真实模板创建受控子投影并同步只读布局快照，后端拥有实例资源。
    /// </summary>
    public interface IProjectionTemplateElement : IElement
    {
        BindableProperty<ProjectionTemplate> Template { get; }

        [ExternalValue]
        BindableProperty<ProjectionLayout> LayoutValue { get; }
    }
}
