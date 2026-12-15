using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Engine.Graphics.Resources;
using Engine.Graphics.WebGL.Interop;

namespace Engine.Graphics.WebGL.Resources;

[SupportedOSPlatform("browser")]
public sealed class WebGLTextureManager :
    ITextureManager,
    IDisposable
{
    private sealed class Entry
    {
        public required JSObject NativeTexture { get; init; }

        public required TextureDescription Description { get; init; }
    }

    private readonly WebGLContextApi _api;

    private readonly Dictionary<TextureHandle, Entry> _textures = new();

    private readonly float _maxAnisotropy;

    private uint _nextHandle = 1;
    private bool _disposed;

    public WebGLTextureManager(WebGLGraphicsDeviceContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _api = context.Api;

        var maxAnisotropy = _api.GetMaxAnisotropy();

        _maxAnisotropy =
            float.IsFinite(maxAnisotropy) && maxAnisotropy > 0
                ? MathF.Max(1.0f, maxAnisotropy)
                : 0.0f;
    }

    public TextureHandle Create(TextureDescription description)
    {
        ThrowIfDisposed();

        if (description.GenerateMipmaps)
        {
            throw new InvalidOperationException(
                "Mipmaps require pixel data. Use Create(TextureData) instead.");
        }

        Validate(description);

        return CreateInternal(
            description,
            Array.Empty<byte>(),
            hasPixelData: false);
    }

    public TextureHandle Create(TextureData data)
    {
        ThrowIfDisposed();

        ArgumentNullException.ThrowIfNull(data);

        Validate(data.Description);

        var format = GetFormat(data.Description);

        var expectedSize =
            (long)data.Width *
            data.Height *
            format.BytesPerPixel;

        if (data.Pixels.Length != expectedSize)
        {
            throw new ArgumentException(
                $"Invalid pixel data size. Expected {expectedSize} bytes, " +
                $"but received {data.Pixels.Length} bytes.",
                nameof(data));
        }

        return CreateInternal(
            data.Description,
            data.Pixels.ToArray(),
            hasPixelData: true);
    }

    private TextureHandle CreateInternal(
        TextureDescription description,
        byte[] pixels,
        bool hasPixelData)
    {
        var format = GetFormat(description);
        var sampler = description.EffectiveSampler;

        ValidateAnisotropy(sampler.Anisotropy);

        var anisotropy = sampler.Anisotropy > 1.0f
            ? MathF.Min(sampler.Anisotropy, _maxAnisotropy)
            : 1.0f;

        var nativeTexture = _api.CreateTexture(
            description.Width,
            description.Height,
            format.InternalFormat,
            format.PixelFormat,
            format.PixelType,
            ToWebGLFilter(sampler.Minification),
            ToWebGLFilter(sampler.Magnification),
            ToWebGLWrapMode(sampler.WrapS),
            ToWebGLWrapMode(sampler.WrapT),
            anisotropy,
            pixels,
            hasPixelData,
            description.GenerateMipmaps);

        TextureHandle resourceHandle = TextureHandle.Invalid;

        try
        {
            resourceHandle = CreateHandle();

            _textures.Add(
                resourceHandle,
                new Entry
                {
                    NativeTexture = nativeTexture,
                    Description = description
                });

            return resourceHandle;
        }
        catch
        {
            DeleteNativeTexture(nativeTexture);
            throw;
        }
    }

    public bool Exists(TextureHandle texture)
    {
        ThrowIfDisposed();

        return texture.IsValid &&
               _textures.ContainsKey(texture);
    }

    public TextureDescription GetDescription(TextureHandle texture)
    {
        ThrowIfDisposed();

        if (!texture.IsValid ||
            !_textures.TryGetValue(texture, out var entry))
        {
            throw new KeyNotFoundException(
                $"Texture '{texture.Value}' does not exist.");
        }

        return entry.Description;
    }

    public void Destroy(TextureHandle texture)
    {
        ThrowIfDisposed();

        if (!texture.IsValid ||
            !_textures.TryGetValue(texture, out var entry))
        {
            return;
        }

        DeleteNativeTexture(entry.NativeTexture);

        _textures.Remove(texture);
    }

    private void DeleteNativeTexture(JSObject nativeTexture)
    {
        try
        {
            _api.DeleteTexture(nativeTexture);
        }
        finally
        {
            nativeTexture.Dispose();
        }
    }

    private TextureHandle CreateHandle()
    {
        if (_nextHandle == 0)
        {
            throw new InvalidOperationException(
                "Texture handle space is exhausted.");
        }

        var value = _nextHandle;

        _nextHandle = value == uint.MaxValue
            ? 0
            : value + 1;

        return new TextureHandle(value);
    }

    private static (
        int InternalFormat,
        int PixelFormat,
        int PixelType,
        int BytesPerPixel) GetFormat(
            TextureDescription description)
    {
        return (description.Format, description.ColorSpace) switch
        {
            (TextureFormat.Rgba8, TextureColorSpace.Linear) =>
                (0x8058, 0x1908, 0x1401, 4),

            (TextureFormat.Rgba8, TextureColorSpace.Srgb) =>
                (0x8C43, 0x1908, 0x1401, 4),

            (TextureFormat.Rgba16Float, TextureColorSpace.Linear) =>
                (0x881A, 0x1908, 0x140B, 8),

            (TextureFormat.Depth32Float, TextureColorSpace.Linear) =>
                (0x8CAC, 0x1902, 0x1406, 4),

            _ => throw new ArgumentException(
                "Unsupported texture format and color space combination.",
                nameof(description))
        };
    }

    private static int ToWebGLFilter(TextureFilter filter)
    {
        return filter switch
        {
            TextureFilter.Nearest =>
                0x2600,

            TextureFilter.Linear =>
                0x2601,

            TextureFilter.NearestMipmapNearest =>
                0x2700,

            TextureFilter.LinearMipmapNearest =>
                0x2701,

            TextureFilter.NearestMipmapLinear =>
                0x2702,

            TextureFilter.LinearMipmapLinear =>
                0x2703,

            _ => throw new ArgumentOutOfRangeException(nameof(filter))
        };
    }

    private static int ToWebGLWrapMode(TextureWrapMode mode)
    {
        return mode switch
        {
            TextureWrapMode.ClampToEdge =>
                0x812F,

            TextureWrapMode.Repeat =>
                0x2901,

            TextureWrapMode.MirroredRepeat =>
                0x8370,

            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        };
    }

    private void ValidateAnisotropy(float anisotropy)
    {
        if (!float.IsFinite(anisotropy) || anisotropy < 1.0f)
        {
            throw new ArgumentOutOfRangeException(
                nameof(anisotropy),
                "Anisotropy must be finite and greater than or equal to 1.");
        }

        if (anisotropy > 1.0f && _maxAnisotropy <= 1.0f)
        {
            throw new NotSupportedException(
                "Anisotropic filtering is not supported by this WebGL2 device.");
        }
    }

    private static void ValidateSampler(
        TextureSamplerDescription sampler,
        bool generateMipmaps)
    {
        if (!Enum.IsDefined(sampler.Minification))
        {
            throw new ArgumentOutOfRangeException(nameof(sampler));
        }

        if (sampler.Magnification is not TextureFilter.Nearest
            and not TextureFilter.Linear)
        {
            throw new ArgumentOutOfRangeException(
                nameof(sampler),
                "Magnification supports only Nearest and Linear filters.");
        }

        if (!Enum.IsDefined(sampler.WrapS))
        {
            throw new ArgumentOutOfRangeException(nameof(sampler));
        }

        if (!Enum.IsDefined(sampler.WrapT))
        {
            throw new ArgumentOutOfRangeException(nameof(sampler));
        }

        if (!float.IsFinite(sampler.Anisotropy) ||
            sampler.Anisotropy < 1.0f)
        {
            throw new ArgumentOutOfRangeException(
                nameof(sampler),
                "Anisotropy must be finite and greater than or equal to 1.");
        }

        var usesMipmaps = sampler.Minification is
            TextureFilter.NearestMipmapNearest or
            TextureFilter.LinearMipmapNearest or
            TextureFilter.NearestMipmapLinear or
            TextureFilter.LinearMipmapLinear;

        if (usesMipmaps && !generateMipmaps)
        {
            throw new ArgumentException(
                "Mipmap filtering requires GenerateMipmaps to be enabled.",
                nameof(sampler));
        }
    }

    private static void Validate(TextureDescription description)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
            description.Width);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
            description.Height);

        if (!Enum.IsDefined(description.Format))
        {
            throw new ArgumentOutOfRangeException(
                nameof(description.Format));
        }

        if (!Enum.IsDefined(description.ColorSpace))
        {
            throw new ArgumentOutOfRangeException(
                nameof(description.ColorSpace));
        }

        // Проверяем сочетание формата и цветового пространства.
        _ = GetFormat(description);

        ValidateSampler(
            description.EffectiveSampler,
            description.GenerateMipmaps);
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        var errors = new List<Exception>();

        foreach (var entry in _textures.Values)
        {
            try
            {
                DeleteNativeTexture(entry.NativeTexture);
            }
            catch (Exception exception)
            {
                errors.Add(exception);
            }
        }

        _textures.Clear();
        _disposed = true;

        if (errors.Count > 0)
        {
            throw new AggregateException(
                "One or more WebGL textures could not be released.",
                errors);
        }
    }

    internal JSObject GetNativeTexture(TextureHandle texture)
    {
        ThrowIfDisposed();

        if (!texture.IsValid ||
            !_textures.TryGetValue(texture, out var entry))
        {
            throw new KeyNotFoundException(
                $"Texture '{texture.Value}' does not exist.");
        }

        return entry.NativeTexture;
    }
}