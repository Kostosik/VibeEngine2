using Engine.Audio.Data;
using Engine.Audio.Loading;
using Engine.Content;
using Engine.Core.Assets;

namespace Engine.Runtime.Audio.Content;

public sealed class ContentAudioDataProvider
    : IAudioDataProvider
{
    private readonly IContentManager _content;

    public ContentAudioDataProvider(
        IContentManager content)
    {
        ArgumentNullException.ThrowIfNull(content);

        _content = content;
    }

    public AudioData Load(AssetPath path)
    {
        var data = _content.Load<AudioData>(path);

        _content.Unload<AudioData>(path);

        return data;
    }

    public async ValueTask<AudioData> LoadAsync(
        AssetPath path,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var data = await _content
            .LoadAsync<AudioData>(path, cancellationToken)
            .ConfigureAwait(false);

        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            return data;
        }
        finally
        {
            _content.Unload<AudioData>(path);
        }
    }
}