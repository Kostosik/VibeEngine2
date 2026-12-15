using Engine.Camera;

namespace Engine.Graphics.WebGL;

public readonly record struct WebGLGraphicsDeviceOptions(
    int LogicalWidth,
    int LogicalHeight,
    int FramebufferWidth,
    int FramebufferHeight,
    Camera2D Camera);