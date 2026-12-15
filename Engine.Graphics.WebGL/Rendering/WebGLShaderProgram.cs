using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Engine.Core.Math;
using Engine.Graphics.Rendering;
using Engine.Graphics.WebGL.Interop;

namespace Engine.Graphics.WebGL.Rendering;

[SupportedOSPlatform("browser")]
internal sealed class WebGLShaderProgram :
    IDisposable,
    IPostProcessParameterWriter
{
    private readonly WebGLContextApi _api;
    private readonly JSObject _nativeProgram;

    private bool _disposed;

    public WebGLShaderProgram(
        WebGLContextApi api,
        JSObject nativeProgram)
    {
        ArgumentNullException.ThrowIfNull(api);
        ArgumentNullException.ThrowIfNull(nativeProgram);

        _api = api;
        _nativeProgram = nativeProgram;
    }

    public void Use()
    {
        ThrowIfDisposed();

        _api.UseProgram(_nativeProgram);
    }

    public void StopUsing()
    {
        ThrowIfDisposed();

        _api.StopUsingProgram();
    }

    public void SetInt32(
        string name,
        int value)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        _api.SetProgramInt32(
            _nativeProgram,
            name,
            value);
    }

    public void SetFloat(
        string name,
        float value)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        if (!float.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value));
        }

        _api.SetProgramFloat(
            _nativeProgram,
            name,
            value);
    }

    public void SetVector2(
        string name,
        Vector2 value)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        if (!value.IsFinite)
        {
            throw new ArgumentOutOfRangeException(nameof(value));
        }

        _api.SetProgramVector2(
            _nativeProgram,
            name,
            value.X,
            value.Y);
    }

    public void SetVector3(
        string name,
        Vector3 value)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        if (!value.IsFinite)
        {
            throw new ArgumentOutOfRangeException(nameof(value));
        }

        _api.SetProgramVector3(
            _nativeProgram,
            name,
            value.X,
            value.Y,
            value.Z);
    }

    public void SetMatrix4x4(string name, Matrix4x4 value)
    {
        ThrowIfDisposed();

        if (!IsFinite(value))
            throw new ArgumentException(
                "Matrix contains non-finite values.",
                nameof(value));

        _api.SetProgramMatrix4x4(
            _nativeProgram,
            name,
            value.M11, value.M12, value.M13, value.M14,
            value.M21, value.M22, value.M23, value.M24,
            value.M31, value.M32, value.M33, value.M34,
            value.M41, value.M42, value.M43, value.M44);
    }

    private static bool IsFinite(Matrix4x4 value)
    {
        return
            float.IsFinite(value.M11) && float.IsFinite(value.M12) &&
            float.IsFinite(value.M13) && float.IsFinite(value.M14) &&
            float.IsFinite(value.M21) && float.IsFinite(value.M22) &&
            float.IsFinite(value.M23) && float.IsFinite(value.M24) &&
            float.IsFinite(value.M31) && float.IsFinite(value.M32) &&
            float.IsFinite(value.M33) && float.IsFinite(value.M34) &&
            float.IsFinite(value.M41) && float.IsFinite(value.M42) &&
            float.IsFinite(value.M43) && float.IsFinite(value.M44);
    }

    internal bool TrySetVector2(
    string name,
    Vector2 value)
    {
        ThrowIfDisposed();

        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        if (!value.IsFinite)
        {
            throw new ArgumentOutOfRangeException(nameof(value));
        }

        return _api.TrySetProgramVector2(
            _nativeProgram,
            name,
            value.X,
            value.Y);
    }

    internal JSObject NativeHandle
    {
        get
        {
            ThrowIfDisposed();
            return _nativeProgram;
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

        _disposed = true;

        try
        {
            _api.DeleteProgram(_nativeProgram);
        }
        finally
        {
            _nativeProgram.Dispose();
        }
    }
}