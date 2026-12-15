using Engine.Graphics.Resources;
using Engine.Graphics.WebGL.Interop;
using Engine.Graphics.WebGL.Rendering;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

namespace Engine.Graphics.WebGL.Resources;

[SupportedOSPlatform("browser")]
public sealed class WebGLShaderManager :
    IShaderManager,
    IDisposable
{
    private sealed class Entry
    {
        public required WebGLShaderProgram Program { get; init; }

        public required ShaderDescription Description { get; init; }
    }

    private readonly WebGLContextApi _api;

    private readonly Dictionary<ShaderHandle, Entry> _shaders = new();

    private uint _nextHandle = 1;

    private bool _disposed;

    public WebGLShaderManager(
        WebGLGraphicsDeviceContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _api = context.Api;
    }

    public ShaderHandle Create(
        ShaderDescription description)
    {
        ThrowIfDisposed();

        var variant = description.GetVariant(
            ShaderLanguage.GlslEs300);

        ValidateVariant(variant);

        var vertexStage = variant.GetStage(
            ShaderStage.Vertex);

        var fragmentStage = variant.GetStage(
            ShaderStage.Fragment);

        var nativeProgram = _api.CreateProgram(
            vertexStage.Source,
            fragmentStage.Source);

        var program = new WebGLShaderProgram(
            _api,
            nativeProgram);

        try
        {
            var handle = CreateHandle();

            _shaders.Add(
                handle,
                new Entry
                {
                    Program = program,
                    Description = description
                });

            return handle;
        }
        catch
        {
            program.Dispose();
            throw;
        }
    }

    private static void ValidateVariant(
        ShaderVariant variant)
    {
        if (variant.Stages.Count != 2)
        {
            throw new NotSupportedException(
                "WebGL currently supports exactly two shader stages: " +
                "Vertex and Fragment.");
        }

        foreach (var stage in variant.Stages)
        {
            if (stage.Stage is not ShaderStage.Vertex
                and not ShaderStage.Fragment)
            {
                throw new NotSupportedException(
                    $"WebGL shader stage '{stage.Stage}' is not supported.");
            }

            if (!string.Equals(
                    stage.EntryPoint,
                    "main",
                    StringComparison.Ordinal))
            {
                throw new NotSupportedException(
                    "GLSL ES shaders must use the 'main' entry point.");
            }
        }

        _ = variant.GetStage(ShaderStage.Vertex);
        _ = variant.GetStage(ShaderStage.Fragment);
    }

    public bool Exists(ShaderHandle shader)
    {
        ThrowIfDisposed();

        return shader.IsValid &&
               _shaders.ContainsKey(shader);
    }

    public ShaderDescription GetDescription(
        ShaderHandle shader)
    {
        ThrowIfDisposed();

        return GetEntry(shader).Description;
    }

    public void Destroy(ShaderHandle shader)
    {
        ThrowIfDisposed();

        if (!_shaders.TryGetValue(shader, out var entry))
        {
            return;
        }

        entry.Program.Dispose();

        _shaders.Remove(shader);
    }

    internal WebGLShaderProgram GetProgram(
        ShaderHandle shader)
    {
        ThrowIfDisposed();

        return GetEntry(shader).Program;
    }

    private void DeleteNativeProgram(JSObject nativeProgram)
    {
        try
        {
            _api.DeleteProgram(nativeProgram);
        }
        finally
        {
            nativeProgram.Dispose();
        }
    }

    private ShaderHandle CreateHandle()
    {
        if (_nextHandle == 0)
        {
            throw new InvalidOperationException(
                "Shader handle space is exhausted.");
        }

        var value = _nextHandle;

        _nextHandle = value == uint.MaxValue
            ? 0
            : value + 1;

        return new ShaderHandle(value);
    }

    private Entry GetEntry(ShaderHandle shader)
    {
        if (!shader.IsValid ||
            !_shaders.TryGetValue(shader, out var entry))
        {
            throw new KeyNotFoundException(
                $"Shader '{shader.Value}' was not found.");
        }

        return entry;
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

        foreach (var entry in _shaders.Values)
        {
            try
            {
                entry.Program.Dispose();
            }
            catch (Exception exception)
            {
                errors.Add(exception);
            }
        }

        _shaders.Clear();
        _disposed = true;

        if (errors.Count > 0)
        {
            throw new AggregateException(
                "One or more WebGL shader programs could not be released.",
                errors);
        }
    }
}