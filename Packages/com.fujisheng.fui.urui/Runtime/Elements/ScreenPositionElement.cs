using System;
using FUI.Binding;
using FUI.Rendering;
using URUI.Elements;

namespace FUI.Rendering.URUI
{
    /// <summary>
    /// 屏幕位置复用世界UI平面的布局等待、祖先变换及所有权处理。
    /// </summary>
    public sealed class ScreenPositionElement : ElementAdapter
    {
        public ScreenPositionElement(Element element, string name) : base(element, name)
        {
        }
    }
}
