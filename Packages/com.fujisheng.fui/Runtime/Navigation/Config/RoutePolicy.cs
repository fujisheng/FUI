using System;
using FUI.Transitions;

namespace FUI.Navigation
{
    /// <summary>
    /// Route 是否作为显式导航记录进入 Back 历史。
    /// </summary>
    public enum HistoryMode
    {
        Stack,
        Transient,
    }

    /// <summary>
    /// 新显式页面覆盖当前焦点页面时，旧页面是否继续可见。
    /// </summary>
    public enum CoverageMode
    {
        KeepVisible,
        Hide,
    }

    /// <summary>页面空白区域如何参与指针命中。</summary>
    public enum InputCoverageMode
    {
        Default,
        BlockBehind,
        HitTest,
    }

    /// <summary>
    /// 页面关闭后的实例与资源保留策略。
    /// </summary>
    public enum CacheMode
    {
        None,
        KeepAlive,
        Timed,
    }

    /// <summary>
    /// 依赖相对父页面的创建和视觉提交时机。
    /// </summary>
    public enum DependencyTiming
    {
        RequiredBefore,
        AttachedAfter,
    }

    /// <summary>
    /// Route 依赖声明。依赖只产生所有权和视觉顺序，不独立进入父页面的导航历史。
    /// </summary>
    public sealed class RouteDependency
    {
        readonly Func<Route> routeFactory;

        public DependencyTiming Timing { get; }

        public Route Route => routeFactory();

        public RouteDependency(DependencyTiming timing, Func<Route> routeFactory)
        {
            Timing = timing;
            this.routeFactory = routeFactory ?? throw new ArgumentNullException(nameof(routeFactory));
        }
    }

    /// <summary>
    /// Route 固化后的不可变运行时配置。
    /// Source Generator 在编译期读取 RoutePolicyAttribute，运行时不再扫描 Attribute 或程序集。
    /// </summary>
    public sealed class RoutePolicy : IEquatable<RoutePolicy>
    {
        public static RoutePolicy Default { get; } = new RoutePolicy();

        /// <summary>是否参与导航焦点及 Back 历史；提示等非模态覆盖层可关闭。</summary>
        public bool TakeFocus { get; private set; } = true;

        public Layer Layer { get; }
        public HistoryMode HistoryMode { get; }
        public CoverageMode CoverageMode { get; }
        public InputCoverageMode InputCoverage { get; private set; }
        internal bool BlocksInputBehind => InputCoverage == InputCoverageMode.BlockBehind
            || InputCoverage == InputCoverageMode.Default && TakeFocus
            && (Layer == Layer.Popup || CoverageMode == CoverageMode.Hide);
        public CacheMode CacheMode { get; }
        public bool AllowMultiple { get; }
        public int CacheCapacity { get; }
        public float CacheDuration { get; }
        public ITransitionProvider EnterTransitionProvider { get; }
        public ITransitionProvider ExitTransitionProvider { get; }
        public RouteDependency[] Dependencies { get; }

        /// <summary>返回独立配置副本，原路由配置保持不变。</summary>
        public RoutePolicy WithFocus(bool takeFocus)
        {
            var copy = (RoutePolicy)MemberwiseClone();
            copy.TakeFocus = takeFocus;
            return copy;
        }

        /// <summary>返回使用指定指针覆盖策略的配置副本。</summary>
        public RoutePolicy WithInputCoverage(InputCoverageMode inputCoverage)
        {
            var copy = (RoutePolicy)MemberwiseClone();
            copy.InputCoverage = inputCoverage;
            return copy;
        }

        public RoutePolicy(
            Layer layer = Layer.Panel,
            HistoryMode historyMode = HistoryMode.Stack,
            CoverageMode coverageMode = CoverageMode.KeepVisible,
            CacheMode cacheMode = CacheMode.None,
            bool allowMultiple = false,
            int cacheCapacity = 1,
            float cacheDuration = 0f,
            ITransitionProvider enterTransitionProvider = null,
            ITransitionProvider exitTransitionProvider = null,
            RouteDependency[] dependencies = null)
        {
            // 即使不启用缓存也保持容量合法，避免切换 CacheMode 后出现隐式无效配置。
            if (cacheCapacity < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(cacheCapacity));
            }

            if (cacheMode == CacheMode.Timed && cacheDuration <= 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(cacheDuration), "Timed caching requires a positive duration.");
            }

            Layer = layer;
            HistoryMode = historyMode;
            CoverageMode = coverageMode;
            CacheMode = cacheMode;
            AllowMultiple = allowMultiple;
            CacheCapacity = cacheCapacity;
            CacheDuration = cacheDuration;
            EnterTransitionProvider = enterTransitionProvider;
            ExitTransitionProvider = exitTransitionProvider;
            Dependencies = dependencies ?? Array.Empty<RouteDependency>();
        }

        public bool Equals(RoutePolicy other)
        {
            if (ReferenceEquals(this, other))
            {
                return true;
            }
            if (other == null)
            {
                return false;
            }

            return Layer == other.Layer
                && HistoryMode == other.HistoryMode
                && CoverageMode == other.CoverageMode
                && InputCoverage == other.InputCoverage
                && TakeFocus == other.TakeFocus
                && CacheMode == other.CacheMode
                && AllowMultiple == other.AllowMultiple
                && CacheCapacity == other.CacheCapacity
                && CacheDuration.Equals(other.CacheDuration)
                && Equals(EnterTransitionProvider, other.EnterTransitionProvider)
                && Equals(ExitTransitionProvider, other.ExitTransitionProvider)
                && DependenciesEqual(Dependencies, other.Dependencies);
        }

        public override bool Equals(object obj) => Equals(obj as RoutePolicy);

        public override int GetHashCode()
        {
            var left = HashCode.Combine(
                Layer,
                HistoryMode,
                CoverageMode,
                InputCoverage,
                TakeFocus,
                CacheMode,
                AllowMultiple,
                CacheCapacity);
            var right = HashCode.Combine(
                CacheDuration,
                EnterTransitionProvider,
                ExitTransitionProvider,
                Dependencies.Length);
            return HashCode.Combine(left, right);
        }

        static bool DependenciesEqual(RouteDependency[] left, RouteDependency[] right)
        {
            if (ReferenceEquals(left, right))
            {
                return true;
            }
            if (left == null || right == null || left.Length != right.Length)
            {
                return false;
            }

            for (var i = 0; i < left.Length; i++)
            {
                var l = left[i];
                var r = right[i];
                if (ReferenceEquals(l, r))
                {
                    continue;
                }
                if (l == null || r == null || l.Timing != r.Timing)
                {
                    return false;
                }

                // 仅浅层比对目标路由标识，避免环依赖或嵌套 Settings 引发递归比较。
                var leftRoute = l.Route;
                var rightRoute = r.Route;
                if (ReferenceEquals(leftRoute, rightRoute))
                {
                    continue;
                }
                if (leftRoute == null
                    || rightRoute == null
                    || leftRoute.AssetKey != rightRoute.AssetKey
                    || leftRoute.ViewModelType != rightRoute.ViewModelType
                    || leftRoute.PresenterType != rightRoute.PresenterType)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
