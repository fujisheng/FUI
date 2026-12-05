using FUI.Navigation;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace FUI.Resources
{
    /// <summary>
    /// 支持路由匹配判断的视图提供器契约。
    /// </summary>
    public interface IRoutedViewProvider : IViewProvider
    {
        /// <summary>
        /// 判断当前提供器是否负责处理指定路由。
        /// </summary>
        bool CanHandle(RouteDescriptor route);
    }

    /// <summary>
    /// 按有序规则路由到多个渲染后端的组合视图提供器，使 UGUI 与 URUI 等后端可以在同一个 Navigator 中并行共存。
    /// </summary>
    public sealed class CompositeViewProvider : IViewProvider
    {
        /// <summary>
        /// 路由匹配规则与对应后端的映射条目。
        /// </summary>
        readonly struct ProviderRule
        {
            public readonly Func<RouteDescriptor, bool> Predicate;
            public readonly IViewProvider Provider;

            public ProviderRule(Func<RouteDescriptor, bool> predicate, IViewProvider provider)
            {
                Predicate = predicate;
                Provider = provider;
            }
        }

        /// <summary>
        /// 包装具体后端预热租约，确保消费时匹配到同一提供器并在未转移时正确释放。
        /// </summary>
        sealed class CompositePreloadLease : IPreloadLease
        {
            IPreloadLease inner;
            bool transferred;
            bool disposed;

            public CompositePreloadLease(RouteDescriptor route, IViewProvider owner, IPreloadLease inner)
            {
                Route = route;
                Owner = owner;
                this.inner = inner;
            }

            public RouteDescriptor Route { get; }
            public IViewProvider Owner { get; }
            public IPreloadLease Inner => inner;
            public bool IsConsumedOrDisposed => transferred || disposed;

            public void MarkTransferred()
            {
                transferred = true;
                inner = null;
            }

            public void Dispose()
            {
                if (disposed)
                {
                    return;
                }
                disposed = true;
                var pending = inner;
                inner = null;
                if (!transferred)
                {
                    pending?.Dispose();
                }
            }
        }

        readonly List<ProviderRule> rules = new List<ProviderRule>();
        IViewProvider fallback;

        /// <summary>
        /// 使用可选兜底提供器初始化组合提供器。
        /// </summary>
        public CompositeViewProvider(IViewProvider fallback = null)
        {
            this.fallback = fallback;
        }

        /// <summary>
        /// 使用一组自描述路由的提供器与可选兜底提供器初始化组合提供器。
        /// </summary>
        public CompositeViewProvider(IEnumerable<IRoutedViewProvider> providers, IViewProvider fallback = null)
        {
            if (providers == null)
            {
                throw new ArgumentNullException(nameof(providers));
            }
            this.fallback = fallback;
            foreach (var provider in providers)
            {
                Add(provider);
            }
        }

        /// <summary>
        /// 注册一个可自判路由归属的提供器。
        /// </summary>
        public CompositeViewProvider Add(IRoutedViewProvider provider)
        {
            if (provider == null)
            {
                throw new ArgumentNullException(nameof(provider));
            }
            rules.Add(new ProviderRule(provider.CanHandle, provider));
            return this;
        }

        /// <summary>
        /// 注册一条显式匹配谓词与对应后端提供器。
        /// </summary>
        public CompositeViewProvider Add(Func<RouteDescriptor, bool> predicate, IViewProvider provider)
        {
            if (predicate == null)
            {
                throw new ArgumentNullException(nameof(predicate));
            }
            if (provider == null)
            {
                throw new ArgumentNullException(nameof(provider));
            }
            rules.Add(new ProviderRule(predicate, provider));
            return this;
        }

        /// <summary>
        /// 设置未命中任何显式规则时的兜底提供器。
        /// </summary>
        public CompositeViewProvider SetFallback(IViewProvider provider)
        {
            fallback = provider;
            return this;
        }

        /// <summary>
        /// 根据路由解析负责创建和预热该界面的视图提供器。
        /// </summary>
        public IViewProvider Resolve(RouteDescriptor route)
        {
            if (route == null)
            {
                throw new ArgumentNullException(nameof(route));
            }
            for (var index = 0; index < rules.Count; index++)
            {
                if (rules[index].Predicate(route))
                {
                    return rules[index].Provider;
                }
            }
            if (fallback != null)
            {
                return fallback;
            }
            throw new InvalidOperationException($"No view provider registered for route '{route}'.");
        }

        /// <summary>
        /// 同步创建匹配路由所属后端的视图租约。
        /// </summary>
        public IViewLease Create(RouteDescriptor route, IPreloadLease preload = null)
        {
            var owner = Resolve(route);
            var inner = UnwrapPreload(route, owner, preload, out var compositePreload);
            var lease = owner.Create(route, inner);
            compositePreload?.MarkTransferred();
            return lease;
        }

        /// <summary>
        /// 异步创建匹配路由所属后端的视图租约。
        /// </summary>
        public async ValueTask<IViewLease> CreateAsync(RouteDescriptor route, IPreloadLease preload, CancellationToken token)
        {
            var owner = Resolve(route);
            var inner = UnwrapPreload(route, owner, preload, out var compositePreload);
            var lease = await owner.CreateAsync(route, inner, token).ConfigureAwait(false);
            compositePreload?.MarkTransferred();
            return lease;
        }

        /// <summary>
        /// 异步预热匹配路由所属后端的界面资源。
        /// </summary>
        public async ValueTask<IPreloadLease> PreloadAsync(RouteDescriptor route, CancellationToken token)
        {
            var owner = Resolve(route);
            var inner = await owner.PreloadAsync(route, token).ConfigureAwait(false);
            return new CompositePreloadLease(route, owner, inner);
        }

        static IPreloadLease UnwrapPreload(
            RouteDescriptor route,
            IViewProvider owner,
            IPreloadLease preload,
            out CompositePreloadLease wrapper)
        {
            if (preload == null)
            {
                wrapper = null;
                return null;
            }
            if (preload is not CompositePreloadLease compositePreload)
            {
                throw new ArgumentException("Preload lease was not created by this composite provider.", nameof(preload));
            }
            if (compositePreload.IsConsumedOrDisposed
                || !ReferenceEquals(compositePreload.Owner, owner)
                || !Equals(compositePreload.Route, route))
            {
                throw new InvalidOperationException("Preload lease does not match the resolved view provider or route.");
            }
            wrapper = compositePreload;
            return compositePreload.Inner;
        }
    }
}
