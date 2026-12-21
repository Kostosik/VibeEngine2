namespace Engine.Core.Application;

/// <summary>
/// Defines how the game loop handles accumulated
/// simulation time after reaching the fixed step limit.
/// </summary>
public enum SimulationOverloadPolicy
{
    /// <summary>
    /// Discards all remaining accumulated time.
    /// </summary>
    DropBacklog = 0,

    /// <summary>
    /// Discards complete pending ticks while preserving
    /// the fractional tick remainder.
    /// </summary>
    DropExcessTicks = 1,

    /// <summary>
    /// Preserves accumulated time for subsequent frames.
    /// </summary>
    PreserveBacklog = 2
}