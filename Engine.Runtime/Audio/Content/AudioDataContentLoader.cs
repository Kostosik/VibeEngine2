using Engine.Audio.Data;
using Engine.Audio.Loading;
using Engine.Content.Assets;
using Engine.Content.Loading;
using Engine.Core.Assets;

namespace Engine.Runtime.Audio.Content;

public sealed class AudioDataContentLoader
    : IContentLoader<AudioData>
{
    private readonly AudioLoader _loader;

    public AudioDataContentLoader(
        AudioLoader? loader = null)
    {
        _loader = loader ?? new AudioLoader();
    }

    public Type AssetType => typeof(AudioData);

    public bool CanLoad(ContentAsset asset)
    {
        return _loader.CanDecode(asset.Path);
    }

    public AudioData Load(
        AssetPath path,
        IContentLoadContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var data = context.ReadBytes(path);

        return _loader.Decode(data, path);
    }

    public async ValueTask<AudioData> LoadAsync(
        AssetPath path,
        IContentLoadContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        cancellationToken.ThrowIfCancellationRequested();

        var data = await context
            .ReadBytesAsync(path, cancellationToken)
            .ConfigureAwait(false);

        cancellationToken.ThrowIfCancellationRequested();

        var result = _loader.Decode(data, path);

        cancellationToken.ThrowIfCancellationRequested();

        return result;
    }

    object IContentLoader.Load(
        AssetPath path,
        IContentLoadContext context)
    {
        return Load(path, context);
    }
}