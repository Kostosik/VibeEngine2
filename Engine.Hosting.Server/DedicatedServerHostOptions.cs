using Engine.Content.Loading;
using Engine.Runtime;

namespace Engine.Hosting.Server;

public sealed class DedicatedServerHostOptions
{
    /// <summary>
    /// Maximum elapsed time processed by one server update.
    /// Larger delays are clamped.
    /// </summary>
    public TimeSpan MaximumFrameDelta { get; init; } =
        TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// Maximum number of fixed simulation steps per server update.
    /// Remaining accumulated time is discarded after this limit.
    /// </summary>
    public int MaximumFixedStepsPerUpdate { get; init; } = 8;

    public EngineRuntimeOptions RuntimeOptions { get; init; } =
        new()
        {
            ToolingEnabled = false
        };

    public string? AssetsDirectory { get; init; }

    public Action<ContentLoaderRegistry>? ConfigureContentLoaders
    {
        get;
        init;
    }

    public TimeSpan UpdateInterval { get; init; } =
        TimeSpan.FromSeconds(1.0 / 60.0);
}