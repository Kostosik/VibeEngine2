using Engine.Graphics.Commands;
using Engine.Graphics.Rendering;
using Engine.Graphics.Resources;
using Engine.Graphics.WebGL.Resources;
using Engine.Graphics2D.Commands;
using System.Runtime.Versioning;

namespace Engine.Graphics.WebGL.Rendering;
[SupportedOSPlatform("browser")]
internal sealed class WebGLRenderCommandDispatcher : IDisposable
{
    private readonly WebGLTextureRenderer _textureRenderer;
    private readonly WebGLTextureManager _textures;
    private readonly WebGLRenderTargetManager _renderTargets;

    private int _renderWidth;
    private int _renderHeight;

    private bool _passActive;
    private bool _textureRendererActive;
    private bool _disposed;

    public WebGLRenderCommandDispatcher(
        WebGLTextureRenderer textureRenderer,
        WebGLTextureManager textures,
        WebGLRenderTargetManager renderTargets)
    {
        ArgumentNullException.ThrowIfNull(textureRenderer);
        ArgumentNullException.ThrowIfNull(textures);
        ArgumentNullException.ThrowIfNull(renderTargets);

        _textureRenderer = textureRenderer;
        _textures = textures;
        _renderTargets = renderTargets;
    }

    public void BeginPass(
        int renderWidth,
        int renderHeight)
    {
        ThrowIfDisposed();

        if (_passActive)
        {
            throw new InvalidOperationException(
                "A WebGL render-command pass is already active.");
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(renderWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(renderHeight);

        _renderWidth = renderWidth;
        _renderHeight = renderHeight;

        _textureRendererActive = false;
        _passActive = true;
    }

    public void Execute(IRenderCommand command)
    {
        ThrowIfDisposed();
        EnsurePassActive();

        ArgumentNullException.ThrowIfNull(command);

        switch (command)
        {
            case DrawTextureCommand drawTexture:
                if (!_textures.Exists(drawTexture.Texture))
                {
                    return;
                }

                BeginTextureRenderer();
                _textureRenderer.Draw(drawTexture);
                return;

            case DrawWorldTextureCommand drawWorldTexture:
                if (!_textures.Exists(drawWorldTexture.Texture))
                {
                    return;
                }

                BeginTextureRenderer();
                _textureRenderer.DrawWorld(drawWorldTexture);
                return;

            case DrawUiTextureCommand drawUiTexture:
                if (!_textures.Exists(drawUiTexture.Texture))
                {
                    return;
                }

                BeginTextureRenderer();
                _textureRenderer.Draw(drawUiTexture);
                return;

            case DrawUiRectangleCommand drawUiRectangle:
                BeginTextureRenderer();
                _textureRenderer.Draw(drawUiRectangle);
                return;

            case DrawUiTextCommand drawUiText:
                BeginTextureRenderer();
                _textureRenderer.Draw(drawUiText);
                return;
            case DrawRenderTargetCommand drawRenderTarget:
                ExecuteRenderTarget(drawRenderTarget);
                return;

            default:
                throw new NotSupportedException(
                    $"WebGL render command '{command.GetType().Name}' " +
                    "is not supported by the current dispatcher.");
        }
    }

    public void Execute(DrawWorldTextureData command)
    {
        ThrowIfDisposed();
        EnsurePassActive();

        if (!_textures.Exists(command.Texture))
        {
            return;
        }

        BeginTextureRenderer();
        _textureRenderer.DrawWorld(command);
    }

    private void ExecuteRenderTarget(
        DrawRenderTargetCommand command)
    {
        if (!_renderTargets.Exists(command.Target))
        {
            return;
        }

        var description = _renderTargets.GetDescription(
            command.Target);

        if (!description.HasColorAttachment)
        {
            throw new InvalidOperationException(
                $"Render target '{command.Target.Value}' " +
                "does not have a color attachment.");
        }

        var texture = _renderTargets.GetColorTexture(
            command.Target);

        if (!_textures.Exists(texture))
        {
            return;
        }

        BeginTextureRenderer();

        _textureRenderer.Draw(
            new DrawTextureCommand(
                texture,
                command.Position,
                command.Size,
                command.UV,
                command.Layer));
    }

    private void BeginTextureRenderer()
    {
        if (_textureRendererActive)
        {
            return;
        }

        _textureRenderer.Begin(
            _renderWidth,
            _renderHeight);

        _textureRendererActive = true;
    }

    /// <summary>
    /// Flushes the current renderer without ending the render pass.
    /// Fullscreen operations use this to preserve command ordering.
    /// </summary>
    public void Flush()
    {
        ThrowIfDisposed();

        EndTextureRenderer();
    }

    private void EndTextureRenderer()
    {
        if (!_textureRendererActive)
        {
            return;
        }

        try
        {
            _textureRenderer.End();
        }
        finally
        {
            _textureRendererActive = false;
        }
    }

    public void EndPass()
    {
        ThrowIfDisposed();

        if (!_passActive)
        {
            return;
        }

        try
        {
            EndTextureRenderer();
        }
        finally
        {
            _passActive = false;
        }
    }

    private void EnsurePassActive()
    {
        if (!_passActive)
        {
            throw new InvalidOperationException(
                "No WebGL render-command pass is active.");
        }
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

        try
        {
            EndPass();
        }
        catch (Exception exception)
        {
            errors.Add(exception);
        }

        try
        {
            _textureRenderer.Dispose();
        }
        catch (Exception exception)
        {
            errors.Add(exception);
        }

        _disposed = true;

        if (errors.Count > 0)
        {
            throw new AggregateException(
                "WebGL render-command dispatcher could not be fully released.",
                errors);
        }
    }
}