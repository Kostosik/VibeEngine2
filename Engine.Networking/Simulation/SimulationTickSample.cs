using Engine.Core.Time;

namespace Engine.Networking.Simulation;

/// <summary>
/// Authoritative simulation timing sample.
/// </summary>
public readonly record struct SimulationTickSample(
    ulong Sequence,
    Tick NextTick,
    int SimulationRate,
    int MaxFutureTicks)
{
    public bool IsValid =>
        Sequence != 0 &&
        NextTick.Value != 0 &&
        SimulationRate > 0 &&
        MaxFutureTicks >= 0 &&
        MaxFutureTicks < int.MaxValue;
}