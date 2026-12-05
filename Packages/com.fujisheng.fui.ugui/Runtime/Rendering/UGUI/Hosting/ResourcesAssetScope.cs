using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using FUI.Resources;
using UnityEngine;

namespace FUI.Rendering.UGUI
{
    /// <summary>
    /// 基于 Unity <see cref="Resources"/> 的页面级资源作用域，统一管理动态加载与实例化租约的生命周期。
    /// </summary>
    public sealed class ResourcesAssetScope : IAssetScope
    {
        /// <summary>
        /// 内部幂等资源租约包装。
        /// </summary>
        sealed class ScopeLease<T> : IAssetLease<T>
        {
            readonly Action<T> release;
            T value;
            bool disposed;

            public ScopeLease(T value, Action<T> release = null)
            {
                this.value = value;
                this.release = release;
            }

            public T Value => disposed ? default : value;

            public void Dispose()
            {
                if (disposed)
                {
                    return;
                }

                disposed = true;
                var current = value;
                value = default;
                release?.Invoke(current);
            }
        }

        readonly string pathPrefix;
        readonly Func<string, Type, string> pathResolver;
        readonly LinkedList<IDisposable> leases = new LinkedList<IDisposable>();
        readonly Dictionary<string, UnityEngine.Object> loadedAssets = new Dictionary<string, UnityEngine.Object>();
        bool disposed;

        /// <summary>
        /// 使用可选路径前缀与路径解析委托创建资源作用域。
        /// </summary>
        public ResourcesAssetScope(string pathPrefix = null, Func<string, Type, string> pathResolver = null)
        {
            this.pathPrefix = string.IsNullOrWhiteSpace(pathPrefix) ? null : pathPrefix.Trim('/').Replace('\\', '/');
            this.pathResolver = pathResolver;
        }

        /// <inheritdoc />
        public IAssetLease<T> Load<T>(string key)
        {
            EnsureAlive();
            ValidateUnityObjectType<T>();

            var normalizedPath = NormalizePath<T>(key);
            var cacheKey = BuildCacheKey<T>(normalizedPath);
            if (!loadedAssets.TryGetValue(cacheKey, out var loaded))
            {
                loaded = UnityEngine.Resources.Load(normalizedPath, typeof(T));
                if (loaded != null)
                {
                    loadedAssets.Add(cacheKey, loaded);
                }
            }

            return TrackLease((T)(object)loaded);
        }

        /// <inheritdoc />
        public ValueTask<IAssetLease<T>> LoadAsync<T>(string key, CancellationToken token)
        {
            EnsureAlive();
            if (token.IsCancellationRequested)
            {
                return new ValueTask<IAssetLease<T>>(Task.FromCanceled<IAssetLease<T>>(token));
            }

            ValidateUnityObjectType<T>();
            var normalizedPath = NormalizePath<T>(key);
            var cacheKey = BuildCacheKey<T>(normalizedPath);
            if (loadedAssets.TryGetValue(cacheKey, out var cached))
            {
                return new ValueTask<IAssetLease<T>>(TrackLease((T)(object)cached));
            }

            return LoadAsyncInternal<T>(normalizedPath, cacheKey, token);
        }

        /// <inheritdoc />
        public IAssetLease<T> Instantiate<T>(string key)
        {
            if (typeof(T) != typeof(GameObject))
            {
                throw new NotSupportedException($"ResourcesAssetScope can only instantiate GameObject, got '{typeof(T).FullName}'.");
            }

            EnsureAlive();
            var prefabLease = Load<GameObject>(key);
            try
            {
                var prefab = prefabLease.Value;
                if (prefab == null)
                {
                    throw new InvalidOperationException($"ResourcesAssetScope could not find prefab '{key}'.");
                }

                var instance = UnityEngine.Object.Instantiate(prefab);
                return (IAssetLease<T>)(object)TrackLease(instance, DestroyInstance);
            }
            catch
            {
                prefabLease.Dispose();
                throw;
            }
        }

        /// <inheritdoc />
        public async ValueTask<IAssetLease<T>> InstantiateAsync<T>(string key, CancellationToken token)
        {
            if (typeof(T) != typeof(GameObject))
            {
                throw new NotSupportedException($"ResourcesAssetScope can only instantiate GameObject, got '{typeof(T).FullName}'.");
            }

            EnsureAlive();
            var prefabLease = await LoadAsync<GameObject>(key, token);
            try
            {
                token.ThrowIfCancellationRequested();
                EnsureAlive();

                var prefab = prefabLease.Value;
                if (prefab == null)
                {
                    throw new InvalidOperationException($"ResourcesAssetScope could not find prefab '{key}'.");
                }

                var instance = UnityEngine.Object.Instantiate(prefab);
                return (IAssetLease<T>)(object)TrackLease(instance, DestroyInstance);
            }
            catch
            {
                prefabLease.Dispose();
                throw;
            }
        }

        internal bool IsPrepared<T>(string key)
        {
            EnsureAlive();
            var cacheKey = BuildCacheKey<T>(NormalizePath<T>(key));
            return loadedAssets.TryGetValue(cacheKey, out var asset) && asset != null;
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            // 实例可能引用前置加载的资源，按创建逆序兜底释放全部租约。
            for (var node = leases.Last; node != null; node = node.Previous)
            {
                node.Value.Dispose();
            }

            leases.Clear();
            loadedAssets.Clear();
        }

        async ValueTask<IAssetLease<T>> LoadAsyncInternal<T>(string normalizedPath, string cacheKey, CancellationToken token)
        {
            var request = UnityEngine.Resources.LoadAsync(normalizedPath, typeof(T));
            var completion = new TaskCompletionSource<UnityEngine.Object>();

            void OnCompleted(AsyncOperation _)
            {
                completion.TrySetResult(request.asset);
            }

            request.completed += OnCompleted;
            if (request.isDone)
            {
                request.completed -= OnCompleted;
                completion.TrySetResult(request.asset);
            }

            CancellationTokenRegistration registration = default;
            if (token.CanBeCanceled)
            {
                registration = token.Register(() => completion.TrySetCanceled(token));
            }

            UnityEngine.Object asset;
            try
            {
                asset = await completion.Task;
            }
            finally
            {
                request.completed -= OnCompleted;
                registration.Dispose();
            }

            EnsureAlive();
            token.ThrowIfCancellationRequested();
            if (asset != null)
            {
                loadedAssets[cacheKey] = asset;
            }

            return TrackLease((T)(object)asset);
        }

        IAssetLease<T> TrackLease<T>(T value, Action<T> release = null)
        {
            LinkedListNode<IDisposable> node = null;
            var lease = new ScopeLease<T>(value, item =>
            {
                try
                {
                    release?.Invoke(item);
                }
                finally
                {
                    if (!disposed && node != null && node.List == leases)
                    {
                        leases.Remove(node);
                    }
                }
            });
            node = leases.AddLast(lease);
            return lease;
        }

        string NormalizePath<T>(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                throw new ArgumentException("Asset key cannot be empty.", nameof(key));
            }

            var resolved = pathResolver != null ? pathResolver(key, typeof(T)) : key;
            if (string.IsNullOrWhiteSpace(resolved))
            {
                throw new ArgumentException("Resolved asset key cannot be empty.", nameof(key));
            }

            resolved = resolved.Trim().Replace('\\', '/').TrimStart('/');
            if (Path.HasExtension(resolved))
            {
                resolved = Path.ChangeExtension(resolved, null);
            }

            if (!string.IsNullOrEmpty(pathPrefix))
            {
                return $"{pathPrefix}/{resolved}";
            }

            return resolved;
        }

        static string BuildCacheKey<T>(string normalizedPath)
        {
            return $"{typeof(T).FullName}|{normalizedPath}";
        }

        static void ValidateUnityObjectType<T>()
        {
            if (!typeof(UnityEngine.Object).IsAssignableFrom(typeof(T)))
            {
                throw new InvalidOperationException($"ResourcesAssetScope does not support type '{typeof(T).FullName}'.");
            }
        }

        static void DestroyInstance(GameObject instance)
        {
            if (instance == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                UnityEngine.Object.Destroy(instance);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(instance);
            }
        }

        void EnsureAlive()
        {
            if (disposed)
            {
                throw new ObjectDisposedException(nameof(ResourcesAssetScope));
            }
        }
    }
}
