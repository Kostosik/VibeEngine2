using Engine.Camera;
using Engine.Core.Math;
using Engine.Graphics.Commands;
using Engine.Graphics.Resources;
using Engine.Graphics.WebGL.Interop;
using Engine.Graphics.WebGL.Resources;
using Engine.Graphics2D.Commands;
using Engine.Graphics2D.Rendering;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

namespace Engine.Graphics.WebGL.Rendering;

[SupportedOSPlatform("browser")]
internal sealed class WebGLTextureRenderer : IDisposable
{
    private const int MaxQuadsPerBatch = 1024;
    private const int VerticesPerQuad = 6;
    private const int FloatsPerVertex = 8;
    private const int VertexStrideBytes = FloatsPerVertex * sizeof(float);

    private const int MaxVertexCount =
        MaxQuadsPerBatch * VerticesPerQuad;

    private readonly WebGLContextApi _api;
    private readonly WebGLTextureManager _textures;
    private readonly WebGLGraphicsBufferManager _buffers;
    private readonly Camera2D _camera;

    private readonly WebGLShaderProgram _shader = null!;
    private readonly JSObject _vertexArray = null!;
    private readonly GraphicsBufferHandle _vertexBuffer;

    private readonly float[] _vertices =
        new float[MaxVertexCount * FloatsPerVertex];

    private TextureHandle _batchTexture;

    private int _vertexCount;
    private int _renderWidth;
    private int _renderHeight;

    private bool _frameActive;
    private bool _disposed;

    public WebGLTextureRenderer(
        WebGLGraphicsDeviceContext context,
        WebGLTextureManager textures,
        WebGLGraphicsBufferManager buffers,
        Camera2D camera)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(textures);
        ArgumentNullException.ThrowIfNull(buffers);
        ArgumentNullException.ThrowIfNull(camera);

        _api = context.Api;
        _textures = textures;
        _buffers = buffers;
        _camera = camera;

        WebGLShaderProgram? shader = null;
        JSObject? vertexArray = null;
        var vertexBuffer = GraphicsBufferHandle.Invalid;

        try
        {
            var nativeProgram = _api.CreateProgram(
                VertexShaderSource,
                FragmentShaderSource);

            try
            {
                shader = new WebGLShaderProgram(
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

            vertexArray = _api.CreateVertexArray();

            vertexBuffer = _buffers.Create(
                new GraphicsBufferDescription(
                    GraphicsBufferType.Vertex,
                    _vertices.Length * sizeof(float),
                    GraphicsBufferUsage.Dynamic));

            _api.ConfigureTextureVertexArray(
                vertexArray,
                _buffers.GetNativeBuffer(vertexBuffer),
                VertexStrideBytes);

            shader.Use();

            try
            {
                shader.SetInt32("uTexture", 0);
            }
            finally
            {
                shader.StopUsing();
            }

            _shader = shader;
            _vertexArray = vertexArray;
            _vertexBuffer = vertexBuffer;
        }
        catch
        {
            try
            {
                shader?.Dispose();
            }
            catch
            {
                // Сохраняем исходную ошибку конструктора.
            }

            if (vertexArray is not null)
            {
                try
                {
                    _api.DeleteVertexArray(vertexArray);
                }
                catch
                {
                    // Сохраняем исходную ошибку конструктора.
                }

                try
                {
                    vertexArray.Dispose();
                }
                catch
                {
                    // Сохраняем исходную ошибку конструктора.
                }
            }

            if (vertexBuffer.IsValid)
            {
                try
                {
                    _buffers.Destroy(vertexBuffer);
                }
                catch
                {
                    // Сохраняем исходную ошибку конструктора.
                }
            }

            throw;
        }
    }

    public void Begin(
        int renderWidth,
        int renderHeight)
    {
        ThrowIfDisposed();

        ValidateSize(renderWidth, renderHeight);

        if (_frameActive)
        {
            throw new InvalidOperationException(
                "WebGL texture renderer is already active.");
        }

        _renderWidth = renderWidth;
        _renderHeight = renderHeight;

        _vertexCount = 0;
        _batchTexture = TextureHandle.Invalid;

        _shader.Use();

        try
        {
            _shader.SetVector2(
                "uResolution",
                new Vector2(renderWidth, renderHeight));

            _frameActive = true;
        }
        catch
        {
            _shader.StopUsing();
            throw;
        }
    }

    public void Draw(DrawTextureCommand command)
    {
        ThrowIfDisposed();
        EnsureFrameActive();

        AddScreenQuad(
            command.Texture,
            command.Position,
            command.Size,
            command.UV,
            0.0f);
    }

    public void Draw(DrawUiTextureCommand command)
    {
        ThrowIfDisposed();
        EnsureFrameActive();

        if (command.ClipRect.HasValue ||
            command.ClipRegion is not null)
        {
            throw new NotSupportedException(
                "WebGL texture renderer does not support UI clipping yet.");
        }

        AddScreenQuad(
            command.Texture,
            command.Position,
            command.Size,
            command.UV,
            command.RotationDegrees,
            command.EffectiveTint);
    }

    public void DrawWorld(DrawWorldTextureCommand command)
    {
        DrawWorld(
            new DrawWorldTextureData(
                command.Texture,
                command.Position,
                command.Size,
                command.UV,
                command.Layer,
                command.RotationDegrees)
            {
                NormalTransform = command.NormalTransform,
                Material = command.Material
            });
    }

    public void DrawWorld(DrawWorldTextureData command)
    {
        ThrowIfDisposed();
        EnsureFrameActive();

        if (command.Size.X <= 0.0f ||
            command.Size.Y <= 0.0f)
        {
            return;
        }

        // Position задаёт нижний левый угол в World Space.
        var worldTopLeft =
            command.Position +
            new Vector2(0.0f, command.Size.Y);

        var screenTopLeft =
            _camera.WorldToScreen(worldTopLeft);

        var screenSize =
            command.Size * _camera.Zoom;

        var transform = new CameraRenderTargetTransform2D(
            _camera,
            _renderWidth,
            _renderHeight);

        var quad = transform.CameraScreenQuadToTarget(
            screenTopLeft,
            screenSize,
            command.RotationDegrees);

        AddQuad(
            command.Texture,
            quad,
            command.UV);
    }

    private void AddScreenQuad(
        TextureHandle texture,
        Vector2 position,
        Vector2 size,
        Rectangle uv,
        float rotationDegrees,
        UiColor? tint = null)
    {
        if (size.X <= 0.0f || size.Y <= 0.0f)
        {
            return;
        }

        var right = position.X + size.X;
        var bottom = position.Y + size.Y;

        var origin = new Vector2(
            position.X + size.X * 0.5f,
            position.Y + size.Y * 0.5f);

        var quad = new CameraRenderTargetQuad2D(
            RotatePoint(
                position,
                origin,
                rotationDegrees),

            RotatePoint(
                new Vector2(right, position.Y),
                origin,
                rotationDegrees),

            RotatePoint(
                new Vector2(right, bottom),
                origin,
                rotationDegrees),

            RotatePoint(
                new Vector2(position.X, bottom),
                origin,
                rotationDegrees));

        AddQuad(texture, quad, uv, tint);
    }

    private void AddQuad(
        TextureHandle texture,
        CameraRenderTargetQuad2D quad,
        Rectangle uv,
        UiColor? tint = null)
    {
        if (!texture.IsValid ||
            !_textures.Exists(texture))
        {
            return;
        }

        if (_vertexCount + VerticesPerQuad > MaxVertexCount)
        {
            Flush();
        }

        if (_batchTexture.IsValid &&
            _batchTexture != texture)
        {
            Flush();
        }

        _batchTexture = texture;

        for (var i = 0; i < VerticesPerQuad; i++)
        {
            var vertex = quad.GetVertex(i, uv);

            AddVertex(
                vertex.Position,
                vertex.UV,
                tint);
        }
    }

    private void AddVertex(
        Vector2 position,
        Vector2 uv,
        UiColor? tint = null)
    {
        var color = tint ?? UiColor.White;

        var index = _vertexCount * FloatsPerVertex;

        _vertices[index] = position.X;
        _vertices[index + 1] = position.Y;
        _vertices[index + 2] = uv.X;
        _vertices[index + 3] = uv.Y;

        _vertices[index + 4] = color.R / 255.0f;
        _vertices[index + 5] = color.G / 255.0f;
        _vertices[index + 6] = color.B / 255.0f;
        _vertices[index + 7] = color.A / 255.0f;

        _vertexCount++;
    }

    private void Flush()
    {
        if (_vertexCount == 0)
        {
            _batchTexture = TextureHandle.Invalid;
            return;
        }

        if (!_batchTexture.IsValid ||
            !_textures.Exists(_batchTexture))
        {
            throw new InvalidOperationException(
                "The active WebGL texture batch references a missing texture.");
        }

        var data = MemoryMarshal.AsBytes(
            _vertices.AsSpan(
                0,
                _vertexCount * FloatsPerVertex));

        _buffers.Update(
            _vertexBuffer,
            data);

        _api.DrawTextureBatch(
            _vertexArray,
            _textures.GetNativeTexture(_batchTexture),
            _vertexCount);

        _vertexCount = 0;
        _batchTexture = TextureHandle.Invalid;
    }

    public void End()
    {
        ThrowIfDisposed();

        if (!_frameActive)
        {
            return;
        }

        try
        {
            Flush();
        }
        finally
        {
            _frameActive = false;
            _shader.StopUsing();
        }
    }

    private static Vector2 RotatePoint(
        Vector2 point,
        Vector2 origin,
        float rotationDegrees)
    {
        if (MathF.Abs(rotationDegrees) < 0.0001f)
        {
            return point;
        }

        var radians = rotationDegrees * (MathF.PI / 180.0f);
        var cos = MathF.Cos(radians);
        var sin = MathF.Sin(radians);

        var dx = point.X - origin.X;
        var dy = point.Y - origin.Y;

        return new Vector2(
            origin.X + dx * cos - dy * sin,
            origin.Y + dx * sin + dy * cos);
    }

    private static void ValidateSize(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
    }

    private void EnsureFrameActive()
    {
        if (!_frameActive)
        {
            throw new InvalidOperationException(
                "WebGL texture renderer has not begun.");
        }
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

        try
        {
            if (_frameActive)
            {
                End();
            }
        }
        catch (Exception exception)
        {
            errors.Add(exception);
        }

        try
        {
            _shader.Dispose();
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
            _buffers.Destroy(_vertexBuffer);
        }
        catch (Exception exception)
        {
            errors.Add(exception);
        }

        _disposed = true;

        if (errors.Count > 0)
        {
            throw new AggregateException(
                "WebGL texture renderer could not be fully released.",
                errors);
        }
    }

    private const string VertexShaderSource = """
    #version 300 es

    precision highp float;

    layout(location = 0) in vec2 aPosition;
    layout(location = 1) in vec2 aTexCoord;
    layout(location = 2) in vec4 aTint;
    uniform vec2 uResolution;
    out vec4 vTint;
    out vec2 vTexCoord;

    void main()
    {
        vec2 normalized =
            aPosition / uResolution;

        vec2 clipPosition =
            normalized * 2.0 - 1.0;

        clipPosition.y = -clipPosition.y;

        gl_Position = vec4(
            clipPosition,
            0.0,
            1.0);

        vTexCoord = aTexCoord;
        vTint = aTint;
    }
    """;

    private const string FragmentShaderSource = """
    #version 300 es

    precision highp float;
    in vec4 vTint;
    in vec2 vTexCoord;

    uniform sampler2D uTexture;

    out vec4 FragColor;

    void main()
    {
        FragColor = texture(
            uTexture,
            vTexCoord) * vTint;
    }
    """;
}