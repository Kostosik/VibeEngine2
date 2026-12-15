using Engine.Core.Math;
using Engine.Graphics.Commands;
using Engine.Graphics.Rendering;
using Engine.Graphics.Resources;
using Engine.Graphics.WebGL.Interop;

namespace Engine.Graphics.WebGL.Rendering;

internal sealed class WebGLRenderPassExecutor :
    IRenderPassExecutor,
    IDisposable
{
    private readonly WebGLContextApi _api;
    private readonly WebGLRenderTargetManager _renderTargets;
    private readonly WebGLRenderState _renderState;

    private int _framebufferWidth;
    private int _framebufferHeight;

    private bool _passActive;
    private bool _disposed;

    public WebGLRenderPassExecutor(
        WebGLGraphicsDeviceContext context,
        WebGLRenderTargetManager renderTargets,
        int framebufferWidth,
        int framebufferHeight)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(renderTargets);

        ValidateSize(framebufferWidth, framebufferHeight);

        _api = context.Api;
        _renderTargets = renderTargets;
        _renderState = new WebGLRenderState(_api);

        _framebufferWidth = framebufferWidth;
        _framebufferHeight = framebufferHeight;
    }

    public void Begin(RenderPassContext context)
    {
        ThrowIfDisposed();

        if (_passActive)
        {
            throw new InvalidOperationException(
                "A WebGL render pass is already active.");
        }

        try
        {
            int viewportWidth;
            int viewportHeight;

            if (context.Target.IsValid)
            {
                if (!_renderTargets.Exists(context.Target))
                {
                    throw new InvalidOperationException(
                        $"Render target '{context.Target.Value}' does not exist.");
                }

                _renderTargets.Bind(context.Target);

                var description = _renderTargets.GetDescription(
                    context.Target);

                viewportWidth = description.Width;
                viewportHeight = description.Height;
            }
            else
            {
                _renderTargets.BindDefault();

                viewportWidth = _framebufferWidth;
                viewportHeight = _framebufferHeight;
            }

            _api.SetViewport(
                0,
                0,
                viewportWidth,
                viewportHeight);

            _renderState.Apply(context.State);

            _renderState.ClearBuffers(
                context.ClearColor,
                context.ClearDepth,
                context.ClearColorValue);

            _passActive = true;
        }
        catch
        {
            // Do not leave a failed pass bound.
            try
            {
                _renderTargets.BindDefault();
            }
            catch
            {
                // Preserve the original exception.
            }

            _renderState.Invalidate();

            throw;
        }
    }

    public void Execute(IRenderCommand command)
    {
        ThrowIfDisposed();

        ArgumentNullException.ThrowIfNull(command);

        EnsurePassActive();

        throw new NotSupportedException(
            $"WebGL render command '{command.GetType().Name}' " +
            "is not supported yet. WebGL renderer dispatch has not been implemented.");
    }

    public void Execute(DrawWorldTextureData command)
    {
        ThrowIfDisposed();
        EnsurePassActive();

        throw new NotSupportedException(
            "WebGL world texture rendering has not been implemented.");
    }

    public void End()
    {
        ThrowIfDisposed();

        if (!_passActive)
        {
            return;
        }

        _passActive = false;

        try
        {
            _renderTargets.BindDefault();
        }
        finally
        {
            _api.SetViewport(
                0,
                0,
                _framebufferWidth,
                _framebufferHeight);
        }
    }

    internal void Resize(
        int framebufferWidth,
        int framebufferHeight)
    {
        ThrowIfDisposed();

        ValidateSize(framebufferWidth, framebufferHeight);

        if (_passActive)
        {
            throw new InvalidOperationException(
                "Cannot resize WebGL framebuffer while a render pass is active.");
        }

        _framebufferWidth = framebufferWidth;
        _framebufferHeight = framebufferHeight;
    }

    private void EnsurePassActive()
    {
        if (!_passActive)
        {
            throw new InvalidOperationException(
                "No WebGL render pass is active.");
        }
    }

    private static void ValidateSize(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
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

        if (_passActive)
        {
            try
            {
                _renderTargets.BindDefault();
            }
            finally
            {
                _passActive = false;
            }
        }

        _disposed = true;
    }
}