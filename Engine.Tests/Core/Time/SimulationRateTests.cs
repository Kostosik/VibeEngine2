using Engine.Core.Time;

namespace Engine.Tests.Time;

public sealed class SimulationRateTests
{
    [Theory]
    [InlineData(1, 65536)]
    [InlineData(20, 3277)]
    [InlineData(30, 2185)]
    [InlineData(60, 1092)]
    [InlineData(120, 546)]
    [InlineData(144, 455)]
    [InlineData(65536, 1)]
    public void SimulationDelta_UsesDeterministicRounding(
    int ticksPerSecond,
    int expectedRaw)
    {
        var rate = new SimulationRate(ticksPerSecond);

        Assert.Equal(
            expectedRaw,
            rate.SimulationDelta.RawValue);
    }

    [Fact]
    public void DefaultSimulationRateIsInvalid()
    {
        var rate = default(SimulationRate);

        Assert.False(rate.IsValid);

        Assert.Throws<InvalidOperationException>(
            () => { _ = rate.TickDuration; });

        Assert.Throws<InvalidOperationException>(
            () => { _ = rate.SimulationDelta; });
    }

    [Fact]
    public void ConstructedSimulationRateIsValid()
    {
        var rate = new SimulationRate(60);

        Assert.True(rate.IsValid);
    }

    [Fact]
    public void TickOverflowThrows()
    {
        var tick = new Tick(ulong.MaxValue);

        Assert.Throws<OverflowException>(
            () => { _ = tick + 1UL; });

        Assert.Throws<OverflowException>(
            () => { tick++; });
    }

    [Fact]
    public void TickDurationIsCalculatedCorrectly()
    {
        var rate =
            new SimulationRate(20);

        Assert.Equal(
            50,
            rate.TickDuration.TotalMilliseconds);
    }

    [Fact]
    public void TickRateAboveFixedPointResolutionThrows()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new SimulationRate(65_537));
    }

    [Fact]
    public void ZeroTicksPerSecondThrows()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () =>
            {
                new SimulationRate(0);
            });
    }

    [Fact]
    public void NegativeTicksPerSecondThrows()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () =>
            {
                new SimulationRate(-1);
            });
    }
}