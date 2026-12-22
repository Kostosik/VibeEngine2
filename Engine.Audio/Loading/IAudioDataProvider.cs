using Engine.Audio.Data;
using Engine.Core.Assets;

namespace Engine.Audio.Loading;

public interface IAudioDataProvider
{
    AudioData Load(AssetPath path);

    ValueTask<AudioData> LoadAsync(
        AssetPath path,
        CancellationToken cancellationToken = default);
}