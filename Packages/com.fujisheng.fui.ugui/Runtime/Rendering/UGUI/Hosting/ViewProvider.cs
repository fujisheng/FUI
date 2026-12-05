using System;
using System.Threading;
using System.Threading.Tasks;
using FUI.Navigation;
using FUI.Resources;
using UnityEngine;

namespace FUI.Rendering.UGUI
{
    /// <summary>
    /// 面向 UGUI 页面的标准视图提供器，统一管理预热、实例创建、路由匹配与页面级资源作用域生命周期。
    /// </summary>
    public sealed class ViewProvider : IRoutedViewProvider
    {
        readonly Func<IAssetScope> scopeFactory;
        readonly Func<RouteDescriptor, bool> canHandle;
        readonly Action<RouteDescriptor, GameObject> configureInstance;
        readonly bool persistAcrossSceneLoads;

        /// <summary>
        /// 使用指定资源作用域工厂创建 UGUI 视图提供器。
        /// </summary>
        public ViewProvider(
            Func<IAssetScope> scopeFactory,
            Func<RouteDescriptor, bool> canHandle = null,
            Action<RouteDescriptor, GameObject> configureInstance = null,
            bool persistAcrossSceneLoads = true)
        {
            this.scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
            this.canHandle = canHandle;
            this.configureInstance = configureInstance;
            this.persistAcrossSceneLoads = persistAcrossSceneLoads;
        }

        /// <summary>
        /// 创建一个默认基于 Unity <see cref="UnityEngine.Resources"/> 加载预制体与动态资源的 UGUI 视图提供器。
        /// </summary>
        public static ViewProvider FromResources(
            string pathPrefix = null,
            Func<RouteDescriptor, bool> canHandle = null,
            Action<RouteDescriptor, GameObject> configureInstance = null,
            bool persistAcrossSceneLoads = true,
            Func<string, Type, string> pathResolver = null)
        {
            return new ViewProvider(
                () => new ResourcesAssetScope(pathPrefix, pathResolver),
                canHandle,
                configureInstance,
                persistAcrossSceneLoads);
        }

        /// <inheritdoc />
        public bool CanHandle(RouteDescriptor route)
        {
            return route != null && (canHandle == null || canHandle(route));
        }

        /// <inheritdoc />
        public IViewLease Create(RouteDescriptor route, IPreloadLease preload = null)
        {
            if (route == null)
            {
                throw new ArgumentNullException(nameof(route));
            }

            if (preload != null)
            {
                return CreateFromPreload(route, ValidatePreload(route, preload));
            }

            var scope = CreateScope();
            IAssetLease<GameObject> instanceLease = null;
            GameObject instance = null;
            AssetScopeLoader loader = null;
            try
            {
                instanceLease = scope.Instantiate<GameObject>(route.AssetKey);
                instance = instanceLease?.Value;
                if (instance == null)
                {
                    throw new InvalidOperationException($"Provider could not instantiate View '{route.AssetKey}'.");
                }

                return BuildViewLease(route, scope, instance, instanceLease, null, out loader);
            }
            catch
            {
                loader?.Release();
                instanceLease?.Dispose();
                DestroyUnityObject(instance);
                scope.Dispose();
                throw;
            }
        }

        /// <inheritdoc />
        public async ValueTask<IViewLease> CreateAsync(
            RouteDescriptor route,
            IPreloadLease preload,
            CancellationToken token)
        {
            if (route == null)
            {
                throw new ArgumentNullException(nameof(route));
            }

            token.ThrowIfCancellationRequested();
            if (preload != null)
            {
                return CreateFromPreload(route, ValidatePreload(route, preload));
            }

            var scope = CreateScope();
            IAssetLease<GameObject> instanceLease = null;
            GameObject instance = null;
            AssetScopeLoader loader = null;
            try
            {
                instanceLease = await scope.InstantiateAsync<GameObject>(route.AssetKey, token);
                token.ThrowIfCancellationRequested();

                instance = instanceLease?.Value;
                if (instance == null)
                {
                    throw new InvalidOperationException($"Provider could not instantiate View '{route.AssetKey}'.");
                }

                return BuildViewLease(route, scope, instance, instanceLease, null, out loader);
            }
            catch
            {
                loader?.Release();
                instanceLease?.Dispose();
                DestroyUnityObject(instance);
                scope.Dispose();
                throw;
            }
        }

        /// <inheritdoc />
        public async ValueTask<IPreloadLease> PreloadAsync(RouteDescriptor route, CancellationToken token)
        {
            if (route == null)
            {
                throw new ArgumentNullException(nameof(route));
            }

            token.ThrowIfCancellationRequested();
            var scope = CreateScope();
            IAssetLease<GameObject> prefabLease = null;
            try
            {
                prefabLease = await scope.LoadAsync<GameObject>(route.AssetKey, token);
                token.ThrowIfCancellationRequested();

                if (prefabLease == null || prefabLease.Value == null)
                {
                    throw new InvalidOperationException($"Preload could not find View asset '{route.AssetKey}'.");
                }

                return new PreloadLease(route, this, scope, prefabLease);
            }
            catch
            {
                prefabLease?.Dispose();
                scope.Dispose();
                throw;
            }
        }

        IViewLease CreateFromPreload(RouteDescriptor route, PreloadLease prepared)
        {
            GameObject instance = null;
            AssetScopeLoader loader = null;
            try
            {
                // 预热分支直接使用已准备的 Prefab 实例化，严禁再次触发资源 Load。
                instance = UnityEngine.Object.Instantiate(prepared.Prefab);
                if (instance == null)
                {
                    throw new InvalidOperationException($"Provider could not instantiate preloaded View '{route.AssetKey}'.");
                }

                var lease = BuildViewLease(route, prepared.Scope, instance, null, prepared.PrefabLease, out loader);
                prepared.MarkTransferred();
                return lease;
            }
            catch
            {
                loader?.Release();
                DestroyUnityObject(instance);
                throw;
            }
        }

        PreloadLease ValidatePreload(RouteDescriptor route, IPreloadLease preload)
        {
            if (preload is not PreloadLease prepared || !ReferenceEquals(prepared.Owner, this))
            {
                throw new ArgumentException("Preload lease does not belong to this UGUI ViewProvider.", nameof(preload));
            }

            if (prepared.IsConsumedOrDisposed || !prepared.Route.Equals(route) || prepared.Prefab == null)
            {
                throw new InvalidOperationException($"Preload lease does not match Route '{route}'.");
            }

            return prepared;
        }

        IViewLease BuildViewLease(
            RouteDescriptor route,
            IAssetScope scope,
            GameObject instance,
            IAssetLease<GameObject> instanceLease,
            IAssetLease<GameObject> prefabLease,
            out AssetScopeLoader loader)
        {
            instance.SetActive(false);
            configureInstance?.Invoke(route, instance);
            if (Application.isPlaying && persistAcrossSceneLoads && instance.transform.parent == null)
            {
                UnityEngine.Object.DontDestroyOnLoad(instance);
            }

            loader = new AssetScopeLoader(scope);
            var view = View.Create(loader, instance, route.AssetKey);
            return new ViewLease(view, scope, loader, instance, instanceLease, prefabLease);
        }

        IAssetScope CreateScope()
        {
            return scopeFactory() ?? throw new InvalidOperationException("ViewProvider scope factory returned null.");
        }

        internal static void DestroyUnityObject(UnityEngine.Object target)
        {
            if (target == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                UnityEngine.Object.Destroy(target);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(target);
            }
        }
    }

    /// <summary>
    /// 持有已预热 UGUI 预制体及其页面资源作用域的租约，等待后续实例化消费并转移所有权。
    /// </summary>
    public sealed class PreloadLease : IPreloadLease
    {
        IAssetLease<GameObject> prefabLease;
        bool transferred;
        bool disposed;

        internal PreloadLease(
            RouteDescriptor route,
            ViewProvider owner,
            IAssetScope scope,
            IAssetLease<GameObject> prefabLease)
        {
            Route = route ?? throw new ArgumentNullException(nameof(route));
            Owner = owner ?? throw new ArgumentNullException(nameof(owner));
            Scope = scope ?? throw new ArgumentNullException(nameof(scope));
            this.prefabLease = prefabLease ?? throw new ArgumentNullException(nameof(prefabLease));
        }

        /// <inheritdoc />
        public RouteDescriptor Route { get; }

        internal ViewProvider Owner { get; }

        internal IAssetScope Scope { get; }

        internal IAssetLease<GameObject> PrefabLease => prefabLease;

        internal GameObject Prefab => disposed || transferred ? null : prefabLease?.Value;

        internal bool IsConsumedOrDisposed => transferred || disposed;

        internal void MarkTransferred()
        {
            transferred = true;
            prefabLease = null;
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            var remainingLease = prefabLease;
            prefabLease = null;
            if (!transferred)
            {
                remainingLease?.Dispose();
                Scope.Dispose();
            }
        }
    }

    /// <summary>
    /// 同时管理 UGUI 顶层 <see cref="View"/>、资源加载器适配器与页面 <see cref="IAssetScope"/> 的所有权租约。
    /// </summary>
    public sealed class ViewLease : IViewLease
    {
        readonly AssetScopeLoader loader;
        readonly GameObject instance;
        readonly IAssetLease<GameObject> instanceLease;
        readonly IAssetLease<GameObject> prefabLease;
        bool disposed;

        internal ViewLease(
            IView view,
            IAssetScope assets,
            AssetScopeLoader loader,
            GameObject instance,
            IAssetLease<GameObject> instanceLease,
            IAssetLease<GameObject> prefabLease)
        {
            View = view ?? throw new ArgumentNullException(nameof(view));
            Assets = assets ?? throw new ArgumentNullException(nameof(assets));
            this.loader = loader ?? throw new ArgumentNullException(nameof(loader));
            this.instance = instance;
            this.instanceLease = instanceLease;
            this.prefabLease = prefabLease;
        }

        /// <inheritdoc />
        public IView View { get; private set; }

        /// <inheritdoc />
        public IAssetScope Assets { get; }

        /// <inheritdoc />
        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            var currentView = View;
            View = null;
            try
            {
                currentView?.Destroy();
            }
            finally
            {
                loader.Release();
                instanceLease?.Dispose();
                prefabLease?.Dispose();
                if (currentView == null)
                {
                    ViewProvider.DestroyUnityObject(instance);
                }
                Assets.Dispose();
            }
        }
    }
}
