using Engine.Audio.Loading;
using Engine.Core.Assets;
using System.Runtime.ExceptionServices;
using Engine.Audio.Data;

namespace Engine.Audio.Resources;

public sealed class AudioResourceManager
    : IAudioResourceManager
{
    private readonly IAudioDataProvider _dataProvider;
    private readonly IAudioDevice _audio;
    private readonly CancellationTokenSource _shutdownCancellation = new();
    private Task? _shutdownCompletion;
    private readonly Dictionary<AssetPath, IAudioBuffer> _loaded = new();
    private readonly Dictionary<AssetPath, PendingAudioLoad> _pending = new();
    private readonly List<Task> _preparations = [];
    private readonly List<Task> _pendingReleases = [];
    private readonly List<Exception> _releaseErrors = [];
    private bool _disposed;
    private bool _shutdownStarted;

    internal Task ShutdownCompletion => _shutdownCompletion ?? throw new InvalidOperationException("Audio resource manager shutdown has not started.");

    internal bool HasShutdownCompletion => _shutdownCompletion is not null;

    public AudioResourceManager(
        IAssetSource assets,
        IAudioDevice audio)
        : this(
            new AssetAudioDataProvider(assets),
            audio)
    {
    }

    public AudioResourceManager(
        IAudioDataProvider dataProvider,
        IAudioDevice audio)
    {
        ArgumentNullException.ThrowIfNull(dataProvider);
        ArgumentNullException.ThrowIfNull(audio);

        _dataProvider = dataProvider;
        _audio = audio;
    }

    public IAudioBuffer Load(AssetPath path)
    {
        EnsureNotDisposed();
        EnsurePathValid(path);

        _audio.ValidateExecutionContext();

        if (_loaded.TryGetValue(path, out var existing))
            return existing;

        _pending.TryGetValue(path, out var pending);

        AudioData data;

        if (pending is not null &&
            pending.Preparation.IsCompletedSuccessfully)
        {
            data = pending.Preparation
                .GetAwaiter()
                .GetResult();
        }
        else
        {
            data = _dataProvider.Load(path);
        }

        var buffer = LoadPrepared(path, data);

        if (pending is not null)
        {
            _pending.Remove(path);

            pending.Completion.TrySetResult(buffer);

            TrackRelease(pending.CancelPreparationAndRelease());
        }

        return buffer;
    }

    public ValueTask<IAudioBuffer> LoadAsync(
    AssetPath path,
    CancellationToken cancellationToken = default)
    {
        EnsureNotDisposed();
        EnsurePathValid(path);

        _audio.ValidateExecutionContext();

        cancellationToken.ThrowIfCancellationRequested();

        if (_loaded.TryGetValue(path, out var existing))
        {
            return ValueTask.FromResult(existing);
        }

        var pending = GetOrStartLoad(path);

        return pending.WaitAsync(cancellationToken);
    }

    public async ValueTask PreloadAsync(
        AssetPath path,
        CancellationToken cancellationToken = default)
    {
        await LoadAsync(path, cancellationToken)
            .ConfigureAwait(false);
    }

    public ValueTask<AudioData> PrepareAsync(
    AssetPath path,
    CancellationToken cancellationToken = default)
    {
        EnsureNotDisposed();
        EnsurePathValid(path);

        _audio.ValidateExecutionContext();

        cancellationToken.ThrowIfCancellationRequested();

        var preparation = PrepareLinkedAsync(
            path,
            cancellationToken);

        return TrackPreparation(preparation);
    }

    private async Task<AudioData> PrepareLinkedAsync(
        AssetPath path,
        CancellationToken cancellationToken)
    {
        using var linkedCancellation =
            CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken,
                _shutdownCancellation.Token);

        return await PrepareCoreAsync(
            path,
            linkedCancellation.Token)
            .ConfigureAwait(false);
    }

    private async Task<AudioData> PrepareCoreAsync(
        AssetPath path,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var data = await _dataProvider
            .LoadAsync(path, cancellationToken)
            .ConfigureAwait(false);

        cancellationToken.ThrowIfCancellationRequested();

        return data;
    }

    private ValueTask<AudioData> TrackPreparation(
        Task<AudioData> preparation)
    {
        CollectCompletedOperations();

        if (!preparation.IsCompleted)
        {
            _preparations.Add(preparation);
        }

        return new ValueTask<AudioData>(preparation);
    }

    public IAudioBuffer LoadPrepared(
        AssetPath path,
        AudioData data)
    {
        EnsureNotDisposed();
        EnsurePathValid(path);

        _audio.ValidateExecutionContext();

        ArgumentNullException.ThrowIfNull(data);

        if (_loaded.TryGetValue(path, out var existing))
            return existing;

        var buffer = _audio.CreateBuffer(data);

        try
        {
            _loaded.Add(path, buffer);

            return buffer;
        }
        catch (Exception registrationException)
        {
            try
            {
                buffer.Dispose();
            }
            catch (Exception cleanupException)
            {
                throw new AggregateException(
                    "Failed to register and dispose audio buffer.",
                    registrationException,
                    cleanupException);
            }

            throw;
        }
    }

    public bool IsLoaded(AssetPath path)
    {
        EnsureNotDisposed();
        EnsurePathValid(path);

        _audio.ValidateExecutionContext();

        return _loaded.ContainsKey(path);
    }

    public bool TryGet(
        AssetPath path,
        out IAudioBuffer buffer)
    {
        EnsureNotDisposed();
        EnsurePathValid(path);

        _audio.ValidateExecutionContext();

        return _loaded.TryGetValue(
            path,
            out buffer!);
    }

    public bool Unload(AssetPath path)
    {
        EnsureNotDisposed();
        EnsurePathValid(path);

        _audio.ValidateExecutionContext();

        var pendingCancelled = CancelPendingLoad(path);

        if (!_loaded.TryGetValue(path, out var buffer))
        {
            return pendingCancelled;
        }

        buffer.Dispose();

        _loaded.Remove(path);

        return true;
    }

    public void UnloadAll()
    {
        EnsureNotDisposed();

        _audio.ValidateExecutionContext();

        CancelPendingLoads();

        DisposeLoadedBuffers();
    }

    internal void BeginShutdown()
    {
        if (_disposed || _shutdownStarted)
        {
            return;
        }

        _audio.ValidateExecutionContext();

        _shutdownStarted = true;

        CancelPendingLoads();

        TrackRelease(
            _shutdownCancellation.CancelAsync());

        _shutdownCompletion = CompleteShutdownAsync(
            WaitForShutdownAsync(),
            _shutdownCancellation);
    }
    private static async Task CompleteShutdownAsync(
    Task completion,
    CancellationTokenSource cancellation)
    {
        try
        {
            await completion.ConfigureAwait(false);
        }
        finally
        {
            cancellation.Dispose();
        }
    }
    internal Task WaitForShutdownAsync()
    {
        if (!_shutdownStarted)
        {
            throw new InvalidOperationException(
                "Audio resource manager shutdown has not started.");
        }

        CollectCompletedOperations();

        return WaitForShutdownCoreAsync(
            _preparations.ToArray(),
            _pendingReleases.ToArray(),
            _releaseErrors.ToArray());
    }

    private static async Task WaitForShutdownCoreAsync(
        Task[] preparations,
        Task[] releases,
        Exception[] previousErrors)
    {
        var errors = new List<Exception>(previousErrors);

        try
        {
            await Task.WhenAll(preparations)
                .ConfigureAwait(false);
        }
        catch
        {
            // Ошибки подготовки принадлежат запросам загрузки.
            // Здесь необходимо дождаться их завершения.
        }

        var releaseCompletion = Task.WhenAll(releases);

        try
        {
            await releaseCompletion
                .ConfigureAwait(false);
        }
        catch
        {
            if (releaseCompletion.Exception is { } exception)
            {
                errors.AddRange(
                    exception.Flatten().InnerExceptions);
            }
        }

        if (errors.Count > 0)
        {
            throw new AggregateException(
                "Failed to complete audio resource shutdown.",
                errors);
        }
    }

    public ValueTask ShutdownAsync()
    {
        Exception? disposalException = null;

        try
        {
            Dispose();
        }
        catch (Exception exception)
        {
            if (_shutdownCompletion is null)
            {
                throw;
            }

            disposalException = exception;
        }

        return CompleteDisposalAsync(
            ShutdownCompletion,
            disposalException);
    }

    private static async ValueTask CompleteDisposalAsync(
        Task completion,
        Exception? disposalException)
    {
        try
        {
            await completion.ConfigureAwait(false);
        }
        catch (Exception preparationException)
        {
            if (disposalException is not null)
            {
                throw new AggregateException(
                    "Failed to complete audio resource shutdown.",
                    disposalException,
                    preparationException);
            }

            throw;
        }

        if (disposalException is not null)
        {
            ExceptionDispatchInfo
                .Capture(disposalException)
                .Throw();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _audio.ValidateExecutionContext();

        BeginShutdown();

        DisposeLoadedBuffers();

        _disposed = true;
    }

    private PendingAudioLoad GetOrStartLoad(
    AssetPath path)
    {
        if (_pending.TryGetValue(path, out var existing))
        {
            if (existing.HasWaiters)
            {
                return existing;
            }

            _pending.Remove(path);

            TrackRelease(existing.CancelAndRelease());
        }

        var pending = new PendingAudioLoad(
            cancellationToken =>
                PrepareCoreAsync(
                    path,
                    cancellationToken));

        _pending.Add(path, pending);

        return pending;
    }

    internal void Update()
    {
        EnsureNotDisposed();

        _audio.ValidateExecutionContext();
        CollectCompletedOperations();
        if (_pending.Count == 0)
            return;

        List<AssetPath>? readyPaths = null;

        foreach (var entry in _pending)
        {
            var pending = entry.Value;

            if (!pending.HasWaiters ||
                pending.Preparation.IsCompleted)
            {
                (readyPaths ??= []).Add(entry.Key);
            }
        }

        if (readyPaths is null)
            return;

        foreach (var path in readyPaths)
        {
            var pending = _pending[path];

            _pending.Remove(path);

            if (!pending.HasWaiters)
            {
                TrackRelease(pending.CancelAndRelease());

                continue;
            }

            CompleteLoad(path, pending);
        }
    }

    private void CompleteLoad(
        AssetPath path,
        PendingAudioLoad pending)
    {
        try
        {
            pending.CancellationToken
                .ThrowIfCancellationRequested();

            var data = pending.Preparation
                .GetAwaiter()
                .GetResult();

            var buffer = LoadPrepared(path, data);

            pending.Completion.TrySetResult(buffer);
        }
        catch (OperationCanceledException exception)
        {
            pending.Completion.TrySetCanceled(
                exception.CancellationToken);
        }
        catch (Exception exception)
        {
            pending.Completion.TrySetException(exception);
        }
        finally
        {
            // Наблюдаем ошибку подготовки, даже если
            // операция была отменена до получения результата.
            _ = pending.Preparation.Exception;

            pending.Dispose();
        }
    }
    private void TrackRelease(Task release)
    {
        _pendingReleases.Add(release);

        CollectCompletedOperations();
    }

    private void CollectCompletedOperations()
    {
        _preparations.RemoveAll(
            static task => task.IsCompleted);

        for (var i = _pendingReleases.Count - 1; i >= 0; i--)
        {
            var release = _pendingReleases[i];

            if (!release.IsCompleted)
            {
                continue;
            }

            if (release.Exception is { } exception)
            {
                _releaseErrors.AddRange(
                    exception.Flatten().InnerExceptions);
            }

            _pendingReleases.RemoveAt(i);
        }
    }
    private bool CancelPendingLoad(AssetPath path)
    {
        if (!_pending.Remove(path, out var pending))
        {
            return false;
        }

        TrackRelease(pending.CancelAndRelease());

        return true;
    }

    private void CancelPendingLoads()
    {
        if (_pending.Count == 0)
            return;

        var pendingLoads = _pending.Values.ToArray();

        _pending.Clear();

        foreach (var pending in pendingLoads)
        {
            TrackRelease(pending.CancelAndRelease());
        }
    }

    private void DisposeLoadedBuffers()
    {
        var buffers = _loaded.ToArray();

        Exception? firstException = null;

        foreach (var entry in buffers)
        {
            try
            {
                entry.Value.Dispose();

                _loaded.Remove(entry.Key);
            }
            catch (Exception exception)
            {
                firstException ??= exception;
            }
        }

        if (firstException is not null)
        {
            ExceptionDispatchInfo
                .Capture(firstException)
                .Throw();
        }
    }

    private static void EnsurePathValid(
        AssetPath path)
    {
        if (string.IsNullOrWhiteSpace(path.Value))
        {
            throw new ArgumentException(
                "Asset path must be valid.",
                nameof(path));
        }
    }

    private void EnsureNotDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_shutdownStarted)
        {
            throw new InvalidOperationException(
                "Audio resource manager shutdown has already started.");
        }
    }
}