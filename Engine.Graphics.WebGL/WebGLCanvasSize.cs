namespace Engine.Graphics.WebGL;

public readonly record struct WebGLCanvasSize(
    int LogicalWidth,
    int LogicalHeight,
    int FramebufferWidth,
    int FramebufferHeight);