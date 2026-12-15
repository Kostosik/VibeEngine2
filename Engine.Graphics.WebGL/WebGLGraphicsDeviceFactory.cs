using Engine.Graphics;
using System.Runtime.Versioning;

namespace Engine.Graphics.WebGL;

[SupportedOSPlatform("browser")]
public sealed class WebGLGraphicsDeviceFactory
    : IGraphicsDeviceFactory<
        WebGLGraphicsDeviceContext,
        WebGLGraphicsDeviceOptions>
{
    public IGraphicsDevice CreateDevice(
        WebGLGraphicsDeviceContext context,
        WebGLGraphicsDeviceOptions options)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(options.Camera);

        return new WebGLGraphicsDevice(
            context,
            options.Camera,
            options.LogicalWidth,
            options.LogicalHeight,
            options.FramebufferWidth,
            options.FramebufferHeight);
    }
}