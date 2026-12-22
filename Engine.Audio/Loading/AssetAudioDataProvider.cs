using Engine.Audio.Data;
using Engine.Core.Assets;

namespace Engine.Audio.Loading;

public sealed class AssetAudioDataProvider :
    IAudioDataProvider
{
    private readonly IAssetSource _source;
    private readonly AudioLoader _loader;

    public AssetAudioDataProvider(
        IAssetSource source,
        AudioLoader? loader = null)
    {
        ArgumentNullException.ThrowIfNull(source);

        _source = source;
        _loader = loader ?? new AudioLoader();
    }

    public AudioData Load(AssetPath path)
    {
        return _loader.Load(_source, path);
    }

    public ValueTask<AudioData> LoadAsync(
        AssetPath path,
        CancellationToken cancellationToken = default)
    {
        return _loader.LoadAsync(
            _source,
            path,
            cancellationToken);
    }
}