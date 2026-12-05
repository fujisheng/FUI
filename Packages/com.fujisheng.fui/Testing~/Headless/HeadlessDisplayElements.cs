using FUI.Binding;
using FUI.Rendering;

namespace FUI.Testing
{
    /// <summary>
    /// 记录节点自身可见性，不模拟布局或视觉效果。
    /// </summary>
    public sealed class HeadlessVisibilityElement : HeadlessElement
    {
        public HeadlessVisibilityElement(string name) : base(name)
        {
            Visible.Value = false;
        }
    }

    /// <summary>
    /// 记录资源键及真实 VM 意图，不加载资源或创建子投影。
    /// </summary>
    public sealed class HeadlessDynamicElement : HeadlessElement, IDynamicViewElement
    {
        public HeadlessDynamicElement(string name) : base(name) { }
        public BindableProperty<string> Source { get; } = new BindableProperty<string>(string.Empty);
        public BindableProperty<ObservableObject> ViewModel { get; } = new BindableProperty<ObservableObject>();

        protected override void OnDispose()
        {
            Source.Dispose();
            ViewModel.Dispose();
        }
    }
}
