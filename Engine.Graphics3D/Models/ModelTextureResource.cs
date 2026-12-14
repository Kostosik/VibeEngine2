using Engine.Graphics.Resources;

namespace Engine.Graphics3D.Models;

public sealed class ModelTextureResource : IDisposable
{
    private readonly ITextureManager _textureManager;

    private readonly Dictionary<
        (int TextureIndex, TextureColorSpace ColorSpace),
        TextureHandle> _textureHandles;

    private readonly TextureHandle[] _ownedHandles;

    private bool _disposeStarted;
    private bool _disposed;

    internal ModelTextureResource(
        ITextureManager textureManager,
        Dictionary<
            (int TextureIndex, TextureColorSpace ColorSpace),
            TextureHandle> textureHandles,
        List<TextureHandle> ownedHandles)
    {
        ArgumentNullException.ThrowIfNull(textureManager);
        ArgumentNullException.ThrowIfNull(textureHandles);
        ArgumentNullException.ThrowIfNull(ownedHandles);

        _textureManager = textureManager;

        _textureHandles = new Dictionary<
            (int TextureIndex, TextureColorSpace ColorSpace),
            TextureHandle>(textureHandles);

        _ownedHandles = ownedHandles.ToArray();

        var owned = new HashSet<TextureHandle>();

        foreach (var handle in _ownedHandles)
        {
            if (!handle.IsValid || !owned.Add(handle))
            {
                throw new ArgumentException(
                    "Owned texture handles must be valid and unique.",
                    nameof(ownedHandles));
            }
        }

        foreach (var entry in _textureHandles)
        {
            if (entry.Key.TextureIndex < 0 ||
                !Enum.IsDefined(entry.Key.ColorSpace) ||
                !entry.Value.IsValid ||
                !owned.Contains(entry.Value))
            {
                throw new ArgumentException(
                    "Texture mapping contains an invalid entry.",
                    nameof(textureHandles));
            }
        }
    }

    public TextureHandle GetTexture(
        int textureIndex,
        TextureColorSpace colorSpace)
    {
        EnsureNotDisposed();

        if (!TryGetTexture(textureIndex, colorSpace, out var texture))
        {
            throw new KeyNotFoundException(
                $"GPU texture for model texture {textureIndex} " +
                $"and color space {colorSpace} was not uploaded.");
        }

        return texture;
    }

    public bool TryGetTexture(
        int textureIndex,
        TextureColorSpace colorSpace,
        out TextureHandle texture)
    {
        EnsureNotDisposed();

        if (textureIndex < 0)
            throw new ArgumentOutOfRangeException(nameof(textureIndex));

        if (!Enum.IsDefined(colorSpace))
            throw new ArgumentOutOfRangeException(nameof(colorSpace));

        return _textureHandles.TryGetValue(
            (textureIndex, colorSpace),
            out texture);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposeStarted = true;

        var errors = new List<Exception>();

        for (var i = 0; i < _ownedHandles.Length; i++)
        {
            var handle = _ownedHandles[i];

            if (!handle.IsValid)
                continue;

            try
            {
                _textureManager.Destroy(handle);
                _ownedHandles[i] = TextureHandle.Invalid;
            }
            catch (Exception exception)
            {
                errors.Add(new InvalidOperationException(
                    $"Failed to destroy texture handle {handle.Value}.",
                    exception));
            }
        }

        if (errors.Count > 0)
        {
            throw new AggregateException(
                "One or more model textures could not be released.",
                errors);
        }

        _disposed = true;
    }

    private void EnsureNotDisposed()
    {
        if (_disposeStarted)
            throw new ObjectDisposedException(nameof(ModelTextureResource));
    }
}