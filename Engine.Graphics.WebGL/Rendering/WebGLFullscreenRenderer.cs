using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Engine.Core.Math;
using Engine.Graphics.Rendering;
using Engine.Graphics.Resources;
using Engine.Graphics.WebGL.Interop;
using Engine.Graphics.WebGL.Resources;

namespace Engine.Graphics.WebGL.Rendering;

[SupportedOSPlatform("browser")]
internal sealed class WebGLFullscreenRenderer : IDisposable
{
    private readonly WebGLContextApi _api;
    private readonly WebGLShaderResourceBinder _resourceBinder;
    private readonly JSObject _vertexArray;

    private readonly WebGLShaderProgram _copyShader;
    private readonly WebGLShaderProgram _presentShader;

    private const string FullscreenVertexShader = """
    #version 300 es

    out vec2 vTexCoord;

    void main()
    {
        vec2 position;

        if (gl_VertexID == 0)
            position = vec2(-1.0, -1.0);
        else if (gl_VertexID == 1)
            position = vec2(3.0, -1.0);
        else
            position = vec2(-1.0, 3.0);

        vTexCoord = position * 0.5 + 0.5;
        gl_Position = vec4(position, 0.0, 1.0);
    }
    """;

    private const string CopyFragmentShader = """
    #version 300 es
    precision highp float;

    in vec2 vTexCoord;
    uniform sampler2D uSource;

    out vec4 FragColor;

    void main()
    {
        FragColor = texture(uSource, vTexCoord);
    }
    """;

    private const string PresentFragmentShader = """
    #version 300 es
    precision highp float;

    in vec2 vTexCoord;
    uniform sampler2D uSource;

    out vec4 FragColor;

    float LinearToSrgb(float value)
    {
        return value <= 0.0031308
            ? value * 12.92
            : 1.055 * pow(max(value, 0.0), 1.0 / 2.4) - 0.055;
    }

    void main()
    {
        vec4 color = texture(uSource, vTexCoord);

        FragColor = vec4(
            LinearToSrgb(color.r),
            LinearToSrgb(color.g),
            LinearToSrgb(color.b),
            color.a);
    }
    """;



    private bool _disposed;

    public WebGLFullscreenRenderer(
        WebGLGraphicsDeviceContext context,
        WebGLTextureManager textures)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(textures);

        _api = context.Api;

        _resourceBinder = new WebGLShaderResourceBinder(
            context,
            textures);

        try
        {
            _vertexArray = _api.CreateVertexArray();
            _copyShader = CreateInternalShader(CopyFragmentShader);
            _presentShader = CreateInternalShader(PresentFragmentShader);
        }
        catch
        {
            _resourceBinder.Dispose();
            throw;
        }
    }

    public void DrawWithResources(
        WebGLShaderProgram shader,
        IReadOnlyList<FullscreenPassTextureBinding> inputs,
        int width,
        int height,
        Action<IShaderParameterWriter>? applyParameters)
    {
        DrawCore(
            shader,
            inputs,
            width,
            height,
            applyParameters,
            applySamplers: true);
    }

    public void Draw(
        WebGLShaderProgram shader,
        TextureHandle source,
        int width,
        int height,
        Action<IShaderParameterWriter>? applyParameters = null)
    {
        DrawCore(
            shader,
            [
                new FullscreenPassTextureBinding(
                    FullscreenShaderSource.SourceTextureUniform,
                    source,
                    TextureSamplerDescription.Default)
            ],
            width,
            height,
            applyParameters,
            applySamplers: false);
    }

    private void DrawCore(
        WebGLShaderProgram shader,
        IReadOnlyList<FullscreenPassTextureBinding> inputs,
        int width,
        int height,
        Action<IShaderParameterWriter>? applyParameters,
        bool applySamplers)
    {
        ThrowIfDisposed();

        ArgumentNullException.ThrowIfNull(shader);
        ArgumentNullException.ThrowIfNull(inputs);

        if (inputs.Count == 0)
        {
            throw new ArgumentException(
                "At least one texture input is required.",
                nameof(inputs));
        }

        if (width < 0 ||
            height < 0 ||
            (width == 0) != (height == 0))
        {
            throw new ArgumentOutOfRangeException(
                nameof(width),
                "Width and height must both be zero or both be positive.");
        }

        var names = new HashSet<string>(StringComparer.Ordinal);

        foreach (var input in inputs)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(input.Name);

            if (!input.Texture.IsValid)
            {
                throw new ArgumentException(
                    $"Texture input '{input.Name}' is invalid.",
                    nameof(inputs));
            }

            if (!names.Add(input.Name))
            {
                throw new ArgumentException(
                    $"Texture input '{input.Name}' is duplicated.",
                    nameof(inputs));
            }
        }

        var shaderStarted = false;
        var bindingsStarted = false;

        try
        {
            shader.Use();
            shaderStarted = true;

            if (width > 0 && height > 0)
            {
                shader.TrySetVector2(
                    FullscreenShaderSource.ResolutionUniform,
                    new Vector2(width, height));
            }

            _resourceBinder.Begin(shader);
            bindingsStarted = true;

            foreach (var input in inputs)
            {
                _resourceBinder.SetTexture(
                    input.Name,
                    input.Texture);

                if (applySamplers)
                {
                    _resourceBinder.SetSampler(
                        input.Name,
                        input.Sampler);
                }
            }

            applyParameters?.Invoke(shader);

            _api.DrawFullscreen(_vertexArray);
        }
        finally
        {
            try
            {
                if (bindingsStarted)
                {
                    _resourceBinder.End();
                }
            }
            finally
            {
                if (shaderStarted)
                {
                    shader.StopUsing();
                }
            }
        }
    }

    public void DrawCopy(
    TextureHandle source,
    int width,
    int height)
    {
        Draw(
            _copyShader,
            source,
            width,
            height);
    }

    public void DrawPresent(
        TextureHandle source,
        int width,
        int height)
    {
        Draw(
            _presentShader,
            source,
            width,
            height);
    }

    private WebGLShaderProgram CreateInternalShader(
    string fragmentSource)
    {
        var nativeProgram = _api.CreateProgram(
            FullscreenVertexShader,
            fragmentSource);

        try
        {
            return new WebGLShaderProgram(
                _api,
                nativeProgram);
        }
        catch
        {
            try
            {
                _api.DeleteProgram(nativeProgram);
            }
            finally
            {
                nativeProgram.Dispose();
            }

            throw;
        }
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(
            _disposed,
            this);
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
            _resourceBinder.Dispose();
        }
        catch (Exception exception)
        {
            errors.Add(exception);
        }

        try
        {
            _api.DeleteVertexArray(_vertexArray);
        }
        catch (Exception exception)
        {
            errors.Add(exception);
        }

        try
        {
            _vertexArray.Dispose();
        }
        catch (Exception exception)
        {
            errors.Add(exception);
        }
        try
        {
            _copyShader.Dispose();
        }
        catch (Exception exception)
        {
            errors.Add(exception);
        }
        try
        {
            _presentShader.Dispose();
        }
        catch (Exception exception)
        {
            errors.Add(exception);
        }
        _disposed = true;

        if (errors.Count > 0)
        {
            throw new AggregateException(
                "WebGL fullscreen renderer could not be fully released.",
                errors);
        }
    }
}