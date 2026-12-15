namespace Engine.Hosting.Browser;

public sealed class BrowserGraphicsOptions
{
    public string CanvasElementId { get; init; } = string.Empty;

    public string WebGLModuleUrl { get; init; } = string.Empty;

    internal void Validate()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(CanvasElementId);
        ArgumentException.ThrowIfNullOrWhiteSpace(WebGLModuleUrl);
    }
}