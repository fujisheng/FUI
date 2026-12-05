using FUI.Binding;
using FUI.Transitions;

using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

using System;
using System.Collections.Generic;

namespace FUI.Rendering.UGUI
{
    /// <summary>
    /// 适用于UGUI的view基类
    /// </summary>
    [DisallowMultipleComponent]
    public partial class View :
        MonoBehaviour,
        IView,
        IViewPreparation,
        IViewUpdate,
        IViewInputFocus,
        IViewInputScope,
        IViewContentLifecycle,
        IExternalValueSynchronizationHost,
        IViewTransitionSource
    {
        /// <summary>
        /// 合并一次绑定与展示器启用过程中的更新，并在最外层结束时完成待同步的外部值刷新。
        /// </summary>
        sealed class UpdateScope : IDisposable
        {
            View owner;

            public UpdateScope(View owner)
            {
                this.owner = owner;
            }

            public void Dispose()
            {
                if (owner == null)
                {
                    return;
                }

                var current = owner;
                owner = null;
                current.EndUpdate();
            }
        }

        [SerializeField]
        Selectable initialFocusTarget;

        /// <summary>
        /// 资源加载器
        /// </summary>
        IAssetLoader assetLoader;
        IElement excludedElement;
        // 一个 View 汇总全部无法事件通知的外部值源，避免每个 Element 单独订阅 Canvas 回调。
        readonly List<IExternalValueSource> externalValueSources = new List<IExternalValueSource>();
        bool externalSyncSubscribed;
        bool initialized;
        bool releasing;
        bool destroyed;
        int updateDepth;
        bool pendingExternalSync;
        bool pendingFocusInput;
        int pendingLayer = int.MinValue;
        int pendingOrder = int.MinValue;
        bool? pendingVisible;
        bool? pendingInteractable;
        GameObject lastFocusedGameObject;
        PageInputRaycaster pageInput;

        public bool ExternalValueSynchronizationEnabled { get; set; }

        /// <summary>
        /// 获取或设置视图获得焦点时优先选中的默认控件。
        /// </summary>
        public Selectable InitialFocusTarget
        {
            get => initialFocusTarget;
            set => initialFocusTarget = value;
        }

        /// <summary>
        /// 获取或设置视图提供的入场过渡效果。
        /// </summary>
        public ITransition EnterTransition { get; set; }

        /// <summary>
        /// 获取或设置视图提供的退场过渡效果。
        /// </summary>
        public ITransition ExitTransition { get; set; }

        /// <inheritdoc />
        public bool IsContentAvailable => initialized && !releasing && this != null && gameObject != null;

        /// <inheritdoc />
        public event Action ContentUnavailable;

        /// <inheritdoc />
        public event Action ContentAvailable;

        #region IView
        string viewName;

        /// <summary>
        /// 界面名字
        /// </summary>
        string IView.Name
        {
            get
            {
                if (string.IsNullOrEmpty(viewName))
                {
                    viewName = Utility.RemoveCloneSuffix(gameObject.name);
                }
                return viewName;
            }
        }

        /// <summary>
        /// 层级属性
        /// </summary>
        public BindableProperty<int> Layer { get; private set; }

        /// <summary>
        /// 层级
        /// </summary>
        int IView.Layer
        {
            get { return Layer != null ? Layer.Value : pendingLayer; }
            set
            {
                pendingLayer = value;
                if (Layer != null)
                {
                    Layer.Value = value;
                }
            }
        }

        /// <summary>
        /// 顺序属性
        /// </summary>
        public BindableProperty<int> Order { get; private set; }

        /// <summary>
        /// 顺序
        /// </summary>
        int IView.Order
        {
            get { return Order != null ? Order.Value : pendingOrder; }
            set
            {
                pendingOrder = value;
                if (Order != null)
                {
                    Order.Value = value;
                }
            }
        }

        /// <summary>
        /// 可交互属性
        /// </summary>
        public BindableProperty<bool> Interactable { get; private set; }

        /// <summary>
        /// 可见性
        /// </summary>
        public BindableProperty<bool> Visible { get; private set; }

        /// <summary>
        /// 可见性
        /// </summary>
        bool IView.Visible
        {
            get { return Visible != null ? Visible.Value : (pendingVisible ?? IsVisible()); }
            set
            {
                pendingVisible = value;
                if (Visible != null)
                {
                    Visible.Value = value;
                }
                else if (this != null && gameObject != null)
                {
                    gameObject.SetActive(value);
                }
            }
        }

        /// <summary>
        /// 可交互性
        /// </summary>
        bool IView.Interactable
        {
            get { return Interactable != null ? Interactable.Value : (pendingInteractable ?? true); }
            set
            {
                pendingInteractable = value;
                if (Interactable != null)
                {
                    Interactable.Value = value;
                }
            }
        }

        /// <summary>
        /// 是否可见
        /// </summary>
        /// <returns></returns>
        protected virtual bool IsVisible()
        {
            return gameObject.activeSelf;
        }
        #endregion

        /// <summary>
        /// 设置可见性
        /// </summary>
        /// <param name="oldVisible">之前的值</param>
        /// <param name="visible">现在的值</param>
        protected virtual void SetVisible(bool oldVisible, bool visible)
        {
            if (this == null || this.gameObject == null)
            {
                return;
            }

            if (!visible)
            {
                RememberInputFocus();
            }

            this.gameObject.SetActive(visible);
            if (visible)
            {
                pageInput?.CancelCoveredInput();
                TryApplyInputFocus();
            }
        }

        /// <summary>
        /// 设置层级
        /// </summary>
        /// <param name="oldLayer">之前的值</param>
        /// <param name="layer">现在的值</param>
        protected virtual void SetLayer(int oldLayer, int layer)
        {
            UpdateSortingOrder();
        }

        /// <summary>
        /// 设置顺序
        /// </summary>
        /// <param name="oldOrder">之前的值</param>
        /// <param name="order">现在的值</param>
        protected virtual void SetOrder(int oldOrder, int order)
        {
            if (this == null || this.gameObject == null)
            {
                return;
            }

            UpdateSortingOrder();
        }

        /// <summary>
        /// 更新顺序
        /// </summary>
        void UpdateSortingOrder()
        {
            if (this == null || this.gameObject == null)
            {
                return;
            }

            if (gameObject.TryGetComponent<Canvas>(out var canvas))
            {
                // Layer 是层基准，Order 是层内顺序；独立 Canvas 不依赖 Transform 兄弟顺序。
                canvas.overrideSorting = true;
                canvas.sortingOrder = Layer.Value + Order.Value;
                pageInput?.CancelCoveredInput();
            }
        }

        /// <summary>
        /// 设置可交互属性
        /// </summary>
        /// <param name="oldInteractable">之前的值</param>
        /// <param name="interactable">现在的值</param>
        protected virtual void SetInteractable(bool oldInteractable, bool interactable)
        {
            if (this == null || this.gameObject == null)
            {
                return;
            }

            if (!interactable)
            {
                RememberInputFocus();
            }

            if (pageInput)
            {
                pageInput.SetInputEnabled(interactable);
            }
            else if (gameObject.TryGetComponent<CanvasGroup>(out var canvasGroup))
            {
                canvasGroup.blocksRaycasts = interactable;
            }

            if (interactable)
            {
                TryApplyInputFocus();
            }
        }

        void IViewInputScope.SetBlocksInputBehind(bool blocksInputBehind)
        {
            if (!pageInput)
            {
                var input = new GameObject("Page Input");
                input.transform.SetParent(transform, false);
                pageInput = input.AddComponent<PageInputRaycaster>();
                pageInput.Configure(this, blocksInputBehind);
            }
        }

        void IViewInputFocus.FocusInput()
        {
            if (destroyed || releasing || this == null || gameObject == null)
            {
                return;
            }

            pendingFocusInput = true;
            TryApplyInputFocus();
        }

        void RememberInputFocus()
        {
            if (this == null || gameObject == null)
            {
                return;
            }

            var eventSystem = EventSystem.current;
            if (eventSystem == null)
            {
                return;
            }

            var selected = eventSystem.currentSelectedGameObject;
            if (selected != null && selected.transform.IsChildOf(transform))
            {
                lastFocusedGameObject = selected;
            }
        }

        void TryApplyInputFocus()
        {
            if (!pendingFocusInput || !initialized || releasing || this == null || gameObject == null)
            {
                return;
            }

            if (Visible == null || !Visible.Value || Interactable == null || !Interactable.Value || !gameObject.activeInHierarchy)
            {
                return;
            }

            var eventSystem = EventSystem.current;
            if (eventSystem == null)
            {
                return;
            }

            var target = ResolveFocusTarget();
            if (target == null)
            {
                return;
            }

            if (eventSystem.currentSelectedGameObject != target)
            {
                eventSystem.SetSelectedGameObject(target);
            }

            pendingFocusInput = false;
        }

        GameObject ResolveFocusTarget()
        {
            if (lastFocusedGameObject != null
                && lastFocusedGameObject.activeInHierarchy
                && lastFocusedGameObject.transform.IsChildOf(transform)
                && IsSelectableTargetAvailable(lastFocusedGameObject))
            {
                return lastFocusedGameObject;
            }

            if (initialFocusTarget != null
                && initialFocusTarget.IsActive()
                && initialFocusTarget.IsInteractable()
                && initialFocusTarget.transform.IsChildOf(transform))
            {
                return initialFocusTarget.gameObject;
            }

            var selectables = gameObject.GetComponentsInChildren<Selectable>(false);
            GameObject fallback = null;
            for (var index = 0; index < selectables.Length; index++)
            {
                var selectable = selectables[index];
                if (selectable == null || !selectable.IsActive() || !selectable.IsInteractable())
                {
                    continue;
                }

                if (selectable.navigation.mode != UnityEngine.UI.Navigation.Mode.None)
                {
                    return selectable.gameObject;
                }

                fallback ??= selectable.gameObject;
            }

            return fallback;
        }

        static bool IsSelectableTargetAvailable(GameObject candidate)
        {
            if (!candidate.TryGetComponent<Selectable>(out var selectable))
            {
                return true;
            }

            return selectable.IsActive() && selectable.IsInteractable();
        }

        /// <summary>
        /// 设置资源加载器
        /// </summary>
        /// <param name="assetLoader">资源加载器</param>
        protected virtual void SetAssetLoader(IAssetLoader assetLoader)
        {
            this.assetLoader = assetLoader;
        }

        void IViewPreparation.PrepareForBinding()
        {
            ((IView)this).Initialize();
        }

        IDisposable IViewUpdate.BeginUpdate()
        {
            updateDepth++;
            return new UpdateScope(this);
        }

        void EndUpdate()
        {
            if (updateDepth <= 0)
            {
                return;
            }

            updateDepth--;
            if (updateDepth == 0 && pendingExternalSync)
            {
                pendingExternalSync = false;
                SynchronizeExternalValues();
            }
        }

        /// <summary>
        /// 初始化View
        /// </summary>
        void IView.Initialize()
        {
            if (destroyed)
            {
                throw new ObjectDisposedException(nameof(View));
            }

            if (initialized || releasing)
            {
                return;
            }

            Layer = new BindableProperty<int>(pendingLayer, SetLayer);
            Visible = new BindableProperty<bool>(pendingVisible ?? IsVisible(), SetVisible);
            Order = new BindableProperty<int>(pendingOrder, SetOrder);
            Interactable = new BindableProperty<bool>(pendingInteractable ?? true, SetInteractable);
            try
            {
                InitializeElements();
                initialized = true;
                if (pendingLayer != int.MinValue || pendingOrder != int.MinValue)
                {
                    UpdateSortingOrder();
                }

                if (pendingInteractable.HasValue && !pendingInteractable.Value)
                {
                    SetInteractable(true, false);
                }

                TryApplyInputFocus();
                ContentAvailable?.Invoke();
            }
            catch
            {
                Release();
                throw;
            }
        }

        /// <summary>
        /// 销毁View
        /// </summary>
        void IView.Destroy()
        {
            if (destroyed || releasing || this == null || gameObject == null)
            {
                return;
            }

            destroyed = true;
            var currentAssetLoader = assetLoader;
            if (initialized)
            {
                Release();
            }
            else
            {
                assetLoader = null;
                excludedElement = null;
            }

            ContentUnavailable = null;
            ContentAvailable = null;
            currentAssetLoader?.DestroyGameObject(gameObject);
            currentAssetLoader?.Release();
        }

        void OnDestroy()
        {
            destroyed = true;
            if (initialized && !releasing)
            {
                Release();
            }
            ContentUnavailable = null;
            ContentAvailable = null;
        }

        /// <summary>
        /// 释放视图
        /// </summary>
        internal virtual void Release()
        {
            if (!initialized && !releasing)
            {
                return;
            }

            var wasAvailable = initialized && !releasing;
            releasing = true;
            try
            {
                if (wasAvailable)
                {
                    ContentUnavailable?.Invoke();
                }

                if (pageInput)
                {
                    pageInput.SetInputEnabled(false);
                }
                ClearExternalValueSources();
                RemoveAllElements();

                Visible?.Dispose();
                Layer?.Dispose();
                Order?.Dispose();
                Interactable?.Dispose();

                assetLoader = null;
                excludedElement = null;
                lastFocusedGameObject = null;
                pendingFocusInput = false;
                pendingExternalSync = false;
                pendingLayer = int.MinValue;
                pendingOrder = int.MinValue;
                pendingVisible = null;
                pendingInteractable = null;
                updateDepth = 0;
                EnterTransition = null;
                ExitTransition = null;
                initialized = false;
            }
            finally
            {
                releasing = false;
            }
        }

        public void SetExternalValueSources(IReadOnlyList<IExternalValueSource> sources)
        {
            if (sources == null)
            {
                return;
            }

            for (var index = 0; index < sources.Count; index++)
            {
                var source = sources[index];
                if (source != null && !externalValueSources.Contains(source))
                {
                    externalValueSources.Add(source);
                }
            }
            // 没有外部值源的页面不注册空闲 Canvas 回调。
            if (externalValueSources.Count > 0 && !externalSyncSubscribed)
            {
                Canvas.willRenderCanvases += SynchronizeExternalValues;
                externalSyncSubscribed = true;
            }
        }

        public void ClearExternalValueSources()
        {
            if (externalSyncSubscribed)
            {
                Canvas.willRenderCanvases -= SynchronizeExternalValues;
                externalSyncSubscribed = false;
            }
            externalValueSources.Clear();
        }

        void SynchronizeExternalValues()
        {
            // Covered、Cached、Unbound 页面通过该开关停止轮询；inactive 是额外保护。
            if (!initialized || releasing || !ExternalValueSynchronizationEnabled || this == null || gameObject == null || !gameObject.activeInHierarchy)
            {
                return;
            }

            if (updateDepth > 0)
            {
                pendingExternalSync = true;
                return;
            }

            for (var index = 0; index < externalValueSources.Count; index++)
            {
                externalValueSources[index].SynchronizeExternalValues();
            }
        }
    }
}
