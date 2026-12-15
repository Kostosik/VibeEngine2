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
    private WebGLContextApi? _api;
    public GraphicsBackendKind Backend =>
        GraphicsBackendKind.WebGL2;

    internal JSObject Handle =>
        _context ?? throw new ObjectDisposedException(
            nameof(WebGLGraphicsDeviceContext));
    internal WebGLContextApi Api =>
    _api ?? throw new ObjectDisposedException(
        nameof(WebGLGraphicsDeviceContext));
    private WebGLGraphicsDeviceContext(JSObject context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
        _api = new WebGLContextApi(context);
    }

    public static async Task<WebGLGraphicsDeviceContext> CreateAsync(
        string canvasElementId,
        string moduleUrl,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(canvasElementId);
        ArgumentException.ThrowIfNullOrWhiteSpace(moduleUrl);

        await WebGLInterop.LoadModuleAsync(
            moduleUrl,
            cancellationToken);

        var context = WebGLInterop.CreateContext(canvasElementId);

        return new WebGLGraphicsDeviceContext(context);
    }

    public WebGLCanvasSize GetCanvasSize()
    {
        ObjectDisposedException.ThrowIf(
            _disposed,
            this);

        var size = new WebGLCanvasSize(
            Api.GetCanvasLogicalWidth(),
            Api.GetCanvasLogicalHeight(),
            Api.GetCanvasFramebufferWidth(),
            Api.GetCanvasFramebufferHeight());

        if (size.LogicalWidth <= 0 ||
            size.LogicalHeight <= 0 ||
            size.FramebufferWidth <= 0 ||
            size.FramebufferHeight <= 0)
        {
            throw new InvalidOperationException(
                "Canvas has invalid dimensions. " +
                "Ensure the Canvas is visible and has a valid drawing buffer size.");
        }

        return size;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _api = null;
        var context = _context;
        _context = null;

        context?.Dispose();
    }
}