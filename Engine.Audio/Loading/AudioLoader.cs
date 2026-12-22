using Engine.Audio.Data;
using Engine.Core.Assets;

namespace Engine.Audio.Loading;

public sealed class AudioLoader
{
    private readonly IAudioDecoder[] _decoders;

    public AudioLoader()
        : this(Array.Empty<IAudioDecoder>())
    {
    }

    public AudioLoader(
        IEnumerable<IAudioDecoder> additionalDecoders)
    {
        ArgumentNullException.ThrowIfNull(
            additionalDecoders);

        var decoders = new List<IAudioDecoder>
        {
            new WavAudioDecoder()
        };

        foreach (var decoder in additionalDecoders)
        {
            ArgumentNullException.ThrowIfNull(decoder);

            decoders.Add(decoder);
        }

        _decoders = decoders.ToArray();
    }

    public AudioData Load(
        IAssetSource source,
        AssetPath path)
    {
        ArgumentNullException.ThrowIfNull(source);

        var decoder = ResolveDecoder(path);

        var data = source.Load(path);

        return DecodeCore(decoder, data, path);
    }

    public async ValueTask<AudioData> LoadAsync(
    IAssetSource source,
    AssetPath path,
    CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);

        cancellationToken.ThrowIfCancellationRequested();

        var decoder = ResolveDecoder(path);

        if (source is not IAsyncAssetSource asyncSource)
        {
            throw new NotSupportedException(
                "Asset source does not support asynchronous loading.");
        }

        var data = await asyncSource
            .LoadAsync(path, cancellationToken)
            .ConfigureAwait(false);

        cancellationToken.ThrowIfCancellationRequested();

        var result = DecodeCore(decoder, data, path);

        cancellationToken.ThrowIfCancellationRequested();

        return result;
    }
    public bool CanDecode(AssetPath path)
    {
        if (!path.IsValid)
        {
            return false;
        }

        foreach (var decoder in _decoders)
        {
            if (decoder.CanDecode(path))
            {
                return true;
            }
        }

        return false;
    }
    public AudioData Decode(
        ReadOnlyMemory<byte> data,
        AssetPath path)
    {
        var decoder = ResolveDecoder(path);

        return DecodeCore(decoder, data, path);
    }

    private IAudioDecoder ResolveDecoder(
        AssetPath path)
    {
        if (!path.IsValid)
        {
            throw new ArgumentException(
                "Asset path must be valid.",
                nameof(path));
        }

        IAudioDecoder? selected = null;

        foreach (var decoder in _decoders)
        {
            if (!decoder.CanDecode(path))
                continue;

            if (selected is not null)
            {
                throw new InvalidOperationException(
                    $"Multiple audio decoders support '{path}'.");
            }

            selected = decoder;
        }

        return selected
            ?? throw new NotSupportedException(
                $"No audio decoder supports '{path}'.");
    }

    private static AudioData DecodeCore(
        IAudioDecoder decoder,
        ReadOnlyMemory<byte> data,
        AssetPath path)
    {
        if (data.IsEmpty)
        {
            throw new InvalidDataException(
                $"Audio asset '{path}' is empty.");
        }

        var result = decoder.Decode(data, path);

        return result
            ?? throw new InvalidOperationException(
                $"Audio decoder returned null for '{path}'.");
    }
}