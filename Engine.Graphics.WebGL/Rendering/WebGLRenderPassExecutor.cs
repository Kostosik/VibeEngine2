using Engine.Core.Math;
using Engine.Graphics.Commands;
using Engine.Graphics.Rendering;
using Engine.Graphics.Resources;
using Engine.Graphics.WebGL.Interop;
using Engine.Graphics.WebGL.Resources;

namespace Engine.Graphics.WebGL.Rendering;

internal sealed class WebGLRenderPassExecutor :
    IRenderPassExecutor,
    IFullscreenPassExecutor,
    IPostProcessRenderPassExecutor,
    IFramePresentationExecutor,
    IDisposable
{
    private static readonly RenderState FullscreenRenderState = new(
        RenderBlendMode.Disabled,
        DepthTestEnabled: false,
        RenderCullMode.Disabled);

    private readonly WebGLShaderManager _shaderManager;
    private readonly WebGLFullscreenRenderer _fullscreenRenderer;

    private RenderTargetHandle _presentationTarget;
    private RenderTargetHandle _sceneTarget;
    private RenderTargetHandle _activePostProcessSource;

    private PingPongRenderTargets? _postProcessTargets;

    public RenderTargetHandle PresentationTarget =>
        _presentationTarget;

    private readonly WebGLContextApi _api;
    private readonly WebGLRenderTargetManager _renderTargets;
    private readonly WebGLShaderManager _shaderManager;
    private readonly WebGLFullscreenRenderer _fullscreenRenderer;
    private readonly WebGLRenderState _renderState;

    private int _framebufferWidth;
    private int _framebufferHeight;

    private RenderState _activeRenderState = RenderState.Default;

    private bool _passActive;
    private bool _disposed;

    public WebGLRenderPassExecutor(
        WebGLGraphicsDeviceContext context,
        WebGLRenderTargetManager renderTargets,
        WebGLShaderManager shaderManager,
        WebGLFullscreenRenderer fullscreenRenderer,
        int framebufferWidth,
        int framebufferHeight)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(renderTargets);
        ArgumentNullException.ThrowIfNull(shaderManager);
        ArgumentNullException.ThrowIfNull(fullscreenRenderer);

        ValidateSize(framebufferWidth, framebufferHeight);

        _api = context.Api;
        _renderTargets = renderTargets;
        _shaderManager = shaderManager;
        _fullscreenRenderer = fullscreenRenderer;
        _renderState = new WebGLRenderState(_api);

        _framebufferWidth = framebufferWidth;
        _framebufferHeight = framebufferHeight;

        _presentationTarget = _renderTargets.Create(
    new RenderTargetDescription(
        framebufferWidth,
        framebufferHeight,
        TextureFormat.Rgba8,
        false)
    {
        ColorSpace = TextureColorSpace.Srgb
    });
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

            _activeRenderState = context.State;

            _renderState.ClearBuffers(
                context.ClearColor,
                context.ClearDepth,
                context.ClearColorValue);

            _passActive = true;
        }
        catch
        {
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

    public void ExecuteFullscreen(
        FullscreenPassDescription pass,
        IReadOnlyList<FullscreenPassTextureBinding> inputs,
        RenderTargetDescription outputDescription)
    {
        ThrowIfDisposed();

        ArgumentNullException.ThrowIfNull(pass);
        ArgumentNullException.ThrowIfNull(inputs);

        EnsurePassActive();

        if (inputs.Count == 0)
        {
            throw new ArgumentException(
                "At least one fullscreen texture input is required.",
                nameof(inputs));
        }

        outputDescription.Validate();

        var shader = GetShaderProgram(pass);

        ExecuteFullscreenCore(
            () => _fullscreenRenderer.DrawWithResources(
                shader,
                inputs,
                outputDescription.Width,
                outputDescription.Height,
                pass.ApplyParameters));
    }

    public void ExecuteFullscreen(
        FullscreenPassDescription pass,
        TextureHandle source,
        RenderTargetDescription outputDescription)
    {
        ThrowIfDisposed();

        ArgumentNullException.ThrowIfNull(pass);

        EnsurePassActive();

        if (!source.IsValid)
        {
            throw new ArgumentException(
                "Source texture handle is invalid.",
                nameof(source));
        }

        outputDescription.Validate();

        var shader = GetShaderProgram(pass);

        ExecuteFullscreenCore(
            () => _fullscreenRenderer.Draw(
                shader,
                source,
                outputDescription.Width,
                outputDescription.Height,
                pass.ApplyParameters));
    }

    private WebGLShaderProgram GetShaderProgram(
        FullscreenPassDescription pass)
    {
        if (!pass.Shader.IsValid ||
            !_shaderManager.Exists(pass.Shader))
        {
            throw new InvalidOperationException(
                "Fullscreen pass references an invalid shader.");
        }

        return _shaderManager.GetProgram(pass.Shader);
    }

    private void ExecuteFullscreenCore(Action draw)
    {
        try
        {
            _renderState.Apply(FullscreenRenderState);

            draw();
        }
        finally
        {
            // Restore the state of the active render-graph pass.
            _renderState.Apply(_activeRenderState);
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