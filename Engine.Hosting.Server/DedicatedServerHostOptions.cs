using Engine.Content.Loading;
using Engine.Runtime;
using Engine.Core.Application;
using Engine.Core.Time;

namespace Engine.Hosting.Server;

public sealed class DedicatedServerHostOptions
{
    private TimeSpan? _maximumFrameDelta;
    private int? _maximumFixedStepsPerUpdate;

    public TimeSpan MaximumFrameDelta
    {
        get => _maximumFrameDelta
            ?? RuntimeOptions.GameLoop.MaxFrameDelta.Value;

        init => _maximumFrameDelta = value;
    }

    public int MaximumFixedStepsPerUpdate
    {
        get => _maximumFixedStepsPerUpdate
            ?? RuntimeOptions.GameLoop.MaxFixedStepsPerFrame;

        init => _maximumFixedStepsPerUpdate = value;
    }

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

    internal GameLoopOptions ResolveGameLoopOptions()
    {
        return new GameLoopOptions
        {
            MaxFrameDelta = new Duration(MaximumFrameDelta),

            MaxFixedStepsPerFrame =
                MaximumFixedStepsPerUpdate,

            OverloadPolicy =
                RuntimeOptions.GameLoop.OverloadPolicy
        };
    }

    public TimeSpan UpdateInterval { get; init; } =
        TimeSpan.FromSeconds(1.0 / 60.0);
}