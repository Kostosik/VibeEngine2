using Engine.Graphics;
using Engine.Graphics.Commands;
using Engine.Graphics.Fonts;
using Engine.Graphics.Rendering;
using Engine.Graphics.Rendering.RenderGraph;
using Engine.Graphics.Resources;

namespace Engine.Tests.UI.Helpers;

internal sealed class RecordingGraphicsDevice
    : IGraphicsDevice
{
    public IRenderGraphExtensionRegistry RenderGraphExtensions =>
        new RenderGraphExtensionRegistry();

    public List<IRenderCommand> Commands { get; } = new();

    public ITextureManager Textures => null!;

    public IFontManager Fonts { get; }

    public IGraphicsBufferManager Buffers => null!;

    public IShaderManager Shaders => null!;

    public IRenderTargetManager RenderTargets => null!;

    public RenderPipeline Pipeline => null!;

    public bool IsDisposed { get; private set; }

    public RecordingGraphicsDevice(IFontManager fonts)
    {
        Fonts = fonts;
    }

    public void BeginFrame()
    {
    }

    public void Submit(IRenderCommand command)
    {
        Commands.Add(command);
    }

    public void EndFrame()
    {
    }

    public void Resize(
        int x,
        int y,
        int width,
        int height)
    {
    }

    public void Dispose()
    {
        IsDisposed = true;
    }
}