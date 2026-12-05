using System;
using FUI.Navigation;
using global::URUI.Animation;

namespace FUI.Rendering.URUI
{
    /// <summary>
    /// 为 <see cref="NavigatorBuilder"/> 提供零样板代码的 URUI 视图提供器装配扩展。
    /// </summary>
    public static class NavigatorBuilderExtensions
    {
        /// <summary>
        /// 向导航器装配基于显式页面目录的 URUI 后端。
        /// </summary>
        public static NavigatorBuilder UseUrui(
            this NavigatorBuilder builder,
            Stage stage,
            ViewCatalog catalog,
            IViewAssets assets,
            IUIClock clock)
        {
            if (builder == null)
            {
                throw new ArgumentNullException(nameof(builder));
            }

            return builder.AddProvider(new ViewProvider(stage, catalog, assets, clock));
        }
    }
}
