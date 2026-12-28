namespace Engine.Networking.Simulation;

public sealed class ClientTickCoordinatorOptions
{
    public TimeSpan MaxSampleAge { get; init; } =
        TimeSpan.FromMilliseconds(500);

    public TimeSpan InitialRoundTripTime { get; init; } =
        TimeSpan.FromMilliseconds(100);

    public int SafetyTicks { get; init; } = 1;

    internal void Validate()
    {
        if (MaxSampleAge <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(MaxSampleAge));
        }

        if (InitialRoundTripTime < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(InitialRoundTripTime));
        }

        if (SafetyTicks < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(SafetyTicks));
        }
    }
}