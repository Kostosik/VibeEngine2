using Engine.Audio.Loading;
using Engine.Core.Assets;
using System.Runtime.ExceptionServices;

namespace Engine.Audio.Resources;

public sealed class AudioResourceManager
    : IAudioResourceManager
{
    private readonly IAssetSource _assets;
    private readonly IAudioDevice _audio;
    private readonly AudioLoader _loader;

    private readonly Dictionary<AssetPath, IAudioBuffer> _loaded =
        new();

    private bool _disposed;

    public AudioResourceManager(
        IAssetSource assets,
        IAudioDevice audio)
    {
        ArgumentNullException.ThrowIfNull(assets);
        ArgumentNullException.ThrowIfNull(audio);

        _assets = assets;
        _audio = audio;
        _loader = new AudioLoader();
    }

    public IAudioBuffer Load(AssetPath path)
    {
        EnsureNotDisposed();
        EnsurePathValid(path);

        if (_loaded.TryGetValue(path, out var existing))
            return existing;

        var data =
            _loader.Load(
                _assets,
                path);

        var buffer =
            _audio.CreateBuffer(data);

        try
        {
            _loaded.Add(
                path,
                buffer);

            return buffer;
        }
        catch
        {
            try
            {
                buffer.Dispose();
            }
            catch
            {
                // Не подменяем исходную ошибку регистрации.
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

        return _loaded.TryGetValue(
            path,
            out buffer!);
    }

    public bool Unload(AssetPath path)
    {
        EnsureNotDisposed();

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
        DisposeLoadedBuffers();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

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