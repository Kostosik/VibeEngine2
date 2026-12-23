using Engine.Core.Assets;
using Engine.Audio.Data;

namespace Engine.Audio.Resources;

public interface IAudioResourceManager : IDisposable
{
    IAudioBuffer Load(AssetPath path);
    ValueTask<IAudioBuffer> LoadAsync(
    AssetPath path,
    CancellationToken cancellationToken = default);

    ValueTask PreloadAsync(
        AssetPath path,
        CancellationToken cancellationToken = default);
    ValueTask<AudioData> PrepareAsync(
    AssetPath path,
    CancellationToken cancellationToken = default);

    IAudioBuffer LoadPrepared(
        AssetPath path,
        AudioData data);
    bool IsLoaded(AssetPath path);

    bool TryGet(
        AssetPath path,
        out IAudioBuffer buffer);

    bool Unload(AssetPath path);

    void UnloadAll();

    /// <summary>
    /// Releases owned audio buffers and waits for outstanding
    /// asynchronous data preparation to complete.
    /// Must be initiated from the audio execution context.
    /// Does not dispose the audio device or data provider.
    /// </summary>
    ValueTask ShutdownAsync();
}