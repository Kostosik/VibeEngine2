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

    private readonly Dictionary<AssetPath, IAudioBuffer> _loaded =
        new();

    private bool _disposed;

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

        var data = _dataProvider.Load(path);

        return LoadPrepared(path, data);
    }

    public async ValueTask<AudioData> PrepareAsync(
        AssetPath path,
        CancellationToken cancellationToken = default)
    {
        EnsureNotDisposed();
        EnsurePathValid(path);

        _audio.ValidateExecutionContext();

        cancellationToken.ThrowIfCancellationRequested();

        var data = await _dataProvider
            .LoadAsync(path, cancellationToken)
            .ConfigureAwait(false);

        cancellationToken.ThrowIfCancellationRequested();

        return data;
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

        return _loaded.ContainsKey(path);
    }

    public bool TryGet(
        AssetPath path,
        out IAudioBuffer buffer)
    {
        EnsureNotDisposed();
        _audio.ValidateExecutionContext();
        return _loaded.TryGetValue(
            path,
            out buffer!);
    }

    public bool Unload(AssetPath path)
    {
        EnsureNotDisposed();
        _audio.ValidateExecutionContext();
        if (!_loaded.TryGetValue(
                path,
                out var buffer))
        {
            return false;
        }

        buffer.Dispose();

        _loaded.Remove(
            path);

        return true;
    }

    public void UnloadAll()
    {
        EnsureNotDisposed();
        _audio.ValidateExecutionContext();
        DisposeLoadedBuffers();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _audio.ValidateExecutionContext();
        DisposeLoadedBuffers();

        _disposed = true;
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
        ObjectDisposedException.ThrowIf(
            _disposed,
            this);
    }
}