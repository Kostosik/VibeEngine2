using Engine.Camera;
using Engine.Graphics.Commands;
using Engine.Graphics.Fonts;
using Engine.Graphics.Rendering;
using Engine.Graphics.Rendering.RenderGraph;
using Engine.Graphics.Resources;
using Engine.Graphics.WebGL.Rendering;
using Engine.Graphics.WebGL.Resources;
using Engine.Graphics2D.Rendering;
using System.Runtime.Versioning;

namespace Engine.Graphics.WebGL;

[SupportedOSPlatform("browser")]
public sealed class WebGLGraphicsDevice : IGraphicsDevice
{
    private readonly WebGLTextureManager _textureManager;
    private readonly WebGLGraphicsBufferManager _bufferManager;
    private readonly WebGLShaderManager _shaderManager;
    private readonly WebGLRenderTargetManager _renderTargetManager;
    private readonly WebGLFullscreenRenderer _fullscreenRenderer;
    private readonly WebGLRenderPassExecutor _passExecutor;
    private readonly WebGLRenderCommandDispatcher _dispatcher;
    private readonly RenderGraphExecutor _renderGraphExecutor;
    private readonly RenderPipelineGraphBuilder _renderPipelineGraphBuilder;
    private readonly RenderPipeline _renderPipeline;
    private readonly RenderQueue _renderQueue = new();

    private RenderGraphExecutionPlan _renderGraphPlan = null!;

    private int _logicalWidth;
    private int _logicalHeight;

    private long _compiledPipelineRevision = -1;
    private long _compiledExtensionsRevision = -1;

    private bool _disposed;

    public ITextureManager Textures =>
        _textureManager;

    public IGraphicsBufferManager Buffers =>
        _bufferManager;

    public IShaderManager Shaders =>
        _shaderManager;

    public IRenderTargetManager RenderTargets =>
        _renderTargetManager;

    public RenderPipeline Pipeline =>
        _renderPipeline;

    public IRenderGraphExtensionRegistry RenderGraphExtensions =>
        _renderPipelineGraphBuilder.Extensions;

    /// <summary>
    /// Font management is not implemented by the current WebGL backend.
    /// Accessing this property fails explicitly instead of returning a
    /// non-functional font manager.
    /// </summary>
    public IFontManager Fonts =>
        throw new NotSupportedException(
            "WebGL font management has not been implemented yet.");

    public WebGLGraphicsDevice(
        WebGLGraphicsDeviceContext context,
        Camera2D camera,
        int logicalWidth,
        int logicalHeight,
        int framebufferWidth,
        int framebufferHeight)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(camera);
        ValidateSize(logicalWidth, logicalHeight);
        ValidateSize(framebufferWidth, framebufferHeight);

        _logicalWidth = logicalWidth;
        _logicalHeight = logicalHeight;

        WebGLTextureManager? textures = null;
        WebGLGraphicsBufferManager? buffers = null;
        WebGLShaderManager? shaders = null;
        WebGLRenderTargetManager? renderTargets = null;
        WebGLFullscreenRenderer? fullscreenRenderer = null;
        WebGLRenderPassExecutor? passExecutor = null;
        RenderGraphExecutor? graphExecutor = null;
        WebGLTextureRenderer? textureRenderer = null;
        WebGLRenderCommandDispatcher? dispatcher = null;
        try
        {
            textures = new WebGLTextureManager(context);

            buffers = new WebGLGraphicsBufferManager(context);

            shaders = new WebGLShaderManager(context);

            renderTargets = new WebGLRenderTargetManager(
                context,
                textures);

            fullscreenRenderer = new WebGLFullscreenRenderer(
                context,
                textures);

            textureRenderer = new WebGLTextureRenderer(
                context,
                textures,
                buffers,
                camera);

            dispatcher = new WebGLRenderCommandDispatcher(
                textureRenderer,
                textures,
                renderTargets);

            passExecutor = new WebGLRenderPassExecutor(
                context,
                renderTargets,
                shaders,
                fullscreenRenderer,
                dispatcher,
                logicalWidth,
                logicalHeight,
                framebufferWidth,
                framebufferHeight);

            var graphBuilder = new RenderPipelineGraphBuilder(
                renderTargets,
                passExecutor,
                presentationExecutor: passExecutor);

            var pipeline = new RenderPipeline();

            pipeline.AddPass(RenderPass2D.World);
            pipeline.AddPass(RenderPass2D.Ui);
            pipeline.AddPass(RenderPass2D.Debug);

            graphExecutor = new RenderGraphExecutor(
                renderTargets,
                passExecutor);

            var graphPlan = graphBuilder.Build(
                pipeline,
                logicalWidth,
                logicalHeight);

            // Передаём владение ресурсами устройству только после того,
            // как вся начальная композиция успешно создана.
            _textureManager = textures;
            _bufferManager = buffers;
            _shaderManager = shaders;
            _renderTargetManager = renderTargets;
            _fullscreenRenderer = fullscreenRenderer;
            _passExecutor = passExecutor;
            _dispatcher = dispatcher;
            _renderPipelineGraphBuilder = graphBuilder;
            _renderPipeline = pipeline;
            _renderGraphExecutor = graphExecutor;
            _renderGraphPlan = graphPlan;

            _compiledPipelineRevision = pipeline.Revision;
            _compiledExtensionsRevision =
                graphBuilder.LastBuildExtensionRevision;
        }
        catch
        {
            TryDispose(graphExecutor);
            TryDispose(passExecutor);

            if (dispatcher is not null)
            {
                TryDispose(dispatcher);
            }
            else
            {
                TryDispose(textureRenderer);
            }

            TryDispose(fullscreenRenderer);
            TryDispose(renderTargets);
            TryDispose(textures);
            TryDispose(buffers);
            TryDispose(shaders);

            throw;
        }
    }

    public void BeginFrame()
    {
        ThrowIfDisposed();

        _renderQueue.Clear();
    }

    public void Submit(IRenderCommand command)
    {
        ThrowIfDisposed();

        _renderQueue.Submit(command);
    }

    public void Submit(DrawWorldTextureData command)
    {
        ThrowIfDisposed();

        _renderQueue.Submit(command);
    }

    public void EndFrame()
    {
        ThrowIfDisposed();

        RenderPipelineGraphBuilder.Validate(_renderPipeline);

        RebuildRenderGraphIfNeeded();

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

        ValidateSize(logicalWidth, logicalHeight);
        ValidateSize(framebufferWidth, framebufferHeight);

        _passExecutor.Resize(
            logicalWidth,
            logicalHeight,
            framebufferWidth,
            framebufferHeight);

        var updatedPlan = _renderPipelineGraphBuilder.Build(
            _renderPipeline,
            logicalWidth,
            logicalHeight);

        _logicalWidth = logicalWidth;
        _logicalHeight = logicalHeight;

        _renderGraphPlan = updatedPlan;

        _compiledPipelineRevision = _renderPipeline.Revision;
        _compiledExtensionsRevision =
            _renderPipelineGraphBuilder.LastBuildExtensionRevision;
    }

    private void RebuildRenderGraphIfNeeded()
    {
        var pipelineChanged =
            _compiledPipelineRevision != _renderPipeline.Revision;

        var extensionsChanged =
            _compiledExtensionsRevision !=
            _renderPipelineGraphBuilder.Extensions.Revision;

        if (!pipelineChanged && !extensionsChanged)
        {
            return;
        }

        var updatedPlan = _renderPipelineGraphBuilder.Build(
            _renderPipeline,
            _logicalWidth,
            _logicalHeight);

        _renderGraphPlan = updatedPlan;

        _compiledPipelineRevision = _renderPipeline.Revision;
        _compiledExtensionsRevision =
            _renderPipelineGraphBuilder.LastBuildExtensionRevision;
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

    private static void TryDispose(IDisposable? resource)
    {
        try
        {
            resource?.Dispose();
        }
        catch
        {
            // Не заменяем исходную ошибку конструктора.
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

        DisposeResource(_renderGraphExecutor, errors);
        DisposeResource(_passExecutor, errors);
        DisposeResource(_dispatcher, errors);
        DisposeResource(_fullscreenRenderer, errors);
        DisposeResource(_renderTargetManager, errors);
        DisposeResource(_textureManager, errors);
        DisposeResource(_bufferManager, errors);
        DisposeResource(_shaderManager, errors);

        if (errors.Count > 0)
        {
            throw new AggregateException(
                "One or more WebGL graphics resources could not be released.",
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
}