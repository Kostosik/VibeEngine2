using Engine.Audio.Resources;
using Engine.Core.Assets;
using Engine.Audio.Loading;
using System.Runtime.ExceptionServices;

namespace Engine.Audio;

public sealed class AudioManager :
    IAudioManager
{
    private readonly IAudioDevice _device;
    private readonly AudioResourceManager _resources;
    private readonly List<IAudioSource> _managedSources = [];
    private bool _disposed;
    private bool _shutdownStarted;
    private bool _sourcesReleased;
    private bool _resourcesReleased;

    public AudioCapabilities Capabilities
    {
        get
        {
            EnsureNotDisposed();

            return _device.Capabilities;
        }
    }

    public AudioManager(
    IAssetSource assets,
    IAudioDevice device)
    : this(
        new AssetAudioDataProvider(assets),
        device)
    {
    }

    public AudioManager(
        IAudioDataProvider dataProvider,
        IAudioDevice device)
    {
        ArgumentNullException.ThrowIfNull(dataProvider);
        ArgumentNullException.ThrowIfNull(device);

        _device = device;

        _resources = new AudioResourceManager(
            dataProvider,
            device);
    }

    public IAudioBuffer Load(
        AssetPath path)
    {
        EnsureNotDisposed();

        return _resources.Load(
            path);
    }

    public ValueTask<IAudioBuffer> LoadAsync(
    AssetPath path,
    CancellationToken cancellationToken = default)
    {
        EnsureNotDisposed();

        return _resources.LoadAsync(
            path,
            cancellationToken);
    }

    public ValueTask PreloadAsync(
        AssetPath path,
        CancellationToken cancellationToken = default)
    {
        EnsureNotDisposed();

        return _resources.PreloadAsync(
            path,
            cancellationToken);
    }

    public bool IsLoaded(AssetPath path)
    {
        EnsureNotDisposed();

        return _resources.IsLoaded(path);
    }

    public bool TryGet(
        AssetPath path,
        out IAudioBuffer buffer)
    {
        EnsureNotDisposed();

        return _resources.TryGet(path, out buffer);
    }

    public bool Unload(AssetPath path)
    {
        EnsureNotDisposed();

        return _resources.Unload(path);
    }

    public void UnloadAll()
    {
        EnsureNotDisposed();

        _resources.UnloadAll();
    }

    public IAudioSource CreateSource(
        IAudioBuffer buffer)
    {
        EnsureNotDisposed();

        ArgumentNullException.ThrowIfNull(
            buffer);

        return _device.CreateSource(
            buffer);
    }

    public void Update()
    {
        EnsureNotDisposed();
        _resources.Update();
        List<Exception>? errors = null;

        for (var i = _managedSources.Count - 1; i >= 0; i--)
        {
            var source = _managedSources[i];

            try
            {
                if (source.State is not
                    (AudioPlaybackState.Completed or
                     AudioPlaybackState.Stopped))
                {
                    continue;
                }

                source.Dispose();

                var lastIndex = _managedSources.Count - 1;

                _managedSources[i] = _managedSources[lastIndex];
                _managedSources.RemoveAt(lastIndex);
            }
            catch (Exception exception)
            {
                (errors ??= []).Add(exception);
            }
        }

        if (errors is not null)
        {
            throw new AggregateException(
                "Failed to update managed audio sources.",
                errors);
        }
    }

    public void PlayOneShot(IAudioBuffer buffer)
    {
        EnsureNotDisposed();

        var source = Play(buffer);

        try
        {
            _managedSources.Add(source);
        }
        catch (Exception registrationException)
        {
            try
            {
                source.Dispose();
            }
            catch (Exception cleanupException)
            {
                throw new AggregateException(
                    "Failed to register and dispose managed audio source.",
                    registrationException,
                    cleanupException);
            }

            throw;
        }
    }

    public IAudioSource Play(IAudioBuffer buffer)
    {
        EnsureNotDisposed();
        ArgumentNullException.ThrowIfNull(buffer);

        var source = _device.CreateSource(buffer);

        try
        {
            source.Play();
            return source;
        }
        catch
        {
            try
            {
                source.Dispose();
            }
            catch
            {
                // Сохраняем исходную ошибку воспроизведения.
            }

            throw;
        }
    }

    public IAudioListener CreateListener()
    {
        EnsureNotDisposed();

        return _device.CreateListener();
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
            if (!_resources.HasShutdownCompletion)
            {
                throw;
            }

            disposalException = exception;
        }

        return CompleteShutdownAsync(
            _resources.ShutdownCompletion,
            disposalException);
    }

    private static async ValueTask CompleteShutdownAsync(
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
                    "Failed to complete audio shutdown.",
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

        _device.ValidateExecutionContext();

        _shutdownStarted = true;
        _resources.BeginShutdown();
        if (!_sourcesReleased)
        {
            _device.ReleaseSources();

            _managedSources.Clear();

            _sourcesReleased = true;
        }

        if (!_resourcesReleased)
        {
            _resources.Dispose();

            _resourcesReleased = true;
        }

        _device.Dispose();

        _disposed = true;
    }

    private void EnsureNotDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_shutdownStarted)
        {
            throw new InvalidOperationException(
                "Audio manager shutdown has already started.");
        }

        _device.ValidateExecutionContext();
    }
}