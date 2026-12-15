using Engine.Runtime;

namespace Engine.Hosting.Server;

public sealed class DedicatedServerHostOptions
{
    public EngineRuntimeOptions RuntimeOptions { get; init; } =
        new()
        {
            ToolingEnabled = false
        };

    /// <summary>
    /// Interval between server game-loop updates.
    /// </summary>
    public TimeSpan UpdateInterval { get; init; } =
        TimeSpan.FromSeconds(1.0 / 60.0);
}