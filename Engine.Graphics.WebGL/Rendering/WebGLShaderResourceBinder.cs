using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Engine.Graphics.Rendering;
using Engine.Graphics.Resources;
using Engine.Graphics.WebGL.Interop;
using Engine.Graphics.WebGL.Resources;

namespace Engine.Graphics.WebGL.Rendering;

[SupportedOSPlatform("browser")]
internal sealed class WebGLShaderResourceBinder :
    IShaderResourceBinder,
    IDisposable
{
    private readonly WebGLContextApi _api;
    private readonly WebGLTextureManager _textures;
    private readonly int _maxTextureUnits;
    private readonly float _maxAnisotropy;

    private readonly Dictionary<string, int> _textureUnits =
        new(StringComparer.Ordinal);

    private readonly HashSet<string> _configuredSamplers =
        new(StringComparer.Ordinal);

    private readonly List<int> _activeUnits = [];

    private readonly Dictionary<TextureSamplerDescription, JSObject> _samplers = [];

    private WebGLShaderProgram? _shader;

    private int _nextTextureUnit;
    private bool _disposed;

    public WebGLShaderResourceBinder(
        WebGLGraphicsDeviceContext context,
        WebGLTextureManager textures)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(textures);

        _api = context.Api;
        _textures = textures;

        _maxTextureUnits = _api.GetMaxTextureImageUnits();

        if (_maxTextureUnits <= 0)
        {
            throw new NotSupportedException(
                "WebGL2 does not expose fragment texture units.");
        }

        var maxAnisotropy = _api.GetMaxAnisotropy();

        _maxAnisotropy =
            float.IsFinite(maxAnisotropy) && maxAnisotropy >= 1.0f
                ? maxAnisotropy
                : 1.0f;
    }

    public void Begin(WebGLShaderProgram shader)
    {
        ThrowIfDisposed();

        ArgumentNullException.ThrowIfNull(shader);

        if (_shader is not null)
        {
            throw new InvalidOperationException(
                "Shader resource binding is already active.");
        }

        _shader = shader;
        _nextTextureUnit = 0;
    }

    public void SetTexture(
        string name,
        TextureHandle texture)
    {
        EnsureActive();

        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        if (!texture.IsValid)
        {
            throw new ArgumentException(
                "Texture handle is invalid.",
                nameof(texture));
        }

        if (_textureUnits.ContainsKey(name))
        {
            throw new InvalidOperationException(
                $"Texture '{name}' is already bound.");
        }

        if (_nextTextureUnit >= _maxTextureUnits)
        {
            throw new NotSupportedException(
                $"Shader exceeds the available " +
                $"{_maxTextureUnits} fragment texture units.");
        }

        var nativeTexture = _textures.GetNativeTexture(texture);
        var unit = _nextTextureUnit;

        _api.BindTextureUnit(
            unit,
            nativeTexture);

        try
        {
            // Shader must already be active.
            // This assigns the sampler uniform to the texture unit.
            _shader!.SetInt32(name, unit);
        }
        catch (Exception exception)
        {
            try
            {
                _api.UnbindTextureUnit(unit);
            }
            catch (Exception cleanupException)
            {
                throw new AggregateException(
                    "Shader texture binding failed and cleanup also failed.",
                    exception,
                    cleanupException);
            }

            throw;
        }

        _textureUnits.Add(name, unit);
        _activeUnits.Add(unit);

        _nextTextureUnit++;
    }

    public void SetSampler(
        string name,
        TextureSamplerDescription sampler)
    {
        EnsureActive();

        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        if (!_textureUnits.TryGetValue(name, out var unit))
        {
            throw new InvalidOperationException(
                $"Texture '{name}' must be bound before its sampler.");
        }

        if (_configuredSamplers.Contains(name))
        {
            throw new InvalidOperationException(
                $"Sampler for '{name}' is already configured.");
        }

        var nativeSampler = GetOrCreateSampler(sampler);

        _api.BindSampler(
            unit,
            nativeSampler);

        _configuredSamplers.Add(name);
    }

    private JSObject GetOrCreateSampler(
        TextureSamplerDescription description)
    {
        ValidateSampler(description);

        if (_samplers.TryGetValue(description, out var existing))
        {
            return existing;
        }

        var anisotropy = description.Anisotropy > 1.0f
            ? MathF.Min(description.Anisotropy, _maxAnisotropy)
            : 1.0f;

        var nativeSampler = _api.CreateSampler(
            ToWebGLFilter(description.Minification),
            ToWebGLFilter(description.Magnification),
            ToWebGLWrapMode(description.WrapS),
            ToWebGLWrapMode(description.WrapT),
            anisotropy);

        try
        {
            _samplers.Add(
                description,
                nativeSampler);

            return nativeSampler;
        }
        catch
        {
            DeleteNativeSampler(nativeSampler);
            throw;
        }
    }

    private void ValidateSampler(
        TextureSamplerDescription sampler)
    {
        if (!Enum.IsDefined(sampler.Minification) ||
            !Enum.IsDefined(sampler.Magnification) ||
            !Enum.IsDefined(sampler.WrapS) ||
            !Enum.IsDefined(sampler.WrapT))
        {
            throw new ArgumentOutOfRangeException(
                nameof(sampler),
                "Sampler contains unsupported parameters.");
        }

        if (sampler.Magnification is not TextureFilter.Nearest
            and not TextureFilter.Linear)
        {
            throw new ArgumentOutOfRangeException(
                nameof(sampler),
                "Magnification supports only Nearest and Linear.");
        }

        if (!float.IsFinite(sampler.Anisotropy) ||
            sampler.Anisotropy < 1.0f)
        {
            throw new ArgumentOutOfRangeException(
                nameof(sampler),
                "Anisotropy must be finite and at least 1.");
        }

        if (sampler.Anisotropy > 1.0f &&
            _maxAnisotropy <= 1.0f)
        {
            throw new NotSupportedException(
                "Anisotropic filtering is not supported.");
        }
    }

    private static int ToWebGLFilter(TextureFilter filter)
    {
        return filter switch
        {
            TextureFilter.Nearest => 0x2600,
            TextureFilter.Linear => 0x2601,

            TextureFilter.NearestMipmapNearest => 0x2700,
            TextureFilter.LinearMipmapNearest => 0x2701,
            TextureFilter.NearestMipmapLinear => 0x2702,
            TextureFilter.LinearMipmapLinear => 0x2703,

            _ => throw new ArgumentOutOfRangeException(nameof(filter))
        };
    }

    private static int ToWebGLWrapMode(TextureWrapMode mode)
    {
        return mode switch
        {
            TextureWrapMode.ClampToEdge => 0x812F,
            TextureWrapMode.Repeat => 0x2901,
            TextureWrapMode.MirroredRepeat => 0x8370,

            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        };
    }

    public void End()
    {
        if (_shader is null)
        {
            return;
        }

        var errors = new List<Exception>();

        foreach (var unit in _activeUnits)
        {
            try
            {
                _api.UnbindSampler(unit);
            }
            catch (Exception exception)
            {
                errors.Add(exception);
            }

            try
            {
                _api.UnbindTextureUnit(unit);
            }
            catch (Exception exception)
            {
                errors.Add(exception);
            }
        }

        _textureUnits.Clear();
        _configuredSamplers.Clear();
        _activeUnits.Clear();

        _nextTextureUnit = 0;
        _shader = null;

        if (errors.Count > 0)
        {
            throw new AggregateException(
                "WebGL shader resource bindings could not be fully released.",
                errors);
        }
    }

    private void EnsureActive()
    {
        ThrowIfDisposed();

        if (_shader is null)
        {
            throw new InvalidOperationException(
                "Shader resource binding has not been started.");
        }
    }

    private void DeleteNativeSampler(JSObject sampler)
    {
        try
        {
            _api.DeleteSampler(sampler);
        }
        finally
        {
            sampler.Dispose();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        var errors = new List<Exception>();

        try
        {
            End();
        }
        catch (Exception exception)
        {
            errors.Add(exception);
        }

        foreach (var sampler in _samplers.Values)
        {
            try
            {
                DeleteNativeSampler(sampler);
            }
            catch (Exception exception)
            {
                errors.Add(exception);
            }
        }

        _samplers.Clear();
        _disposed = true;

        if (errors.Count > 0)
        {
            throw new AggregateException(
                "WebGL sampler resources could not be fully released.",
                errors);
        }
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }
}