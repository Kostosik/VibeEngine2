namespace Engine.Networking.Simulation;

/// <summary>
/// Authoritative timing sample with local receive time.
/// </summary>
public readonly record struct ReceivedSimulationTickSample(
    SimulationTickSample Sample,
    TimeSpan ReceivedAt);