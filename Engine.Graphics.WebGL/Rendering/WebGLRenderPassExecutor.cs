using System.Runtime.Versioning;
using Engine.Graphics.Commands;
using Engine.Graphics.Rendering;
using Engine.Graphics.Resources;
using Engine.Graphics.WebGL.Interop;
using Engine.Graphics.WebGL.Resources;

namespace Engine.Graphics.WebGL.Rendering;

[SupportedOSPlatform("browser")]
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

    private readonly WebGLRenderCommandDispatcher _dispatcher;

    private int _logicalWidth;
    private int _logicalHeight;

    private readonly WebGLContextApi _api;
    private readonly WebGLRenderTargetManager _renderTargets;
    private readonly WebGLShaderManager _shaderManager;
    private readonly WebGLFullscreenRenderer _fullscreenRenderer;
    private readonly WebGLRenderState _renderState;

    private RenderTargetHandle _presentationTarget;
    private RenderTargetHandle _sceneTarget;
    private RenderTargetHandle _activePostProcessSource;

    private PingPongRenderTargets? _postProcessTargets;

    private int _framebufferWidth;
    private int _framebufferHeight;

    private RenderState _activeRenderState = RenderState.Default;

    private bool _passActive;
    private bool _disposed;

    public RenderTargetHandle PresentationTarget =>
        _presentationTarget;

    public WebGLRenderPassExecutor(
        WebGLGraphicsDeviceContext context,
        WebGLRenderTargetManager renderTargets,
        WebGLShaderManager shaderManager,
        WebGLFullscreenRenderer fullscreenRenderer,
        WebGLRenderCommandDispatcher dispatcher,
        int logicalWidth,
        int logicalHeight,
        int framebufferWidth,
        int framebufferHeight)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(renderTargets);
        ArgumentNullException.ThrowIfNull(shaderManager);
        ArgumentNullException.ThrowIfNull(fullscreenRenderer);

        ValidateSize(framebufferWidth, framebufferHeight);

        ArgumentNullException.ThrowIfNull(dispatcher);

        ValidateSize(logicalWidth, logicalHeight);
        ValidateSize(framebufferWidth, framebufferHeight);

        _dispatcher = dispatcher;

        _logicalWidth = logicalWidth;
        _logicalHeight = logicalHeight;

        _framebufferWidth = framebufferWidth;
        _framebufferHeight = framebufferHeight;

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

    // -------------------------------------------------------------------------
    // Render pass lifecycle
    // -------------------------------------------------------------------------

    public void Begin(RenderPassContext context)
    {
        ThrowIfDisposed();

        if (_passActive)
        {
            throw new InvalidOperationException(
                "A WebGL render pass is already active.");
        }

        var target = context.Target;

        if (context.IsPostProcessSource)
        {
            if (!target.IsValid)
            {
                EnsureSceneTarget(
                    _logicalWidth,
                    _logicalHeight);

                target = _sceneTarget;
            }

            _activePostProcessSource = target;
        }

        var viewportWidth = _framebufferWidth;
        var viewportHeight = _framebufferHeight;

        var renderWidth = _logicalWidth;
        var renderHeight = _logicalHeight;

        try
        {
            if (target.IsValid)
            {
                if (!_renderTargets.Exists(target))
                {
                    throw new InvalidOperationException(
                        $"Render target '{target.Value}' does not exist.");
                }

                _renderTargets.Bind(target);

                var description = _renderTargets.GetDescription(target);

                viewportWidth = description.Width;
                viewportHeight = description.Height;

                if (target != _presentationTarget)
                {
                    renderWidth = description.Width;
                    renderHeight = description.Height;
                }
            }
            else
            {
                _renderTargets.BindDefault();
            }

            _api.SetViewport(
                0,
                0,
                viewportWidth,
                viewportHeight);

            _dispatcher.BeginPass(
                renderWidth,
                renderHeight);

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
                _dispatcher.EndPass();
            }
            catch
            {
                // Сохраняем исходную ошибку.
            }

            try
            {
                _renderTargets.BindDefault();
            }
            catch
            {
                // Сохраняем исходную ошибку.
            }

            _renderState.Invalidate();

            throw;
        }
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
            _dispatcher.EndPass();
        }
        finally
        {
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
    }

    // -------------------------------------------------------------------------
    // Fullscreen passes
    // -------------------------------------------------------------------------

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
        _dispatcher.Flush();

        try
        {
            _renderState.Apply(FullscreenRenderState);
            draw();
        }
        finally
        {
            _renderState.Apply(_activeRenderState);
        }
    }

    // -------------------------------------------------------------------------
    // Post-processing
    // -------------------------------------------------------------------------

    public void ExecutePostProcessing(PostProcessChain chain)
    {
        ThrowIfDisposed();

        ArgumentNullException.ThrowIfNull(chain);

        EnsurePassActive();

        if (!_activePostProcessSource.IsValid ||
            !_renderTargets.Exists(_activePostProcessSource))
        {
            throw new InvalidOperationException(
                "Post-processing source render target is not available.");
        }

        try
        {
            var sourceDescription = _renderTargets.GetDescription(
                _activePostProcessSource);

            var sourceTexture = _renderTargets.GetColorTexture(
                _activePostProcessSource);

            _renderState.Apply(FullscreenRenderState);

            if (chain.HasEnabledEffects)
            {
                EnsurePostProcessTargets(sourceDescription);

                foreach (var effect in chain.Effects)
                {
                    if (!effect.Enabled)
                    {
                        continue;
                    }

                    if (!effect.Shader.IsValid ||
                        !_shaderManager.Exists(effect.Shader))
                    {
                        throw new InvalidOperationException(
                            $"Post-process effect '{effect.Name}' " +
                            "references an invalid shader.");
                    }

                    var writeTarget = _postProcessTargets!.WriteTarget;

                    _renderTargets.Bind(writeTarget);

                    _api.SetViewport(
                        0,
                        0,
                        sourceDescription.Width,
                        sourceDescription.Height);

                    var shader = _shaderManager.GetProgram(
                        effect.Shader);

                    _fullscreenRenderer.Draw(
                        shader,
                        sourceTexture,
                        sourceDescription.Width,
                        sourceDescription.Height,
                        _ => effect.ApplyParameters(shader));

                    _postProcessTargets.Swap();

                    sourceTexture = _postProcessTargets.ReadTexture;
                }
            }

            // Copy the final post-process result to presentation target.
            _renderTargets.Bind(_presentationTarget);

            _api.SetViewport(
                0,
                0,
                _framebufferWidth,
                _framebufferHeight);

            _fullscreenRenderer.DrawCopy(
                sourceTexture,
                _framebufferWidth,
                _framebufferHeight);
        }
        finally
        {
            _activePostProcessSource =
                RenderTargetHandle.Invalid;

            try
            {
                _renderTargets.BindDefault();
            }
            finally
            {
                try
                {
                    _api.SetViewport(
                        0,
                        0,
                        _framebufferWidth,
                        _framebufferHeight);
                }
                finally
                {
                    _renderState.Apply(_activeRenderState);
                }
            }
        }
    }

    private void EnsurePostProcessTargets(
        RenderTargetDescription sourceDescription)
    {
        if (_postProcessTargets is not null)
        {
            var current = _postProcessTargets.Description;

            if (current.Format != sourceDescription.Format ||
                current.ColorSpace != sourceDescription.ColorSpace ||
                current.DepthAttachmentMode !=
                    sourceDescription.DepthAttachmentMode ||
                current.HasDepthAttachment !=
                    sourceDescription.HasDepthAttachment ||
                current.HasColorAttachment !=
                    sourceDescription.HasColorAttachment)
            {
                _postProcessTargets.Dispose();
                _postProcessTargets = null;
            }
        }

        if (_postProcessTargets is null)
        {
            _postProcessTargets = new PingPongRenderTargets(
                _renderTargets,
                sourceDescription);

            return;
        }

        var currentDescription = _postProcessTargets.Description;

        if (currentDescription.Width != sourceDescription.Width ||
            currentDescription.Height != sourceDescription.Height)
        {
            _postProcessTargets.Resize(
                sourceDescription.Width,
                sourceDescription.Height);
        }
    }

    private void EnsureSceneTarget(int width, int height)
    {
        if (!_sceneTarget.IsValid)
        {
            _sceneTarget = _renderTargets.Create(
                new RenderTargetDescription(width, height));

            return;
        }

        var description = _renderTargets.GetDescription(
            _sceneTarget);

        if (description.Width != width ||
            description.Height != height)
        {
            _renderTargets.Resize(
                _sceneTarget,
                width,
                height);
        }
    }

    // -------------------------------------------------------------------------
    // Frame presentation
    // -------------------------------------------------------------------------

    public void ExecutePresent(TextureHandle source)
    {
        ThrowIfDisposed();

        if (!source.IsValid)
        {
            throw new ArgumentException(
                "Presentation source texture is invalid.",
                nameof(source));
        }

        _renderState.Apply(FullscreenRenderState);

        _renderTargets.BindDefault();

        _api.SetViewport(
            0,
            0,
            _framebufferWidth,
            _framebufferHeight);

        _fullscreenRenderer.DrawPresent(
            source,
            _framebufferWidth,
            _framebufferHeight);
    }

    // -------------------------------------------------------------------------
    // Regular render commands
    // -------------------------------------------------------------------------

    public void Execute(IRenderCommand command)
    {
        ThrowIfDisposed();
        EnsurePassActive();

        _dispatcher.Execute(command);
    }

    public void Execute(DrawWorldTextureData command)
    {
        ThrowIfDisposed();
        EnsurePassActive();

        _dispatcher.Execute(command);
    }

    // -------------------------------------------------------------------------
    // Resize and disposal
    // -------------------------------------------------------------------------

    internal void Resize(
    int logicalWidth,
    int logicalHeight,
    int framebufferWidth,
    int framebufferHeight)
    {
        ThrowIfDisposed();

        ValidateSize(logicalWidth, logicalHeight);
        ValidateSize(framebufferWidth, framebufferHeight);

        if (_passActive)
        {
            throw new InvalidOperationException(
                "Cannot resize WebGL graphics device while a render pass is active.");
        }

        if (_sceneTarget.IsValid)
        {
            _renderTargets.Resize(
                _sceneTarget,
                logicalWidth,
                logicalHeight);
        }

        if (_presentationTarget.IsValid)
        {
            _renderTargets.Resize(
                _presentationTarget,
                framebufferWidth,
                framebufferHeight);
        }

        _logicalWidth = logicalWidth;
        _logicalHeight = logicalHeight;

        _framebufferWidth = framebufferWidth;
        _framebufferHeight = framebufferHeight;
        _renderState.Invalidate();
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

        var errors = new List<Exception>();

        if (_passActive)
        {
            try
            {
                _renderTargets.BindDefault();
            }
            catch (Exception exception)
            {
                errors.Add(exception);
            }

            try
            {
                _api.SetViewport(
                    0,
                    0,
                    _framebufferWidth,
                    _framebufferHeight);
            }
            catch (Exception exception)
            {
                errors.Add(exception);
            }

            _passActive = false;
        }

        if (_postProcessTargets is not null)
        {
            TryCleanup(
                _postProcessTargets.Dispose,
                errors);

            _postProcessTargets = null;
        }

        if (_sceneTarget.IsValid)
        {
            TryCleanup(
                () => _renderTargets.Destroy(_sceneTarget),
                errors);

            _sceneTarget = RenderTargetHandle.Invalid;
        }

        if (_presentationTarget.IsValid)
        {
            TryCleanup(
                () => _renderTargets.Destroy(_presentationTarget),
                errors);

            _presentationTarget = RenderTargetHandle.Invalid;
        }

        _activePostProcessSource =
            RenderTargetHandle.Invalid;

        _disposed = true;

        if (errors.Count > 0)
        {
            throw new AggregateException(
                "WebGL render pass executor could not be fully released.",
                errors);
        }
    }

    private static void TryCleanup(
        Action action,
        List<Exception> errors)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            errors.Add(exception);
        }
    }
}