using Engine.Camera;
using Engine.Core.Math;
using Engine.Graphics.Commands;
using Engine.Graphics.OpenGL.Resources;
using Engine.Graphics.Rendering;
using Engine.Graphics.Resources;
using Engine.Graphics2D.Commands;
using Engine.Graphics2D.Rendering;
using Silk.NET.OpenGL;

namespace Engine.Graphics.OpenGL.Rendering;

internal sealed class OpenGLTextureRenderer : IDisposable
{
    private readonly OpenGLTextureManager _textures;
    private const int SpritesPerBatch = 1024;
    private const int MaxTexturesPerBatch = 16;
    private const int FloatsPerVertex = 9;
    private readonly GL _gl;
    private readonly Camera2D _camera;
    private readonly OpenGLShaderProgram _shader;
    private readonly UiPolygonClipWorkspace _clipWorkspace = new();
    private readonly uint _vao;
    private readonly uint _vbo;

    private readonly int _resolutionLocation;
    private readonly int[] _textureLocations =
        new int[MaxTexturesPerBatch];

    private readonly float[] _vertices =
        new float[
            SpritesPerBatch *
            6 *
            FloatsPerVertex];

    private int _vertexCount;
    private int _batchTextureCount;
    private int _currentTextureSlot = -1;
    private int _textureUnitCountUsed;

    private readonly uint[] _batchTextures =
        new uint[MaxTexturesPerBatch];

    private float _width;
    private float _height;

    private bool _frameActive;
    private bool _disposed;

    public OpenGLTextureRenderer(
        GL gl,
        int width,
        int height,
        Camera2D camera,
        OpenGLTextureManager textures)
    {
        ArgumentNullException.ThrowIfNull(
            gl);
        ArgumentNullException.ThrowIfNull(textures);
        ArgumentNullException.ThrowIfNull(
            camera);

        if (width <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(width));

        if (height <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(height));

        _gl = gl;
        _camera = camera;
        _textures = textures;
        _width = width;
        _height = height;

        _shader =
            new OpenGLShaderProgram(
                _gl,
                VertexShaderSource,
                FragmentShaderSource);

        try
        {
            _resolutionLocation =
                _shader.GetUniformLocation(
                    "uResolution");

            for (var i = 0; i < MaxTexturesPerBatch; i++)
            {
                _textureLocations[i] =
                    _shader.GetUniformLocation(
                        $"uTextures[{i}]");
            }

            ValidateUniforms();

            _shader.Use();

            for (var i = 0; i < MaxTexturesPerBatch; i++)
            {
                _gl.Uniform1(
                    _textureLocations[i],
                    i);
            }

            _shader.StopUsing();

            (_vao, _vbo) =
                CreateBatchBuffer();

            Resize(
                width,
                height);
        }
        catch
        {
            if (_vbo != 0)
            {
                try
                {
                    _gl.DeleteBuffer(_vbo);
                }
                catch
                {
                    // Сохраняем исходное исключение.
                }
            }

            if (_vao != 0)
            {
                try
                {
                    _gl.DeleteVertexArray(_vao);
                }
                catch
                {
                    // Сохраняем исходное исключение.
                }
            }

            try
            {
                _shader.Dispose();
            }
            catch
            {
                // Сохраняем исходное исключение.
            }

            throw;
        }
    }

    private bool PrepareTextureBatch(
    TextureHandle texture)
    {
        if (!_textures.TryGetNativeHandle(texture, out var value))
        {
            return false;
        }

        // Если для следующего спрайта недостаточно места,
        // отправляем текущий пакет на отрисовку.
        if (_vertexCount + 6 > _vertices.Length / FloatsPerVertex)
        {
            Flush();
        }

        // Ищем текстуру среди уже зарегистрированных.
        for (var i = 0; i < _batchTextureCount; i++)
        {
            if (_batchTextures[i] == value)
            {
                _currentTextureSlot = i;
                return true;
            }
        }

        // Все слоты заняты — завершаем пакет и начинаем новый.
        if (_batchTextureCount >= MaxTexturesPerBatch)
        {
            Flush();
        }

        var slot = _batchTextureCount;

        _batchTextures[slot] = value;
        _batchTextureCount++;

        _currentTextureSlot = slot;

        return true;
    }

    public void Begin()
    {
        ThrowIfDisposed();

        if (_frameActive)
        {
            throw new InvalidOperationException(
                "Texture renderer frame has already begun.");
        }

        _vertexCount = 0;
        _batchTextureCount = 0;
        _currentTextureSlot = -1;
        _textureUnitCountUsed = 0;

        _shader.Use();

        _gl.Uniform2(
            _resolutionLocation,
            _width,
            _height);

        _gl.ActiveTexture(
            TextureUnit.Texture0);

        _gl.BindVertexArray(
            _vao);

        _frameActive = true;
    }


    private void AddRegionClippedQuad(
        TextureHandle texture,
        float x,
        float y,
        float width,
        float height,
        Rectangle uv,
        ClipRegion region,
        float rotationDegrees, UiColor? tint = null)
    {
        if (width <= 0.0f ||
            height <= 0.0f ||
            region.IsEmpty)
        {
            return;
        }

        var origin = new Vector2(
            x + width * 0.5f,
            y + height * 0.5f);


        Span<UiClipVertex> quad = stackalloc UiClipVertex[4]
        {
    new UiClipVertex(
        UiPolygonClipper.RotatePoint(
            new Vector2(x, y),
            origin,
            rotationDegrees),
        new Vector2(uv.X, uv.Y)),

    new UiClipVertex(
        UiPolygonClipper.RotatePoint(
            new Vector2(x + width, y),
            origin,
            rotationDegrees),
        new Vector2(uv.X + uv.Width, uv.Y)),

    new UiClipVertex(
        UiPolygonClipper.RotatePoint(
            new Vector2(x + width, y + height),
            origin,
            rotationDegrees),
        new Vector2(
            uv.X + uv.Width,
            uv.Y + uv.Height)),

    new UiClipVertex(
        UiPolygonClipper.RotatePoint(
            new Vector2(x, y + height),
            origin,
            rotationDegrees),
        new Vector2(uv.X, uv.Y + uv.Height))
};

        var clipped = _clipWorkspace.ClipPolygon(
            quad,
            region);


        if (clipped.Count < 3)
        {
            return;
        }
        if (!PrepareTextureBatch(texture))
        {
            return;
        }
        // Разбиваем выпуклый многоугольник на треугольники.
        for (var i = 1; i < clipped.Count - 1; i++)
        {
            AddVertex(
                clipped[0].Position.X,
                clipped[0].Position.Y,
                clipped[0].UV.X,
                clipped[0].UV.Y,tint);

            AddVertex(
                clipped[i].Position.X,
                clipped[i].Position.Y,
                clipped[i].UV.X,
                clipped[i].UV.Y,tint);

            AddVertex(
                clipped[i + 1].Position.X,
                clipped[i + 1].Position.Y,
                clipped[i + 1].UV.X,
                clipped[i + 1].UV.Y, tint);
        }
    }


    public void Draw(DrawUiTextureCommand command)
    {
        ThrowIfDisposed();
        EnsureFrameActive();

        if (command.ClipRegion is not null)
        {
            var region = UiPolygonClipper.Combine(
                command.ClipRegion,
                command.ClipRect);

            AddRegionClippedQuad(
                command.Texture,
                command.Position.X,
                command.Position.Y,
                command.Size.X,
                command.Size.Y,
                command.UV,
                region,
                command.RotationDegrees, tint: command.EffectiveTint);

            return;
        }

        if (command.ClipRect.HasValue)
        {
            AddClippedQuad(
                command.Texture,
                command.Position.X,
                command.Position.Y,
                command.Size.X,
                command.Size.Y,
                command.UV,
                command.ClipRect.Value,
                command.RotationDegrees, tint: command.EffectiveTint);

            return;
        }

        DrawQuad(
            command.Texture,
            command.Position,
            command.Size,
            command.UV,
            command.RotationDegrees, tint: command.EffectiveTint);
    }

    private void AddClippedQuad(
        TextureHandle texture,
        float x,
        float y,
        float width,
        float height,
        Rectangle uv,
        Rectangle clip,
        float rotationDegrees = 0.0f,
        Vector2? rotationOrigin = null, UiColor? tint = null)
    {
        if (width <= 0.0f ||
            height <= 0.0f ||
            clip.Width <= 0.0f ||
            clip.Height <= 0.0f)
        {
            return;
        }

        // Запоминаем центр ДО обрезки.
        var origin = rotationOrigin ??
            new Vector2(
                x + width * 0.5f,
                y + height * 0.5f);

        var left = MathF.Max(x, clip.X);
        var top = MathF.Max(y, clip.Y);

        var right = MathF.Min(
            x + width,
            clip.X + clip.Width);

        var bottom = MathF.Min(
            y + height,
            clip.Y + clip.Height);

        if (right <= left ||
            bottom <= top)
        {
            return;
        }

        var leftRatio = (left - x) / width;
        var topRatio = (top - y) / height;
        var rightRatio = (right - x) / width;
        var bottomRatio = (bottom - y) / height;

        var clippedUv = new Rectangle(
            uv.X + uv.Width * leftRatio,
            uv.Y + uv.Height * topRatio,
            uv.Width * (rightRatio - leftRatio),
            uv.Height * (bottomRatio - topRatio));

        if (!PrepareTextureBatch(texture))
        {
            return;
        }

        AddQuad(
            left,
            top,
            right - left,
            bottom - top,
            clippedUv,
            rotationDegrees,
            origin,tint);
    }

    public void Draw(
        DrawTextureCommand command)
    {
        ThrowIfDisposed();
        EnsureFrameActive();

        DrawQuad(
            command.Texture,
            command.Position,
            command.Size,
            command.UV);
    }

    public void DrawWorld(
        DrawWorldTextureCommand command)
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

    public void DrawWorld(
    DrawWorldTextureData command)
    {
        ThrowIfDisposed();
        EnsureFrameActive();

        if (!command.Texture.IsValid)
            return;

        // Position задаёт нижний левый угол в World Space.
        var worldTopLeft =
            command.Position +
            new Vector2(0.0f, command.Size.Y);

        // Сначала получаем координаты камеры.
        var screenTopLeft =
            _camera.WorldToScreen(worldTopLeft);

        var screenSize =
            command.Size * _camera.Zoom;

        // Затем преобразуем геометрию в Render Target.
        var transform =
            new CameraRenderTargetTransform2D(
                _camera,
                (int)_width,
                (int)_height);

        var quad = transform.CameraScreenQuadToTarget(
            screenTopLeft,
            screenSize,
            command.RotationDegrees);

        if (!PrepareTextureBatch(command.Texture))
            return;

        AddQuad(quad, command.UV);
    }

    private void DrawQuad(
        TextureHandle texture,
        Vector2 position,
        Vector2 size,
        Rectangle uv,
        float rotationDegrees = 0.0f, UiColor? tint = null)
    {
        if (!PrepareTextureBatch(texture))
        {
            return;
        }

        AddQuad(
            position.X,
            position.Y,
            size.X,
            size.Y,
            uv,
            rotationDegrees,null,tint);
    }

    public void End()
    {
        ThrowIfDisposed();

        EnsureFrameActive();

        Flush();

        // Отвязываем все текстуры, использованные в этом кадре.
        for (var i = 0; i < _textureUnitCountUsed; i++)
        {
            _gl.ActiveTexture(
                (TextureUnit)((int)TextureUnit.Texture0 + i));

            _gl.BindTexture(
                TextureTarget.Texture2D,
                0);
        }

        _gl.ActiveTexture(
            TextureUnit.Texture0);

        _gl.BindVertexArray(0);

        _shader.StopUsing();

        _frameActive = false;
    }

    public void Resize(
        int width,
        int height)
    {
        ThrowIfDisposed();

        if (width <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(width));

        if (height <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(height));

        if (_frameActive)
        {
            Flush();

            _gl.Uniform2(
                _resolutionLocation,
                width,
                height);
        }

        _width = width;
        _height = height;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _shader.Dispose();

        _gl.DeleteBuffer(
            _vbo);

        _gl.DeleteVertexArray(
            _vao);

        _disposed = true;
    }

    private void AddQuad(
    float x,
    float y,
    float width,
    float height,
    Rectangle uv,
    float rotationDegrees = 0.0f,
    Vector2? rotationOrigin = null, UiColor? tint = null)
    {
        var right = x + width;
        var bottom = y + height;

        var origin = rotationOrigin ??
            new Vector2(
                x + width * 0.5f,
                y + height * 0.5f);

        var topLeft = RotatePoint(
            new Vector2(x, y),
            origin,
            rotationDegrees);

        var topRight = RotatePoint(
            new Vector2(right, y),
            origin,
            rotationDegrees);

        var bottomRight = RotatePoint(
            new Vector2(right, bottom),
            origin,
            rotationDegrees);

        var bottomLeft = RotatePoint(
            new Vector2(x, bottom),
            origin,
            rotationDegrees);

        AddQuad(
            new CameraRenderTargetQuad2D(
                topLeft,
                topRight,
                bottomRight,
                bottomLeft),
            uv,tint);
    }

    private void AddQuad(
        CameraRenderTargetQuad2D quad,
        Rectangle uv,
        UiColor? tint = null)
    {
        for (var i = 0;
            i < CameraRenderTargetQuad2D.VertexCount;
            i++)
        {
            var vertex = quad.GetVertex(i, uv);

            AddVertex(
                vertex.Position.X,
                vertex.Position.Y,
                vertex.UV.X,
                vertex.UV.Y,
                tint);
        }
    }

    private static Vector2 RotatePoint(
    Vector2 point,
    Vector2 origin,
    float rotationDegrees)
    {
        if (MathF.Abs(rotationDegrees) < 0.0001f)
            return point;

        var radians =
            rotationDegrees * (MathF.PI / 180.0f);

        var cos = MathF.Cos(radians);
        var sin = MathF.Sin(radians);

        var dx = point.X - origin.X;
        var dy = point.Y - origin.Y;

        return new Vector2(
            origin.X + dx * cos - dy * sin,
            origin.Y + dx * sin + dy * cos);
    }

    private void AddVertex(
        float x,
        float y,
        float u,
        float v,
        UiColor? tint = null)
    {
        var color = tint ?? UiColor.White;

        var index =
            _vertexCount * FloatsPerVertex;

        _vertices[index] = x;
        _vertices[index + 1] = y;
        _vertices[index + 2] = u;
        _vertices[index + 3] = v;
        _vertices[index + 4] = _currentTextureSlot;

        _vertices[index + 5] = color.R / 255.0f;
        _vertices[index + 6] = color.G / 255.0f;
        _vertices[index + 7] = color.B / 255.0f;
        _vertices[index + 8] = color.A / 255.0f;

        _vertexCount++;
    }

    private void Flush()
    {
        if (_vertexCount == 0)
        {
            _batchTextureCount = 0;
            _currentTextureSlot = -1;
            return;
        }

        try
        {
            // Привязываем текстуры пакета к отдельным texture units.
            for (var i = 0; i < _batchTextureCount; i++)
            {
                _gl.ActiveTexture(
                    (TextureUnit)((int)TextureUnit.Texture0 + i));

                _gl.BindTexture(
                    TextureTarget.Texture2D,
                    _batchTextures[i]);
            }

            _textureUnitCountUsed = Math.Max(
                _textureUnitCountUsed,
                _batchTextureCount);

            _gl.ActiveTexture(
                TextureUnit.Texture0);

            _gl.BindBuffer(
                BufferTargetARB.ArrayBuffer,
                _vbo);

            var vertexData = _vertices.AsSpan(
                0,
                _vertexCount * FloatsPerVertex);

            _gl.BufferData<float>(
                BufferTargetARB.ArrayBuffer,
                vertexData,
                BufferUsageARB.DynamicDraw);

            _gl.DrawArrays(
                PrimitiveType.Triangles,
                0,
                (uint)_vertexCount);
        }
        finally
        {
            _gl.BindBuffer(
                BufferTargetARB.ArrayBuffer,
                0);

            _gl.ActiveTexture(
                TextureUnit.Texture0);
        }

        // Подготавливаем renderer к следующему пакету.
        _vertexCount = 0;
        _batchTextureCount = 0;
        _currentTextureSlot = -1;
    }

    private (uint Vao, uint Vbo) CreateBatchBuffer()
    {
        uint vao = 0;
        uint vbo = 0;

        try
        {
            vao = _gl.GenVertexArray();

            if (vao == 0)
            {
                throw new InvalidOperationException(
                    "OpenGL failed to create a vertex array.");
            }

            vbo = _gl.GenBuffer();

            if (vbo == 0)
            {
                throw new InvalidOperationException(
                    "OpenGL failed to create a vertex buffer.");
            }

            _gl.BindVertexArray(vao);

            _gl.BindBuffer(
                BufferTargetARB.ArrayBuffer,
                vbo);

            try
            {
                _gl.BufferData<float>(
                    BufferTargetARB.ArrayBuffer,
                    _vertices,
                    BufferUsageARB.DynamicDraw);

                const uint stride =
                    FloatsPerVertex * sizeof(float);

                _gl.VertexAttribPointer(
                    0,
                    2,
                    VertexAttribPointerType.Float,
                    false,
                    stride,
                    0);

                _gl.EnableVertexAttribArray(0);

                _gl.VertexAttribPointer(
                    1,
                    2,
                    VertexAttribPointerType.Float,
                    false,
                    stride,
                    2 * sizeof(float));

                _gl.EnableVertexAttribArray(1);

                _gl.VertexAttribPointer(
                    2,
                    1,
                    VertexAttribPointerType.Float,
                    false,
                    stride,
                    4 * sizeof(float));

                _gl.EnableVertexAttribArray(2);

                _gl.VertexAttribPointer(
                    3,
                    4,
                    VertexAttribPointerType.Float,
                    false,
                    stride,
                    5 * sizeof(float));

                _gl.EnableVertexAttribArray(3);
            }
            finally
            {
                _gl.BindBuffer(
                    BufferTargetARB.ArrayBuffer,
                    0);

                _gl.BindVertexArray(0);
            }

            return (vao, vbo);
        }
        catch
        {
            // Очистка не должна подменять исходную ошибку.
            try
            {
                _gl.BindBuffer(
                    BufferTargetARB.ArrayBuffer,
                    0);
            }
            catch
            {
            }

            try
            {
                _gl.BindVertexArray(0);
            }
            catch
            {
            }

            if (vbo != 0)
            {
                try
                {
                    _gl.DeleteBuffer(vbo);
                }
                catch
                {
                }
            }

            if (vao != 0)
            {
                try
                {
                    _gl.DeleteVertexArray(vao);
                }
                catch
                {
                }
            }

            throw;
        }
    }

    private void ValidateUniforms()
    {
        if (_resolutionLocation < 0)
        {
            throw new InvalidOperationException(
                "Uniform 'uResolution' was not found.");
        }

        for (var i = 0; i < MaxTexturesPerBatch; i++)
        {
            if (_textureLocations[i] < 0)
            {
                throw new InvalidOperationException(
                    $"Uniform 'uTextures[{i}]' was not found.");
            }
        }
    }

    private void EnsureFrameActive()
    {
        if (!_frameActive)
        {
            throw new InvalidOperationException(
                "Texture renderer frame has not begun.");
        }
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(
            _disposed,
            this);
    }

    private const string VertexShaderSource = """
    #version 330 core

    layout (location = 0) in vec2 aPosition;
    layout (location = 1) in vec2 aTexCoord;
    layout (location = 2) in float aTextureIndex;
    layout (location = 3) in vec4 aTint;
    uniform vec2 uResolution;

    out vec2 vTexCoord;
    out vec4 vTint;
    flat out int vTextureIndex;

    void main()
    {
        vec2 normalized =
            aPosition /
            uResolution;

        vec2 clipPosition =
            normalized * 2.0 - 1.0;

        clipPosition.y =
            -clipPosition.y;

        gl_Position =
            vec4(
                clipPosition,
                0.0,
                1.0);

        vTexCoord = aTexCoord;
        vTextureIndex = int(aTextureIndex);
        vTint = aTint;
    }
    """;

    private const string FragmentShaderSource = """
    #version 330 core

    in vec2 vTexCoord;
    in vec4 vTint;
    flat in int vTextureIndex;

    uniform sampler2D uTextures[16];

    out vec4 FragColor;

    void main()
    {
        switch (vTextureIndex)
        {
            case 0: FragColor = texture(uTextures[0], vTexCoord); break;
            case 1: FragColor = texture(uTextures[1], vTexCoord); break;
            case 2: FragColor = texture(uTextures[2], vTexCoord); break;
            case 3: FragColor = texture(uTextures[3], vTexCoord); break;
            case 4: FragColor = texture(uTextures[4], vTexCoord); break;
            case 5: FragColor = texture(uTextures[5], vTexCoord); break;
            case 6: FragColor = texture(uTextures[6], vTexCoord); break;
            case 7: FragColor = texture(uTextures[7], vTexCoord); break;
            case 8: FragColor = texture(uTextures[8], vTexCoord); break;
            case 9: FragColor = texture(uTextures[9], vTexCoord); break;
            case 10: FragColor = texture(uTextures[10], vTexCoord); break;
            case 11: FragColor = texture(uTextures[11], vTexCoord); break;
            case 12: FragColor = texture(uTextures[12], vTexCoord); break;
            case 13: FragColor = texture(uTextures[13], vTexCoord); break;
            case 14: FragColor = texture(uTextures[14], vTexCoord); break;
            case 15: FragColor = texture(uTextures[15], vTexCoord); break;

            default: FragColor = vec4(1.0, 0.0, 1.0, 1.0); break;
        }
        FragColor *= vTint;
    }
    """;
}