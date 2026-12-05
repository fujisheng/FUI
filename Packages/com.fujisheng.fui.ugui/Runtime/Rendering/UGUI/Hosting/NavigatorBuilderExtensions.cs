using System;
using FUI.Navigation;
using FUI.Resources;
using UnityEngine;

namespace FUI.Rendering.UGUI
{
    /// <summary>
    /// 为 <see cref="NavigatorBuilder"/> 提供零样板代码的 UGUI 视图提供器装配扩展。
    /// </summary>
    public static class NavigatorBuilderExtensions
    {
        /// <summary>
        /// 向导航器装配基于自定义资源作用域工厂的 UGUI 后端。
        /// </summary>
        public static NavigatorBuilder UseUgui(
            this NavigatorBuilder builder,
            Func<IAssetScope> scopeFactory,
            Func<RouteDescriptor, bool> canHandle = null,
            Action<RouteDescriptor, GameObject> configureInstance = null,
            bool persistAcrossSceneLoads = true)
        {
            if (builder == null)
            {
                throw new ArgumentNullException(nameof(builder));
            }

            return builder.AddProvider(new ViewProvider(scopeFactory, canHandle, configureInstance, persistAcrossSceneLoads));
        }

        /// <summary>
        /// 向导航器装配基于 Unity <see cref="UnityEngine.Resources"/> 的标准 UGUI 后端。
        /// </summary>
        public static NavigatorBuilder UseUguiResources(
            this NavigatorBuilder builder,
            string pathPrefix = null,
            Func<RouteDescriptor, bool> canHandle = null,
            Action<RouteDescriptor, GameObject> configureInstance = null,
            bool persistAcrossSceneLoads = true,
            Func<string, Type, string> pathResolver = null)
        {
            if (builder == null)
            {
                throw new ArgumentNullException(nameof(builder));
            }

            return builder.AddProvider(ViewProvider.FromResources(
                pathPrefix,
                canHandle,
                configureInstance,
                persistAcrossSceneLoads,
                pathResolver));
        }
    }
}
