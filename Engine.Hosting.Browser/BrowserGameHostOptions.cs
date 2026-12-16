using Engine.Runtime;

namespace Engine.Hosting.Browser;

public sealed class BrowserGameHostOptions
{
    public BrowserInputOptions Input { get; init; } = new();
    public EngineRuntimeOptions RuntimeOptions { get; init; } =
        new()
        {
            ToolingEnabled = false
        };
}