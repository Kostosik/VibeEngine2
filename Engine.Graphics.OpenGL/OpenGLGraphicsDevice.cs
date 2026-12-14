using Engine.Camera;
using Engine.Graphics.Commands;
using Engine.Graphics.Fonts;
using Engine.Graphics.OpenGL.Fonts;
using Engine.Graphics.OpenGL.Rendering;
using Engine.Graphics.OpenGL.Resources;
using Engine.Graphics.Rendering;
using Engine.Graphics.Rendering.RenderGraph;
using Engine.Graphics.Resources;
using Engine.Graphics2D.Rendering;
using Engine.Graphics3D.Resources;
using Silk.NET.OpenGL;

namespace Engine.Graphics.OpenGL;

public sealed class OpenGLGraphicsDevice
    : IGraphicsDevice,
      IWorldTextureDataSubmitter,
      IMeshManagerProvider
{
    private readonly OpenGLNormalBufferRenderer2D _normalBufferRenderer;
    public IRenderGraphExtensionRegistry RenderGraphExtensions =>
    _renderPipelineGraphBuilder.Extensions;
    private long _compiledRenderGraphExtensionsRevision = -1;
    private readonly RenderGraphExecutor _renderGraphExecutor;
    private readonly RenderPipelineGraphBuilder _renderPipelineGraphBuilder;
    private RenderGraphExecutionPlan _renderGraphPlan = null!;
    private int _logicalWidth;
    private int _logicalHeight;
    private readonly OpenGLShaderResourceBinder _meshResourceBinder;
    private long _compiledPipelineRevision = -1;
    private readonly OpenGLFullscreenRenderer _fullscreenRenderer;
    private readonly GL _gl;
    private bool _disposed;
    private readonly OpenGLDebugRenderer _debugRenderer;
    private readonly OpenGLTextureManager _textureManager;
    private readonly OpenGLTextureRenderer _textureRenderer;

    private readonly OpenGLFontManager _fontManager;
    private readonly OpenGLFontRenderer _fontRenderer;

    private readonly OpenGLGraphicsBufferManager _bufferManager;
    private readonly OpenGLShaderManager _shaderManager;
    private readonly OpenGLMeshManager _meshManager;
    private readonly OpenGLRenderState _renderState;
    private readonly OpenGLRenderTargetManager _renderTargetManager;

    private readonly OpenGLRenderCommandDispatcher _dispatcher;
    private readonly OpenGLRenderPassExecutor _passExecutor;

    private readonly RenderQueue _renderQueue = new();
    private readonly RenderPipeline _renderPipeline;

    public RenderPipeline Pipeline =>
    _renderPipeline;
    public ITextureManager Textures =>
        _textureManager;

    public IFontManager Fonts =>
        _fontManager;

    public IGraphicsBufferManager Buffers =>
        _bufferManager;
    public IMeshManager Meshes => _meshManager;
    public IShaderManager Shaders =>
        _shaderManager;

    public IRenderTargetManager RenderTargets =>
        _renderTargetManager;

    public OpenGLGraphicsDevice(
        GL gl,
        int width,
        int height,
        Camera2D camera)
        : this(
            gl,
            width,
            height,
            width,
            height,
            camera)
    {
    }

    public OpenGLGraphicsDevice(
        GL gl,
        int logicalWidth,
        int logicalHeight,
        int framebufferWidth,
        int framebufferHeight,
        Camera2D camera)
    {
        ArgumentNullException.ThrowIfNull(gl);
        ArgumentNullException.ThrowIfNull(camera);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(logicalWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(logicalHeight);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(framebufferWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(framebufferHeight);

        _gl = gl;
        _logicalWidth = logicalWidth;
        _logicalHeight = logicalHeight;
        try
        {
            _renderState =
                new OpenGLRenderState(gl);

            _textureManager =
                new OpenGLTextureManager(gl);
            _meshResourceBinder =
                new OpenGLShaderResourceBinder(gl, _textureManager);

            _bufferManager =
                new OpenGLGraphicsBufferManager(gl);
            _meshManager = new OpenGLMeshManager(
                gl,
                _bufferManager);
            _shaderManager =
                new OpenGLShaderManager(gl);

            _textureRenderer = new OpenGLTextureRenderer(
                gl,
                logicalWidth,
                logicalHeight,
                camera,
                _textureManager);

            _normalBufferRenderer =
                new OpenGLNormalBufferRenderer2D(
                    gl,
                    logicalWidth,
                    logicalHeight,
                    camera,
                    _textureManager);

            _debugRenderer =
                new OpenGLDebugRenderer(
                    gl,
                    logicalWidth,
                    logicalHeight,
                    camera);

            _fontManager =
                new OpenGLFontManager(
                    _textureManager);

            _fontRenderer = new OpenGLFontRenderer(
                gl,
                logicalWidth,
                logicalHeight,
                _fontManager,
                _textureManager);

            _renderTargetManager =
                new OpenGLRenderTargetManager(
                    gl,
                    _textureManager);

            _fullscreenRenderer = new OpenGLFullscreenRenderer(
                gl,
                _textureManager);
            _dispatcher =
                new OpenGLRenderCommandDispatcher(
                    _textureManager,
                    _textureRenderer,
                    _debugRenderer,
                    _fontRenderer,
                    _renderState,
                    _renderTargetManager,
                    _shaderManager,
                    _fullscreenRenderer,
                    new OpenGLMeshRenderer(
                        gl,
                        _meshManager,
                        _shaderManager,
                        _meshResourceBinder),
                    _normalBufferRenderer);

            _passExecutor =
                new OpenGLRenderPassExecutor(
                    gl,
                    _renderTargetManager,
                    _dispatcher,
                    _shaderManager,
                    _fullscreenRenderer,
                    logicalWidth,
                    logicalHeight,
                    framebufferWidth,
                    framebufferHeight);

            _renderPipelineGraphBuilder = new RenderPipelineGraphBuilder(
                _renderTargetManager,
                _passExecutor,
                presentationExecutor: _passExecutor);

            _renderPipeline =
                new RenderPipeline();

            _renderPipeline.AddPass(
                RenderPass2D.World);

            _renderPipeline.AddPass(
                RenderPass2D.Ui);

            _renderPipeline.AddPass(
                RenderPass2D.Debug);

            _renderGraphExecutor = new RenderGraphExecutor(
                _renderTargetManager,
                _passExecutor);

            _renderGraphPlan = _renderPipelineGraphBuilder.Build(
                _renderPipeline,
                logicalWidth,
                logicalHeight);
            _compiledRenderGraphExtensionsRevision =
                _renderPipelineGraphBuilder.LastBuildExtensionRevision;

            _compiledPipelineRevision = _renderPipeline.Revision;
            Configure();
        }
        catch
        {
            TryDispose(_fontRenderer);
            TryDispose(_textureRenderer);
            TryDispose(_normalBufferRenderer);
            TryDispose(_debugRenderer);
            TryDispose(_passExecutor);
            TryDispose(_fullscreenRenderer);
            TryDispose(_fontManager);
            TryDispose(_renderGraphExecutor);
            TryDispose(_renderTargetManager);
            TryDispose(_textureManager);
            TryDispose(_meshManager);
            TryDispose(_bufferManager);
            TryDispose(_shaderManager);
            TryDispose(gl);
            throw;
        }
    }

    private static void TryDispose(
    IDisposable? resource)
    {
        try
        {
            resource?.Dispose();
        }
        catch
        {
            // Не подменяем исходную ошибку конструктора.
        }
    }

    public void BeginFrame()
    {
        ThrowIfDisposed();
        _renderQueue.Clear();
    }

    public void Submit(
        IRenderCommand command)
    {
        ThrowIfDisposed();
        _renderQueue.Submit(
            command);
    }

    public void Submit(
    DrawWorldTextureData command)
    {
        ThrowIfDisposed();

        _renderQueue.Submit(
            command);
    }

    public TimeSpan LastEndFrameTime { get; private set; }

    public void EndFrame()
    {
        ThrowIfDisposed();

        RenderPipelineGraphBuilder.Validate(_renderPipeline);

        if (_compiledPipelineRevision != _renderPipeline.Revision ||
            _compiledRenderGraphExtensionsRevision !=
                _renderPipelineGraphBuilder.Extensions.Revision)
        {
            var updatedPlan = _renderPipelineGraphBuilder.Build(
                _renderPipeline,
                _logicalWidth,
                _logicalHeight);

            _renderGraphPlan = updatedPlan;

            _compiledPipelineRevision = _renderPipeline.Revision;

            _compiledRenderGraphExtensionsRevision =
                _renderPipelineGraphBuilder.LastBuildExtensionRevision;
        }

        using var result = _renderGraphExecutor.Execute(
            _renderGraphPlan,
            _renderQueue);
    }

    public void Resize(int width, int height)
    {
        Resize(
            width,
            height,
            width,
            height);
    }

    public void Resize(
        int logicalWidth,
        int logicalHeight,
        int framebufferWidth,
        int framebufferHeight)
    {
        ThrowIfDisposed();

        _passExecutor.Resize(
            logicalWidth,
            logicalHeight,
            framebufferWidth,
            framebufferHeight);

        _logicalWidth = logicalWidth;
        _logicalHeight = logicalHeight;

        _compiledPipelineRevision = -1;

        _renderGraphPlan = _renderPipelineGraphBuilder.Build(
            _renderPipeline,
            logicalWidth,
            logicalHeight);
        _compiledRenderGraphExtensionsRevision =
            _renderPipelineGraphBuilder.LastBuildExtensionRevision;
        _compiledPipelineRevision = _renderPipeline.Revision;
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
        {
            throw new ObjectDisposedException(
                nameof(OpenGLGraphicsDevice));
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        var errors = new List<Exception>();

        DisposeResource(_debugRenderer, errors);
        DisposeResource(_textureRenderer, errors);
        DisposeResource(_normalBufferRenderer, errors);
        DisposeResource(_fontRenderer, errors);
        DisposeResource(_passExecutor, errors);
        DisposeResource(_fullscreenRenderer, errors);
        DisposeResource(_fontManager, errors);
        DisposeResource(_renderGraphExecutor, errors);
        DisposeResource(_renderTargetManager, errors);
        DisposeResource(_textureManager, errors);
        DisposeResource(_meshManager, errors);
        DisposeResource(_bufferManager, errors);
        DisposeResource(_shaderManager, errors);
        DisposeResource(_gl, errors);
        if (errors.Count > 0)
        {
            throw new AggregateException(
                "One or more graphics resources failed to dispose.",
                errors);
        }
    }

    private static void DisposeResource(
    IDisposable resource,
    List<Exception> errors)
    {
        try
        {
            resource.Dispose();
        }
        catch (Exception exception)
        {
            errors.Add(exception);
        }
    }

    private void Configure()
    {
        var background =
            ColorSpaceConverter.SrgbToLinear(0.05f);

        _gl.ClearColor(
            background,
            background,
            background,
            1.0f);

        _gl.Enable(
            EnableCap.FramebufferSrgb);
    }
}