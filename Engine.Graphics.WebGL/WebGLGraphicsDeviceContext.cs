using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Engine.Graphics.WebGL.Interop;

namespace Engine.Graphics.WebGL;

[SupportedOSPlatform("browser")]
public sealed class WebGLGraphicsDeviceContext :
    IGraphicsDeviceContext,
    IDisposable
{
    private JSObject? _context;
    private bool _disposed;

    public GraphicsBackendKind Backend =>
        GraphicsBackendKind.WebGL2;

    internal JSObject Handle =>
        _context ?? throw new ObjectDisposedException(
            nameof(WebGLGraphicsDeviceContext));

    private WebGLGraphicsDeviceContext(JSObject context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
    }

    public static WebGLGraphicsDeviceContext Create(
        string canvasElementId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(
            canvasElementId);

        var context = WebGLInterop.CreateContext(
            canvasElementId);

        return new WebGLGraphicsDeviceContext(context);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        var context = _context;
        _context = null;

        context?.Dispose();
    }
}