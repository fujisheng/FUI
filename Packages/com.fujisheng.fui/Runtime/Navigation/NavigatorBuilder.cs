using System;
using System.Collections.Generic;
using FUI.Diagnostics;
using FUI.Resources;

namespace FUI.Navigation
{
    /// <summary>
    /// 流式装配导航器的入口，集中配置渲染后端 Provider、主线程调度器、输入门和日志器，避免宿主重复编写组合样板代码。
    /// </summary>
    public sealed class NavigatorBuilder
    {
        /// <summary>
        /// 存储一条路由条件与后端提供器的登记项。
        /// </summary>
        readonly struct RoutedProviderEntry
        {
            public readonly IRoutedViewProvider RoutedProvider;
            public readonly Func<RouteDescriptor, bool> Predicate;
            public readonly IViewProvider Provider;

            public RoutedProviderEntry(IRoutedViewProvider routedProvider)
            {
                RoutedProvider = routedProvider;
                Predicate = null;
                Provider = null;
            }

            public RoutedProviderEntry(Func<RouteDescriptor, bool> predicate, IViewProvider provider)
            {
                RoutedProvider = null;
                Predicate = predicate;
                Provider = provider;
            }
        }

        readonly List<RoutedProviderEntry> routedProviders = new List<RoutedProviderEntry>();
        IViewProvider fallbackProvider;
        IMainThreadDispatcher mainThreadDispatcher;
        IInputGate inputGate;
        ILogSink logger;

        /// <summary>
        /// 按登记顺序追加一个自描述路由归属的渲染后端提供器。
        /// </summary>
        public NavigatorBuilder AddProvider(IRoutedViewProvider provider)
        {
            if (provider == null)
            {
                throw new ArgumentNullException(nameof(provider));
            }

            routedProviders.Add(new RoutedProviderEntry(provider));
            return this;
        }

        /// <summary>
        /// 按登记顺序追加一条显式谓词路由规则及对应渲染后端提供器。
        /// </summary>
        public NavigatorBuilder AddProvider(Func<RouteDescriptor, bool> predicate, IViewProvider provider)
        {
            if (predicate == null)
            {
                throw new ArgumentNullException(nameof(predicate));
            }

            if (provider == null)
            {
                throw new ArgumentNullException(nameof(provider));
            }

            routedProviders.Add(new RoutedProviderEntry(predicate, provider));
            return this;
        }

        /// <summary>
        /// 设置默认兜底提供器；未登记任何显式路由规则时将直接使用该提供器。
        /// </summary>
        public NavigatorBuilder UseFallbackProvider(IViewProvider provider)
        {
            fallbackProvider = provider ?? throw new ArgumentNullException(nameof(provider));
            return this;
        }

        /// <summary>
        /// 配置异步状态提交所使用的主线程调度边界。
        /// </summary>
        public NavigatorBuilder UseMainThreadDispatcher(IMainThreadDispatcher dispatcher)
        {
            mainThreadDispatcher = dispatcher;
            return this;
        }

        /// <summary>
        /// 配置页面打开、关闭或预热阶段的外部输入门。
        /// </summary>
        public NavigatorBuilder UseInputGate(IInputGate inputGate)
        {
            this.inputGate = inputGate;
            return this;
        }

        /// <summary>
        /// 配置框架诊断日志输出目标。
        /// </summary>
        public NavigatorBuilder UseLogger(ILogSink logger)
        {
            this.logger = logger;
            return this;
        }

        /// <summary>
        /// 根据已登记的后端规则与兜底提供器构建最终的 <see cref="IViewProvider"/>。
        /// </summary>
        public IViewProvider BuildProvider()
        {
            if (routedProviders.Count == 0)
            {
                return fallbackProvider ?? throw new InvalidOperationException(
                    "NavigatorBuilder requires at least one view provider or fallback provider.");
            }

            var composite = new CompositeViewProvider(fallbackProvider);
            for (var index = 0; index < routedProviders.Count; index++)
            {
                var entry = routedProviders[index];
                if (entry.RoutedProvider != null)
                {
                    composite.Add(entry.RoutedProvider);
                }
                else
                {
                    composite.Add(entry.Predicate, entry.Provider);
                }
            }

            return composite;
        }

        /// <summary>
        /// 构建并在需要时自动初始化 <see cref="Navigator"/> 实例。
        /// </summary>
        public Navigator Build(bool initialize = true)
        {
            if (logger != null)
            {
                Log.Instance.SetLogger(logger);
            }

            var navigator = new Navigator(BuildProvider(), mainThreadDispatcher, inputGate);
            if (initialize)
            {
                navigator.Initialize();
            }

            return navigator;
        }
    }
}
