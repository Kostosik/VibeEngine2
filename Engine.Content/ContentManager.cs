using Engine.Content.Assets;
using Engine.Content.Loading;
using Engine.Core.Assets;

namespace Engine.Content;

public sealed class ContentManager :
    IContentManager,
    IContentLoadContext,
    IDisposable
{
    private readonly IAssetSource _source;
    private readonly IContentCatalog _catalog;
    private readonly IContentLoaderRegistry _loaders;

    private readonly Dictionary<
        Type,
        Dictionary<AssetPath, ContentEntry>> _cache =
        new();

    private readonly Dictionary<
    AssetPath,
    HashSet<ContentKey>> _sourceDependents =
    new();

    private readonly object _cacheSync =
    new();

    private readonly Dictionary<ContentKey, InFlightLoad> _inFlightLoads = new();

    private readonly Dictionary<ContentKey,Dictionary<ContentKey, int>> _activeDependencyWaits =new();

    private readonly Dictionary<ContentKey, int> _pendingLoadRequests = new();

    private readonly AsyncLocal<ContentLoadFrame?> _currentLoadingFrame = new();

    private enum LifecycleState
    {
        Active,
        ShuttingDown,
        Disposed
    }

    private volatile LifecycleState _state =
        LifecycleState.Active;
    private int _activeOperations;
    public ContentManager(
        IAssetSource source,
        IContentCatalog catalog,
        IContentLoaderRegistry loaders)
    {
        ArgumentNullException.ThrowIfNull(
            source);

        ArgumentNullException.ThrowIfNull(
            catalog);

        ArgumentNullException.ThrowIfNull(
            loaders);

        _source =
            source;

        _catalog =
            catalog;

        _loaders =
            loaders;
    }

    public void Register<T>(
        IContentLoader<T> loader)
        where T : class
    {
        using var operationScope = new OperationScope(this);

        _loaders.Register(
            loader);
    }

    public T Load<T>(
        AssetPath path)
        where T : class
    {
        using var operationScope = new OperationScope(this);

        return LoadInternal<T>(
            path,
            owner: null);
    }

    public bool IsLoaded<T>(
        AssetPath path)
        where T : class
    {
        using var operationScope = new OperationScope(this);

        lock (_cacheSync)
        {
            return _cache.TryGetValue(
                       typeof(T),
                       out var typeCache) &&
                   typeCache.ContainsKey(
                       path);
        }
    }

    public ReadOnlyMemory<byte> ReadBytes(
        AssetPath path)
    {
        using var operationScope = new OperationScope(this);

        return _source.Load(
            path);
    }

    public bool Unload<T>(
    AssetPath path)
    where T : class
    {
        using var operationScope = new OperationScope(this);

        var disposables = new List<IDisposable>();

        lock (_cacheSync)
        {
            EnsureNotDisposed();

            if (!_cache.TryGetValue(
                    typeof(T),
                    out var typeCache) ||
                !typeCache.TryGetValue(
                    path,
                    out var entry))
            {
                return false;
            }

            if (entry.ExternalReferences <= 0)
            {
                return false;
            }

            entry.ExternalReferences--;

            var key = new ContentKey(
                typeof(T),
                path);

            RemoveEntryLocked(
                key,
                entry,
                disposables);
        }

        DisposeResources(disposables);

        return true;
    }

    public void ClearCache()
    {
        using var operationScope = new OperationScope(this);

        lock (_cacheSync)
        {
            EnsureNotDisposed();
            ClearCacheCore();
        }
    }

    private void ClearCacheCore()
    {
        foreach (var typeCache in _cache.Values)
        {
            foreach (var entry in typeCache.Values)
            {
                if (entry.Asset is IDisposable disposable)
                {
                    disposable.Dispose();
                }
            }
        }

        _cache.Clear();
        _sourceDependents.Clear();
    }

    public void Dispose()
    {
        lock (_cacheSync)
        {
            if (_state != LifecycleState.Active)
            {
                return;
            }

            _state = LifecycleState.ShuttingDown;

            try
            {
                ClearCacheCore();

                _loaders.Clear();
            }
            finally
            {
                _state = LifecycleState.Disposed;
            }
        }
    }

    T IContentLoadContext.Load<T>(
        AssetPath path)
    {
        using var operationScope = new OperationScope(this);

        var frame =
            GetCurrentLoadingFrame();

        if (frame is null)
        {
            throw new InvalidOperationException(
                "Content dependencies can only be loaded from an active content loader.");
        }

        return LoadInternal<T>(
            path,
            frame.Key);
    }

    private T LoadInternal<T>(
    AssetPath path,
    ContentKey? owner)
    where T : class
    {
        EnsureNotDisposed();

        if (!_catalog.TryGet(path, out var contentAsset) ||
            contentAsset is null)
        {
            throw new FileNotFoundException(
                $"Content asset '{path}' is not registered.");
        }

        var key = new ContentKey(typeof(T), path);

        if (IsLoading(key))
        {
            throw new InvalidOperationException(
                $"Cyclic content dependency detected for " +
                $"'{typeof(T).Name}' at '{path}'.");
        }

        InFlightLoad operation;
        bool isNew;

        lock (_cacheSync)
        {
            EnsureNotDisposed();

            if (_cache.TryGetValue(typeof(T), out var typeCache) &&
                typeCache.TryGetValue(path, out var cached))
            {
                AcquireReference(owner, key, cached);

                return (T)cached.Asset;
            }

            if (owner.HasValue)
            {
                AddDependencyWaitLocked(
                    owner.Value,
                    key);
            }

            operation = GetOrCreateInFlightLoadLocked(
                key,
                out isNew);

            AddPendingLoadRequestLocked(key);
        }

        try
        {
            if (isNew)
            {
                try
                {
                    if (!_loaders.TryGet<T>(
                            contentAsset,
                            out var loader))
                    {
                        throw new InvalidOperationException(
                            $"No content loader is registered for " +
                            $"asset '{path}' as '{typeof(T).Name}'.");
                    }

                    ExecuteLoad(
                        path,
                        key,
                        loader!,
                        operation);
                }
                catch (Exception exception)
                {
                    operation.Completion.TrySetException(exception);
                    throw;
                }
            }
            else if (!operation.Task.IsCompleted)
            {
                throw new InvalidOperationException(
                    $"Content asset '{path}' is currently being loaded. " +
                    "Use LoadAsync to await its completion.");
            }

            var entry = operation.Task
                .GetAwaiter()
                .GetResult();

            AcquireReference(owner, key, entry);

            return (T)entry.Asset;
        }
        finally
        {
            ReleasePendingLoadRequest(key, owner);
        }
    }

    private void AcquireReference(
    ContentKey? owner,
    ContentKey key,
    ContentEntry entry)
    {
        lock (_cacheSync)
        {
            EnsureNotDisposed();
            if (!_cache.TryGetValue(
                    key.Type,
                    out var typeCache) ||
                !typeCache.TryGetValue(
                    key.Path,
                    out var cached) ||
                !ReferenceEquals(cached, entry))
            {
                throw new InvalidOperationException(
                    $"Content asset '{key.Path}' is no longer cached.");
            }
            if (owner.HasValue)
            {
                RegisterDependency(
                    owner.Value,
                    key,
                    entry);
            }
            else
            {
                entry.ExternalReferences++;
            }
        }
    }

    private void RegisterDependency(
    ContentKey owner,
    ContentKey dependency,
    ContentEntry dependencyEntry)
    {
        var ownerFrame = FindLoadingFrame(owner);

        if (ownerFrame is null)
        {
            throw new InvalidOperationException(
                "Content dependency owner is not currently loading.");
        }

        lock (_cacheSync)
        {
            EnsureFrameOpenLocked(ownerFrame);
            if (!ownerFrame.Dependencies.Add(dependency))
            {
                return;
            }

            dependencyEntry.DependencyReferences++;
        }
    }

    private void ReleaseDependencyLocked(
    ContentKey dependency,
    List<IDisposable> disposables)
    {
        if (!_cache.TryGetValue(
                dependency.Type,
                out var typeCache) ||
            !typeCache.TryGetValue(
                dependency.Path,
                out var entry))
        {
            return;
        }

        if (entry.DependencyReferences <= 0)
        {
            return;
        }

        entry.DependencyReferences--;

        RemoveEntryLocked(
            dependency,
            entry,
            disposables);
    }

    private void ReleaseDependency(
        ContentKey dependency)
    {
        var disposables = new List<IDisposable>();

        lock (_cacheSync)
        {
            ReleaseDependencyLocked(
                dependency,
                disposables);
        }

        DisposeResources(disposables);
    }
    private static void DisposeResources(
    List<IDisposable> disposables)
    {
        List<Exception>? errors = null;

        foreach (var disposable in disposables)
        {
            try
            {
                disposable.Dispose();
            }
            catch (Exception exception)
            {
                errors ??= new List<Exception>();
                errors.Add(exception);
            }
        }

        if (errors is not null)
        {
            throw new AggregateException(
                "One or more content resources failed to dispose.",
                errors);
        }
    }
    private void RemoveEntryLocked(
    ContentKey key,
    ContentEntry entry,
    List<IDisposable> disposables)
    {
        if (!_cache.TryGetValue(
                key.Type,
                out var typeCache) ||
            !typeCache.TryGetValue(
                key.Path,
                out var cached) ||
            !ReferenceEquals(cached, entry))
        {
            return;
        }

        if (!CanRemoveEntryLocked(key, entry))
        {
            return;
        }

        typeCache.Remove(key.Path);

        UnregisterSourceDependenciesLocked(
            key,
            entry);

        if (typeCache.Count == 0)
        {
            _cache.Remove(key.Type);
        }

        if (entry.Asset is IDisposable disposable)
        {
            disposables.Add(disposable);
        }

        foreach (var dependency in entry.Dependencies)
        {
            ReleaseDependencyLocked(
                dependency,
                disposables);
        }
    }

    private bool IsLoading(ContentKey key)
    {
        return FindLoadingFrame(key) is not null;
    }

    private static bool HasReferences(
        ContentEntry entry)
    {
        return entry.ExternalReferences > 0 ||
               entry.DependencyReferences > 0;
    }

    private bool CanRemoveEntryLocked(
    ContentKey key,
    ContentEntry entry)
    {
        if (HasReferences(entry))
        {
            return false;
        }

        if (_pendingLoadRequests.TryGetValue(
                key,
                out var pendingCount) &&
            pendingCount > 0)
        {
            return false;
        }

        if (_inFlightLoads.TryGetValue(
                key,
                out var operation) &&
            !operation.Task.IsCompleted)
        {
            return false;
        }

        return true;
    }

    private void BeginOperation()
    {
        lock (_cacheSync)
        {
            EnsureNotDisposed();

            _activeOperations++;
        }
    }

    private void EndOperation()
    {
        lock (_cacheSync)
        {
            _activeOperations--;
        }
    }

    private void EnsureNotDisposed()
    {
        ObjectDisposedException.ThrowIf(
            _state != LifecycleState.Active,
            this);
    }

    private readonly record struct ContentKey(
        Type Type,
        AssetPath Path);

    private sealed class ContentLoadFrame
    {
        public ContentLoadFrame(
            ContentKey key,
            ContentLoadFrame? parent)
        {
            Key = key;
            Parent = parent;
        }
        public bool IsClosed { get; set; }
        public ContentKey Key { get; }

        public ContentLoadFrame? Parent { get; }

        public HashSet<AssetPath> SourceDependencies { get; } =
            new();

        public HashSet<ContentKey> Dependencies { get; } =
            new();


    }
    private static void EnsureFrameOpenLocked(
    ContentLoadFrame frame)
    {
        if (frame.IsClosed)
        {
            throw new InvalidOperationException(
                "The content loader has already completed.");
        }
    }
    public T Reload<T>(
    AssetPath path)
    where T : class
    {
        using var operationScope = new OperationScope(this);

        var key = new ContentKey(
            typeof(T),
            path);

        ContentEntry? existing;

        lock (_cacheSync)
        {
            if (!_cache.TryGetValue(
                    typeof(T),
                    out var typeCache) ||
                !typeCache.TryGetValue(
                    path,
                    out existing))
            {
                existing = null;
            }
        }

        if (existing is null)
        {
            return Load<T>(path);
        }

        if (IsLoading(key))
        {
            throw new InvalidOperationException(
                $"Content asset '{path}' is already being loaded.");
        }

        lock (_cacheSync)
        {
            if (_inFlightLoads.ContainsKey(key))
            {
                throw new InvalidOperationException(
                    $"Content asset '{path}' is currently being loaded asynchronously.");
            }
            if (existing.ExternalReferences != 1)
            {
                throw new InvalidOperationException(
                    $"Content asset '{path}' cannot be reloaded while " +
                    $"it has {existing.ExternalReferences} external references.");
            }

            if (existing.DependencyReferences != 0)
            {
                throw new InvalidOperationException(
                    $"Content asset '{path}' cannot be reloaded while " +
                    "other content assets depend on it.");
            }
        }

        if (!_catalog.TryGet(path, out var contentAsset) ||
            contentAsset is null)
        {
            throw new FileNotFoundException(
                $"Content asset '{path}' is not registered.");
        }

        if (!_loaders.TryGet<T>(
                contentAsset,
                out var loader))
        {
            throw new InvalidOperationException(
                $"No content loader is registered for asset '{path}' as '{typeof(T).Name}'.");
        }

        // Загружаем замену отдельно, не трогая текущий кеш.
        var replacement = LoadDetached(
            path,
            key,
            loader!);

        try
        {
            lock (_cacheSync)
            {
                EnsureNotDisposed();

                if (!_cache.TryGetValue(
                        typeof(T),
                        out var typeCache) ||
                    !typeCache.TryGetValue(
                        path,
                        out var current) ||
                    !ReferenceEquals(current, existing))
                {
                    throw new InvalidOperationException(
                        $"Content asset '{path}' changed while it was being reloaded.");
                }

                // Пока шла загрузка, другие потребители могли
                // получить старый ресурс. В таком случае не заменяем его.
                if (existing.ExternalReferences != 1 ||
                    existing.DependencyReferences != 0)
                {
                    throw new InvalidOperationException(
                        $"Content asset '{path}' acquired additional references while reloading.");
                }

                UnregisterSourceDependenciesLocked(key,existing);

                typeCache[path] = replacement;

                RegisterSourceDependenciesLocked(key,replacement);
            }
        }
        catch
        {
            DisposeDetachedEntry(replacement);
            throw;
        }

        // Новый ресурс уже находится в кеше — теперь можно освободить старый.
        DisposeDetachedEntry(existing);

        return (T)replacement.Asset;
    }

    private ContentEntry LoadDetached<T>(
    AssetPath path,
    ContentKey key,
    IContentLoader<T> loader)
    where T : class
    {
        var previousFrame = _currentLoadingFrame.Value;

        var frame = new ContentLoadFrame(
            key,
            previousFrame);

        _currentLoadingFrame.Value = frame;
        T? asset = null;
        try
        {
            asset = loader.Load(path, this);

            ArgumentNullException.ThrowIfNull(asset);

            // Новый ресурс ещё не добавлен в кеш.
            return CreateContentEntry(
                asset,
                1,
                frame);
        }
        catch (Exception loadException)
        {
            try
            {
                CleanupFailedLoad(frame, asset);
            }
            catch (Exception cleanupException)
            {
                throw new AggregateException(
                    loadException,
                    cleanupException);
            }

            throw;
        }
        finally
        {
            _currentLoadingFrame.Value = previousFrame;
        }
    }

    private ContentKey[] GetDependencySnapshot(
        ContentLoadFrame frame)
    {
        lock (_cacheSync)
        {
            frame.IsClosed = true;

            return frame.Dependencies.ToArray();
        }
    }

    private void DisposeDetachedEntry(
        ContentEntry entry)
    {
        var disposables = new List<IDisposable>();

        if (entry.Asset is IDisposable disposable)
        {
            disposables.Add(disposable);
        }

        lock (_cacheSync)
        {
            foreach (var dependency in entry.Dependencies)
            {
                ReleaseDependencyLocked(
                    dependency,
                    disposables);
            }
        }

        DisposeResources(disposables);
    }

    private void CleanupFailedLoad(
    ContentLoadFrame frame,
    object? asset)
    {
        var disposables = new List<IDisposable>();

        if (asset is IDisposable disposable)
        {
            disposables.Add(disposable);
        }

        lock (_cacheSync)
        {
            frame.IsClosed = true;

            foreach (var dependency in frame.Dependencies)
            {
                ReleaseDependencyLocked(
                    dependency,
                    disposables);
            }
        }

        DisposeResources(disposables);
    }

    public async ValueTask<T> LoadAsync<T>(
        AssetPath path,
        CancellationToken cancellationToken = default)
        where T : class
    {
        using var operationScope = new OperationScope(this);

        cancellationToken.ThrowIfCancellationRequested();

        var owner =
            GetCurrentLoadingFrame()?.Key;

        return await LoadInternalAsync<T>(
            path,
            owner,
            cancellationToken);
    }

    public IReadOnlyList<ContentAssetReference>
    GetSourceDependents(AssetPath sourcePath)
    {
        using var operationScope = new OperationScope(this);

        lock (_cacheSync)
        {
            if (!_sourceDependents.TryGetValue(
                    sourcePath,
                    out var dependents))
            {
                return Array.Empty<ContentAssetReference>();
            }

            return dependents
                .Select(key =>
                    new ContentAssetReference(
                        key.Type,
                        key.Path))
                .ToArray();
        }
    }

    private void UnregisterSourceDependenciesLocked(
    ContentKey owner,
    ContentEntry entry)
    {
        foreach (var sourcePath in entry.SourceDependencies)
        {
            if (!_sourceDependents.TryGetValue(
                    sourcePath,
                    out var dependents))
            {
                continue;
            }

            dependents.Remove(owner);

            if (dependents.Count == 0)
            {
                _sourceDependents.Remove(sourcePath);
            }
        }
    }

    private void RegisterSourceDependenciesLocked(
    ContentKey owner,
    ContentEntry entry)
    {
        foreach (var sourcePath in entry.SourceDependencies)
        {
            if (!_sourceDependents.TryGetValue(
                    sourcePath,
                    out var dependents))
            {
                dependents = new HashSet<ContentKey>();

                _sourceDependents.Add(
                    sourcePath,
                    dependents);
            }

            dependents.Add(owner);
        }
    }

    async ValueTask<ReadOnlyMemory<byte>>
    IContentLoadContext.ReadDependencyBytesAsync(
        AssetPath path,
        CancellationToken cancellationToken)
    {
        using var operationScope = new OperationScope(this);

        var frame =
            GetCurrentLoadingFrame()
            ?? throw new InvalidOperationException(
                "Source dependencies can only be read from an active content loader.");

        if (frame.Key.Path == path)
        {
            throw new InvalidOperationException(
                "A content asset cannot depend on itself as a source file.");
        }

        var data =
            await ReadBytesAsync(
                path,
                cancellationToken);

        cancellationToken.ThrowIfCancellationRequested();

        lock (_cacheSync)
        {
            EnsureFrameOpenLocked(frame);

            frame.SourceDependencies.Add(path);
        }

        return data;
    }

    ReadOnlyMemory<byte>
    IContentLoadContext.ReadDependencyBytes(
        AssetPath path)
    {
        using var operationScope = new OperationScope(this);

        var frame =
            GetCurrentLoadingFrame()
            ?? throw new InvalidOperationException(
                "Source dependencies can only be read from an active content loader.");

        if (frame.Key.Path == path)
        {
            throw new InvalidOperationException(
                "A content asset cannot depend on itself as a source file.");
        }

        var data =
            _source.Load(path);

        lock (_cacheSync)
        {
            EnsureFrameOpenLocked(frame);

            frame.SourceDependencies.Add(path);
        }

        return data;
    }

    async ValueTask<T> IContentLoadContext.LoadAsync<T>(
        AssetPath path,
        CancellationToken cancellationToken)
    {
        using var operationScope = new OperationScope(this);

        var frame =
            GetCurrentLoadingFrame();

        if (frame is null)
        {
            throw new InvalidOperationException(
                "Content dependencies can only be loaded from an active content loader.");
        }

        return await LoadInternalAsync<T>(
            path,
            frame.Key,
            cancellationToken);
    }

    public async ValueTask<ReadOnlyMemory<byte>> ReadBytesAsync(
    AssetPath path,
    CancellationToken cancellationToken = default)
    {
        using var operationScope = new OperationScope(this);

        cancellationToken.ThrowIfCancellationRequested();

        if (_source is IAsyncAssetSource asyncSource)
        {
            return await asyncSource.LoadAsync(
                path,
                cancellationToken);
        }

        return await Task.Run(
            () => _source.Load(path),
            cancellationToken);
    }

    private async ValueTask<T> LoadInternalAsync<T>(
    AssetPath path,
    ContentKey? owner,
    CancellationToken cancellationToken)
    where T : class
    {
        EnsureNotDisposed();

        cancellationToken.ThrowIfCancellationRequested();

        if (!_catalog.TryGet(path, out var contentAsset) ||
            contentAsset is null)
        {
            throw new FileNotFoundException(
                $"Content asset '{path}' is not registered.");
        }

        var key = new ContentKey(typeof(T), path);

        if (IsLoading(key))
        {
            throw new InvalidOperationException(
                $"Cyclic content dependency detected for " +
                $"'{typeof(T).Name}' at '{path}'.");
        }

        InFlightLoad operation;
        bool isNew;

        lock (_cacheSync)
        {
            EnsureNotDisposed();

            if (_cache.TryGetValue(typeof(T), out var typeCache) &&
                typeCache.TryGetValue(path, out var cached))
            {
                AcquireReference(owner, key, cached);

                return (T)cached.Asset;
            }

            if (owner.HasValue)
            {
                AddDependencyWaitLocked(
                    owner.Value,
                    key);
            }

            operation = GetOrCreateInFlightLoadLocked(
                key,
                out isNew);

            AddPendingLoadRequestLocked(key);
        }

        try
        {
            if (isNew)
            {
                try
                {
                    if (!_loaders.TryGet<T>(
                            contentAsset,
                            out var loader))
                    {
                        throw new InvalidOperationException(
                            $"No content loader is registered for " +
                            $"asset '{path}' as '{typeof(T).Name}'.");
                    }

                    _ = ExecuteLoadAsync(
                        path,
                        key,
                        loader!,
                        operation);
                }
                catch (Exception exception)
                {
                    operation.Completion.TrySetException(exception);
                    throw;
                }
            }

            var entry = await operation.Task.WaitAsync(
                cancellationToken);

            AcquireReference(owner, key, entry);

            return (T)entry.Asset;
        }
        finally
        {
            ReleasePendingLoadRequest(key, owner);
        }
    }

    private void RemoveDependencyWaitLocked(
    ContentKey owner,
    ContentKey dependency)
    {
        if (!_activeDependencyWaits.TryGetValue(
                owner,
                out var dependencies) ||
            !dependencies.TryGetValue(
                dependency,
                out var count))
        {
            return;
        }

        if (count > 1)
        {
            dependencies[dependency] = count - 1;
            return;
        }

        dependencies.Remove(dependency);

        if (dependencies.Count == 0)
        {
            _activeDependencyWaits.Remove(owner);
        }
    }

    private void AddDependencyWaitLocked(
    ContentKey owner,
    ContentKey dependency)
    {
        if (HasDependencyWaitPathLocked(dependency, owner))
        {
            throw new InvalidOperationException(
                $"Cyclic content dependency detected: " +
                $"'{owner.Path}' -> '{dependency.Path}'.");
        }

        if (!_activeDependencyWaits.TryGetValue(
                owner,
                out var dependencies))
        {
            dependencies = new Dictionary<ContentKey, int>();

            _activeDependencyWaits.Add(owner, dependencies);
        }

        dependencies.TryGetValue(dependency, out var count);

        dependencies[dependency] = checked(count + 1);
    }

    private bool HasDependencyWaitPathLocked(
    ContentKey start,
    ContentKey target)
    {
        var visited = new HashSet<ContentKey>();
        var pending = new Stack<ContentKey>();

        pending.Push(start);

        while (pending.Count > 0)
        {
            var current = pending.Pop();

            if (current == target)
            {
                return true;
            }

            if (!visited.Add(current))
            {
                continue;
            }

            if (!_activeDependencyWaits.TryGetValue(
                    current,
                    out var dependencies))
            {
                continue;
            }

            foreach (var dependency in dependencies.Keys)
            {
                pending.Push(dependency);
            }
        }

        return false;
    }

    private void ExecuteLoad<T>(
    AssetPath path,
    ContentKey key,
    IContentLoader<T> loader,
    InFlightLoad operation)
    where T : class
    {
        try
        {
            var entry = LoadFresh(
                path,
                key,
                loader);

            operation.Completion.TrySetResult(entry);
        }
        catch (OperationCanceledException exception)
        {
            operation.Completion.TrySetCanceled(
                exception.CancellationToken);
        }
        catch (Exception exception)
        {
            operation.Completion.TrySetException(exception);
        }
        finally
        {
            OnInFlightLoadCompleted(key, operation);
        }
    }

    private async Task ExecuteLoadAsync<T>(
        AssetPath path,
        ContentKey key,
        IContentLoader<T> loader,
        InFlightLoad operation)
        where T : class
    {
        try
        {
            var entry = await LoadFreshAsync(
                path,
                key,
                loader);

            operation.Completion.TrySetResult(entry);
        }
        catch (OperationCanceledException exception)
        {
            operation.Completion.TrySetCanceled(
                exception.CancellationToken);
        }
        catch (Exception exception)
        {
            operation.Completion.TrySetException(exception);
        }
        finally
        {
            OnInFlightLoadCompleted(key, operation);
        }
    }

    private ContentEntry CreateContentEntry(
    object asset,
    int externalReferences,
    ContentLoadFrame frame)
    {
        lock (_cacheSync)
        {
            EnsureFrameOpenLocked(frame);

            frame.IsClosed = true;

            return new ContentEntry(
                asset,
                externalReferences,
                new HashSet<ContentKey>(frame.Dependencies),
                frame.SourceDependencies);
        }
    }

    private ContentEntry LoadFresh<T>(
        AssetPath path,
        ContentKey key,
        IContentLoader<T> loader)
        where T : class
    {
        using var operationScope = new OperationScope(this);
        var previousFrame = _currentLoadingFrame.Value;

        var frame = new ContentLoadFrame(
            key,
            previousFrame);

        _currentLoadingFrame.Value = frame;
        T? asset = null;
        try
        {

            asset =
                loader.Load(
                    path,
                    this);

            ArgumentNullException.ThrowIfNull(
                asset);

            var entry = CreateContentEntry(
                asset,
                0,
                frame);

            lock (_cacheSync)
            {
                EnsureNotDisposed();
                if (!_cache.TryGetValue(
                        typeof(T),
                        out var typeCache))
                {
                    typeCache =
                        new Dictionary<
                            AssetPath,
                            ContentEntry>();

                    _cache.Add(
                        typeof(T),
                        typeCache);
                }

                typeCache.Add(
                    path,
                    entry);
                RegisterSourceDependenciesLocked(key, entry);
            }

            return entry;
        }
        catch (Exception loadException)
        {
            try
            {
                CleanupFailedLoad(frame, asset);
            }
            catch (Exception cleanupException)
            {
                throw new AggregateException(
                    loadException,
                    cleanupException);
            }

            throw;
        }
        finally
        {
            _currentLoadingFrame.Value = previousFrame;
        }
    }
    private async Task<ContentEntry> LoadFreshAsync<T>(
        AssetPath path,
        ContentKey key,
        IContentLoader<T> loader)
        where T : class
    {
        using var operationScope = new OperationScope(this);
        var previousFrame = _currentLoadingFrame.Value;

        var frame = new ContentLoadFrame(
            key,
            previousFrame);

        _currentLoadingFrame.Value = frame;
        T? asset = null;
        try
        {
            asset =
                await loader.LoadAsync(
                    path,
                    this,
                    CancellationToken.None);

            ArgumentNullException.ThrowIfNull(
                asset);

            var entry = CreateContentEntry(
                asset,
                0,
                frame);

            lock (_cacheSync)
            {
                EnsureNotDisposed();

                if (!_cache.TryGetValue(
                        typeof(T),
                        out var typeCache))
                {
                    typeCache =
                        new Dictionary<AssetPath, ContentEntry>();

                    _cache.Add(typeof(T),typeCache);
                }
                typeCache.Add(path,entry);

                RegisterSourceDependenciesLocked(key, entry);
            }
            return entry;
        }
        catch (Exception loadException)
        {
            try
            {
                CleanupFailedLoad(frame, asset);
            }
            catch (Exception cleanupException)
            {
                throw new AggregateException(
                    loadException,
                    cleanupException);
            }

            throw;
        }
        finally
        {
            _currentLoadingFrame.Value = previousFrame;
        }
    }

    private InFlightLoad GetOrCreateInFlightLoadLocked(
    ContentKey key,
    out bool isNew)
    {
        if (_inFlightLoads.TryGetValue(key, out var existing))
        {
            isNew = false;
            return existing;
        }

        var operation = new InFlightLoad();

        _inFlightLoads.Add(key, operation);

        isNew = true;

        return operation;
    }

    private void AddPendingLoadRequestLocked(
    ContentKey key)
    {
        _pendingLoadRequests.TryGetValue(
            key,
            out var count);

        _pendingLoadRequests[key] =
            checked(count + 1);
    }

    private void ReleasePendingLoadRequest(
    ContentKey key,
    ContentKey? owner)
    {
        var disposables = new List<IDisposable>();

        lock (_cacheSync)
        {
            if (owner.HasValue)
            {
                RemoveDependencyWaitLocked(
                    owner.Value,
                    key);
            }

            if (!_pendingLoadRequests.TryGetValue(
                    key,
                    out var count))
            {
                return;
            }

            if (count > 1)
            {
                _pendingLoadRequests[key] = count - 1;
            }
            else
            {
                _pendingLoadRequests.Remove(key);
            }

            CleanupCompletedInFlightLoadLocked(
                key,
                disposables);
        }

        DisposeResources(disposables);
    }

    private void OnInFlightLoadCompleted(
        ContentKey key,
        InFlightLoad operation)
    {
        var disposables = new List<IDisposable>();

        lock (_cacheSync)
        {
            CleanupCompletedInFlightLoadLocked(
                key,
                disposables,
                operation);
        }

        DisposeResources(disposables);
    }

    private void CleanupCompletedInFlightLoadLocked(
        ContentKey key,
        List<IDisposable> disposables,
        InFlightLoad? expectedOperation = null)
    {
        if (_pendingLoadRequests.TryGetValue(
                key,
                out var pendingCount) &&
            pendingCount > 0)
        {
            return;
        }

        if (!_inFlightLoads.TryGetValue(
                key,
                out var operation))
        {
            return;
        }

        if (expectedOperation is not null &&
            !ReferenceEquals(operation, expectedOperation))
        {
            return;
        }

        var task = operation.Task;

        if (!task.IsCompleted)
        {
            return;
        }

        _inFlightLoads.Remove(key);

        if (!task.IsCompletedSuccessfully)
        {
            // Наблюдаем исключение, даже если все потребители
            // отменили ожидание.
            _ = task.Exception;

            return;
        }

        var entry = task.Result;

        if (!_cache.TryGetValue(
                key.Type,
                out var typeCache) ||
            !typeCache.TryGetValue(
                key.Path,
                out var cached) ||
            !ReferenceEquals(cached, entry) ||
            !CanRemoveEntryLocked(key, entry))
        {
            return;
        }

        RemoveEntryLocked(
            key,
            entry,
            disposables);
    }
    private ContentLoadFrame? FindLoadingFrame(
    ContentKey key)
    {
        var frame = _currentLoadingFrame.Value;

        while (frame is not null)
        {
            if (frame.Key == key)
            {
                return frame;
            }

            frame = frame.Parent;
        }

        return null;
    }
    private ContentLoadFrame? GetCurrentLoadingFrame()
    {
        var frame = _currentLoadingFrame.Value;

        if (frame is not null)
        {
            lock (_cacheSync)
            {
                EnsureFrameOpenLocked(frame);
            }
        }

        return frame;
    }

    private sealed class InFlightLoad
    {
        public TaskCompletionSource<ContentEntry> Completion { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<ContentEntry> Task => Completion.Task;
    }

    private sealed class ContentEntry
    {
        public ContentEntry(
            object asset,
            int externalReferences,
            HashSet<ContentKey> dependencies, HashSet<AssetPath> sourceDependencies)
        {
            Asset =
                asset;

            ExternalReferences =
                externalReferences;

            Dependencies =
                dependencies;

            SourceDependencies =
                new HashSet<AssetPath>(sourceDependencies);
        }
        public HashSet<AssetPath> SourceDependencies { get; }
        public object Asset { get; }

        public int ExternalReferences { get; set; }

        public int DependencyReferences { get; set; }

        public HashSet<ContentKey> Dependencies { get; }
    }

    private readonly struct OperationScope : IDisposable
    {
        private readonly ContentManager _manager;

        public OperationScope(ContentManager manager)
        {
            _manager = manager;
            _manager.BeginOperation();
        }

        public void Dispose()
        {
            _manager.EndOperation();
        }
    }
}