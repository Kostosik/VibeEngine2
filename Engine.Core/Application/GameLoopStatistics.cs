using Engine.Core.Time;

namespace Engine.Core.Application;

/// <summary>
/// Statistics of the last successfully completed game loop update.
/// </summary>
public readonly record struct GameLoopStatistics(
    Duration InputDelta,
    Duration AcceptedDelta,
    int FixedSteps,
    Duration DroppedSimulationTime,
    Duration Accumulator,
    bool IsOverloaded)
{
    public Duration ClampedTime =>
        InputDelta - AcceptedDelta;
}