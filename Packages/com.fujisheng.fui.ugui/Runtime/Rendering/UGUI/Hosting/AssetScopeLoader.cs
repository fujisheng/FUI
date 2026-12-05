using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FUI.Resources;
using UnityEngine;

namespace FUI.Rendering.UGUI
{
    /// <summary>
    /// 将页面级 <see cref="IAssetScope"/> 适配为 UGUI 使用的 <see cref="ILeaseAssetLoader"/>，并隔离派生租约的释放边界。
    /// </summary>
    public sealed class AssetScopeLoader : ILeaseAssetLoader
    {
        readonly IAssetScope scope;
        readonly List<IDisposable> trackedLeases = new List<IDisposable>();
        readonly Dictionary<GameObject, IDisposable> instanceLeases = new Dictionary<GameObject, IDisposable>();
        bool released;

        /// <summary>
        /// 使用指定资源作用域初始化加载器；释放本加载器时不会销毁外部传入的 <paramref name="scope"/>。
        /// </summary>
        public AssetScopeLoader(IAssetScope scope)
        {
            this.scope = scope ?? throw new ArgumentNullException(nameof(scope));
        }

        /// <inheritdoc />
        public T Load<T>(string path) where T : UnityEngine.Object
        {
            EnsureActive();
            var lease = scope.Load<T>(path);
            if (lease == null)
            {
                return null;
            }

            trackedLeases.Add(lease);
            return lease.Value;
        }

        /// <inheritdoc />
        public async ValueTask<T> LoadAsync<T>(string path, CancellationToken? cancellationToken = null) where T : UnityEngine.Object
        {
            EnsureActive();
            var token = cancellationToken ?? CancellationToken.None;
            var lease = await scope.LoadAsync<T>(path, token);
            if (released || token.IsCancellationRequested)
            {
                lease?.Dispose();
                if (released)
                {
                    throw new ObjectDisposedException(nameof(AssetScopeLoader));
                }
                token.ThrowIfCancellationRequested();
            }

            if (lease == null)
            {
                return null;
            }

            trackedLeases.Add(lease);
            return lease.Value;
        }

        /// <inheritdoc />
        public GameObject CreateGameObject(string path)
        {
            EnsureActive();
            var lease = scope.Instantiate<GameObject>(path);
            if (lease == null)
            {
                return null;
            }

            trackedLeases.Add(lease);
            var instance = lease.Value;
            if (instance != null)
            {
                instanceLeases[instance] = lease;
            }

            return instance;
        }

        /// <inheritdoc />
        public async ValueTask<GameObject> CreateGameObjectAsync(string path, CancellationToken? cancellationToken = null)
        {
            EnsureActive();
            var token = cancellationToken ?? CancellationToken.None;
            var lease = await scope.InstantiateAsync<GameObject>(path, token);
            if (released || token.IsCancellationRequested)
            {
                lease?.Dispose();
                if (released)
                {
                    throw new ObjectDisposedException(nameof(AssetScopeLoader));
                }
                token.ThrowIfCancellationRequested();
            }

            if (lease == null)
            {
                return null;
            }

            trackedLeases.Add(lease);
            var instance = lease.Value;
            if (instance != null)
            {
                instanceLeases[instance] = lease;
            }

            return instance;
        }

        /// <inheritdoc />
        public IAssetLease<T> LoadLease<T>(string path) where T : UnityEngine.Object
        {
            EnsureActive();
            // 租约所有权直接交给调用方自行替换或释放，仍受底层 scope 兜底保护。
            return scope.Load<T>(path);
        }

        /// <inheritdoc />
        public IAssetLease<GameObject> InstantiateLease(string path)
        {
            EnsureActive();
            // 实例租约由调用方直接持有并控制销毁时机。
            return scope.Instantiate<GameObject>(path);
        }

        /// <inheritdoc />
        public void DestroyGameObject(GameObject gameObject)
        {
            if (gameObject == null)
            {
                return;
            }

            if (instanceLeases.TryGetValue(gameObject, out var lease))
            {
                instanceLeases.Remove(gameObject);
                trackedLeases.Remove(lease);
                lease.Dispose();
                return;
            }

            DestroyUnityObject(gameObject);
        }

        /// <inheritdoc />
        public void Release()
        {
            if (released)
            {
                return;
            }

            released = true;
            for (var index = trackedLeases.Count - 1; index >= 0; index--)
            {
                trackedLeases[index]?.Dispose();
            }

            trackedLeases.Clear();
            instanceLeases.Clear();
        }

        void EnsureActive()
        {
            if (released)
            {
                throw new ObjectDisposedException(nameof(AssetScopeLoader));
            }
        }

        static void DestroyUnityObject(UnityEngine.Object target)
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
}
