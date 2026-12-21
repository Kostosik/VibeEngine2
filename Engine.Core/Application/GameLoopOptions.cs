using Engine.Core.Time;

namespace Engine.Core.Application;

public sealed class GameLoopOptions
{
    public Duration MaxFrameDelta { get; init; } =
        Duration.FromMilliseconds(250);

    public int MaxFixedStepsPerFrame { get; init; } = 8;

    public SimulationOverloadPolicy OverloadPolicy { get; init; } =
        SimulationOverloadPolicy.DropBacklog;
}