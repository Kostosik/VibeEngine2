namespace Engine.Core.Systems;

public readonly record struct SystemExecutionStatistics(
    SystemPhase Phase,
    int PlannedSystemCount,
    int StartedSystemCount,
    int CompletedSystemCount,
    bool IsSuccessful);