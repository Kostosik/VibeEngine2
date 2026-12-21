using Engine.Core.Math;

namespace Engine.Core.Time;

public readonly record struct SimulationRate
{
    public SimulationRate(
        int ticksPerSecond)
    {
        if (ticksPerSecond <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(ticksPerSecond));
        }

        if (ticksPerSecond > Fixed32.One.RawValue)
        {
            throw new ArgumentOutOfRangeException(
                nameof(ticksPerSecond),
                ticksPerSecond,
                "Simulation rate exceeds Fixed32 time resolution.");
        }

        TicksPerSecond = ticksPerSecond;
    }

    public int TicksPerSecond { get; }

    public bool IsValid =>
        TicksPerSecond > 0 &&
        TicksPerSecond <= Fixed32.One.RawValue;

    public Duration TickDuration
    {
        get
        {
            EnsureValid();

            return Duration.FromSeconds(
                1.0 / TicksPerSecond);
        }
    }

    public Fixed32 SimulationDelta
    {
        get
        {
            EnsureValid();

            return Fixed32.FromRatio(
                1,
                TicksPerSecond);
        }
    }

    private void EnsureValid()
    {
        if (!IsValid)
        {
            throw new InvalidOperationException(
                "Simulation rate is not valid.");
        }
    }
}