using Engine.Runtime;

namespace Engine.Hosting.Browser;

public sealed class BrowserGameHostOptions
{
    public EngineRuntimeOptions RuntimeOptions { get; init; } =
        new()
        {
            ToolingEnabled = false
        };
}