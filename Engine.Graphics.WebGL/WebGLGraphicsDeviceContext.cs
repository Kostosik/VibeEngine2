using Engine.Graphics.WebGL.Interop;
using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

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
    private bool _canvasResizeObserved;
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

    public void ObserveCanvasResize()
    {
        ObjectDisposedException.ThrowIf(
            _disposed,
            this);

        if (_canvasResizeObserved)
        {
            return;
        }

        Api.ObserveCanvasResize();

        _canvasResizeObserved = true;
    }

    public bool TryTakePendingCanvasResize(
        out WebGLCanvasSize size)
    {
        ObjectDisposedException.ThrowIf(
            _disposed,
            this);

        if (!_canvasResizeObserved)
        {
            throw new InvalidOperationException(
                "Canvas resize observer has not been started.");
        }

        var value = Api.TakePendingCanvasResize();

        if (string.IsNullOrEmpty(value))
        {
            size = default;
            return false;
        }

        var parts = value.Split('|');

        if (parts.Length != 4)
        {
            throw new InvalidOperationException(
                "Browser returned invalid Canvas resize data.");
        }

        Span<int> dimensions = stackalloc int[4];

        for (var i = 0; i < dimensions.Length; i++)
        {
            if (!int.TryParse(
                    parts[i],
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out dimensions[i]) ||
                dimensions[i] <= 0)
            {
                throw new InvalidOperationException(
                    "Browser returned invalid Canvas dimensions.");
            }
        }

        size = new WebGLCanvasSize(
            dimensions[0],
            dimensions[1],
            dimensions[2],
            dimensions[3]);

        return true;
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

        var context = _context;
        _context = null;
        _api = null;

        var errors = new List<Exception>();

        if (_canvasResizeObserved && context is not null)
        {
            try
            {
                WebGLInterop.StopCanvasResizeObserver(context);
            }
            catch (Exception exception)
            {
                errors.Add(exception);
            }
        }

        try
        {
            context?.Dispose();
        }
        catch (Exception exception)
        {
            errors.Add(exception);
        }

        if (errors.Count == 1)
        {
            ExceptionDispatchInfo
                .Capture(errors[0])
                .Throw();
        }

        if (errors.Count > 1)
        {
            throw new AggregateException(
                "WebGL context cleanup failed.",
                errors);
        }
    }
}