using Engine.Core.Assets;

namespace Engine.Audio;

public interface IAudioManager : IDisposable
{
    /// <summary>
    /// Additional capabilities supported by the active audio backend.
    /// </summary>
    AudioCapabilities Capabilities => AudioCapabilities.None;
    IAudioBuffer Load(AssetPath path);
    ValueTask<IAudioBuffer> LoadAsync(
    AssetPath path,
    CancellationToken cancellationToken = default)
    {
        throw new NotSupportedException(
            "Asynchronous audio loading is not supported.");
    }

    async ValueTask PreloadAsync(
        AssetPath path,
        CancellationToken cancellationToken = default)
    {
        await LoadAsync(path, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Determines whether the audio buffer is loaded.
    /// Pending loads are not considered loaded.
    /// </summary>
    bool IsLoaded(AssetPath path)
    {
        throw new NotSupportedException(
            "Audio resource queries are not supported.");
    }

    /// <summary>
    /// Gets an existing audio buffer without loading it.
    /// The returned buffer is owned by the manager.
    /// </summary>
    bool TryGet(
        AssetPath path,
        out IAudioBuffer buffer)
    {
        throw new NotSupportedException(
            "Audio resource queries are not supported.");
    }

    /// <summary>
    /// Unloads an audio resource and cancels its pending load.
    /// Returns true if a loaded buffer was released or
    /// a pending load was cancelled.
    /// Buffers referenced by audio sources cannot be unloaded.
    /// </summary>
    bool Unload(AssetPath path)
    {
        throw new NotSupportedException(
            "Audio resource unloading is not supported.");
    }

    /// <summary>
    /// Cancels all pending audio loads and releases
    /// audio buffers owned by the manager.
    /// Buffers that cannot be released remain registered.
    /// </summary>
    void UnloadAll()
    {
        throw new NotSupportedException(
            "Audio resource unloading is not supported.");
    }

    IAudioSource CreateSource(IAudioBuffer buffer);

    IAudioSource Play(IAudioBuffer buffer);

    /// <summary>
    /// Plays a sound and automatically releases its
    /// source after playback completes.
    /// </summary>
    void PlayOneShot(IAudioBuffer buffer);

    /// <summary>
    /// Updates managed playback and releases
    /// completed audio sources.
    /// </summary>
    void Update();

    IAudioListener CreateListener();

    /// <summary>
    /// Releases audio resources and waits for outstanding
    /// asynchronous data preparation to complete.
    /// Must be initiated from the audio execution context.
    /// </summary>
    ValueTask ShutdownAsync()
    {
        Dispose();

        return ValueTask.CompletedTask;
    }
}