namespace Engine.Core.Determinism;

/// <summary>
/// Identifies the version of the engine's deterministic
/// simulation algorithms and numeric behavior.
/// </summary>
/// <remarks>
/// Increment when changes to deterministic algorithms
/// can produce different simulation results from the
/// same initial state and input sequence.
///
/// This version is independent of serialization formats,
/// network protocols and game-specific rules.
/// </remarks>
public static class DeterministicSimulationVersion
{
    /// <summary>
    /// Current deterministic simulation version.
    /// </summary>
    public const int Current = 2;

    /// <summary>
    /// Determines whether the specified deterministic
    /// simulation version is supported.
    /// </summary>
    public static bool IsCompatible(int version)
    {
        return version == Current;
    }
}