using Engine.Core.Time;
using Engine.Networking.Simulation;
using Engine.Tests.Application;

namespace Engine.Tests.Networking.Simulation;

public sealed class ClientTickCoordinatorTests
{
    [Theory]
    [InlineData(20, 100, 50, 8, 102UL, 104UL)]
    [InlineData(30, 200, 100, 12, 106UL, 110UL)]
    [InlineData(60, 100, 50, 8, 106UL, 110UL)]
    [InlineData(20, 0, 0, 8, 100UL, 101UL)]
    public void CalculatesEstimatedAndTargetTick(
        int simulationRate,
        int rttMilliseconds,
        int ageMilliseconds,
        int maxFutureTicks,
        ulong expectedEstimatedTick,
        ulong expectedTargetTick)
    {
        var clock = new TestClock();

        clock.Start();

        var coordinator =
            new ClientTickCoordinator(clock);

        Assert.True(
            coordinator.ObserveSample(
                CreateSample(
                    clock,
                    simulationRate: simulationRate,
                    maxFutureTicks: maxFutureTicks)));

        coordinator.ObserveRoundTripTime(
            TimeSpan.FromMilliseconds(rttMilliseconds));

        clock.Advance(
            TimeSpan.FromMilliseconds(ageMilliseconds));

        Assert.True(
            coordinator.TryEstimateServerTick(
                out var estimatedTick));

        Assert.Equal(
            new Tick(expectedEstimatedTick),
            estimatedTick);

        Assert.True(
            coordinator.TryGetTargetTick(
                out var targetTick));

        Assert.Equal(
            new Tick(expectedTargetTick),
            targetTick);
    }

    [Fact]
    public void UsesInitialRoundTripTimeUntilMeasured()
    {
        var clock = new TestClock();

        clock.Start();

        var coordinator =
            new ClientTickCoordinator(clock);

        Assert.False(coordinator.HasRoundTripTime);

        Assert.Equal(
            TimeSpan.FromMilliseconds(100),
            coordinator.RoundTripTime);

        Assert.True(
            coordinator.ObserveSample(
                CreateSample(clock)));

        Assert.True(
            coordinator.TryGetTargetTick(
                out var initialTarget));

        Assert.Equal(new Tick(103), initialTarget);

        coordinator.ObserveRoundTripTime(
            TimeSpan.Zero);

        Assert.True(coordinator.HasRoundTripTime);

        Assert.True(
            coordinator.TryGetTargetTick(
                out var measuredTarget));

        Assert.Equal(new Tick(101), measuredTarget);
    }

    [Fact]
    public void RejectsMissingAndExpiredSamples()
    {
        var clock = new TestClock();

        clock.Start();

        var coordinator =
            new ClientTickCoordinator(clock);

        Assert.False(
            coordinator.TryGetTargetTick(out _));

        Assert.True(
            coordinator.ObserveSample(
                CreateSample(clock)));

        clock.Advance(
            TimeSpan.FromMilliseconds(500));

        Assert.True(
            coordinator.TryGetTargetTick(out _));

        clock.Advance(
            TimeSpan.FromMilliseconds(1));

        Assert.False(
            coordinator.TryEstimateServerTick(out _));

        Assert.False(
            coordinator.TryGetTargetTick(out _));

        Assert.True(
            coordinator.ObserveSample(
                CreateSample(
                    clock,
                    sequence: 2,
                    nextTick: 110)));

        Assert.True(
            coordinator.TryGetTargetTick(out _));
    }

    [Fact]
    public void RejectsDuplicateAndOutOfOrderSamples()
    {
        var clock = new TestClock();

        clock.Start();

        var coordinator =
            new ClientTickCoordinator(clock);

        var latest = CreateSample(
            clock,
            sequence: 10,
            nextTick: 100);

        Assert.True(
            coordinator.ObserveSample(latest));

        clock.Advance(
            TimeSpan.FromMilliseconds(50));

        Assert.False(
            coordinator.ObserveSample(
                CreateSample(
                    clock,
                    sequence: 9,
                    nextTick: 99)));

        Assert.False(
            coordinator.ObserveSample(
                CreateSample(
                    clock,
                    sequence: 10,
                    nextTick: 101)));

        Assert.Equal(
            latest,
            coordinator.LatestSample);

        Assert.True(
            coordinator.ObserveSample(
                CreateSample(
                    clock,
                    sequence: 11,
                    nextTick: 102)));
    }

    [Theory]
    [InlineData(8, true)]
    [InlineData(7, false)]
    public void RespectsCommandLeadWindow(
        int maxFutureTicks,
        bool expectedSuccess)
    {
        var clock = new TestClock();

        clock.Start();

        var coordinator =
            new ClientTickCoordinator(clock);

        Assert.True(
            coordinator.ObserveSample(
                CreateSample(
                    clock,
                    maxFutureTicks: maxFutureTicks)));

        coordinator.ObserveRoundTripTime(
            TimeSpan.FromMilliseconds(700));

        Assert.Equal(
            expectedSuccess,
            coordinator.TryGetTargetTick(
                out var targetTick));

        if (expectedSuccess)
        {
            Assert.Equal(
                new Tick(115),
                targetTick);
        }
        else
        {
            Assert.Equal(
                Tick.Zero,
                targetTick);
        }
    }

    [Fact]
    public void RejectsTickOverflow()
    {
        var clock = new TestClock();

        clock.Start();

        var coordinator =
            new ClientTickCoordinator(clock);

        Assert.True(
            coordinator.ObserveSample(
                CreateSample(
                    clock,
                    nextTick: ulong.MaxValue)));

        Assert.False(
            coordinator.TryEstimateServerTick(out _));

        Assert.False(
            coordinator.TryGetTargetTick(out _));

        coordinator.ObserveRoundTripTime(
            TimeSpan.Zero);

        Assert.True(
            coordinator.TryEstimateServerTick(
                out var estimatedTick));

        Assert.Equal(
            new Tick(ulong.MaxValue),
            estimatedTick);

        Assert.False(
            coordinator.TryGetTargetTick(out _));
    }

    [Fact]
    public void ResetClearsTimingAndAllowsNewSequence()
    {
        var clock = new TestClock();

        clock.Start();

        var coordinator =
            new ClientTickCoordinator(clock);

        Assert.True(
            coordinator.ObserveSample(
                CreateSample(
                    clock,
                    sequence: 100)));

        coordinator.ObserveRoundTripTime(
            TimeSpan.FromMilliseconds(200));

        coordinator.Reset();

        Assert.Null(coordinator.LatestSample);

        Assert.False(coordinator.HasRoundTripTime);

        Assert.Equal(
            TimeSpan.FromMilliseconds(100),
            coordinator.RoundTripTime);

        Assert.False(
            coordinator.TryGetTargetTick(out _));

        Assert.True(
            coordinator.ObserveSample(
                CreateSample(
                    clock,
                    sequence: 1,
                    nextTick: 10)));

        Assert.True(
            coordinator.TryGetTargetTick(out _));
    }

    private static ReceivedSimulationTickSample CreateSample(
        TestClock clock,
        ulong sequence = 1,
        ulong nextTick = 100,
        int simulationRate = 20,
        int maxFutureTicks = 8)
    {
        return new ReceivedSimulationTickSample(
            new SimulationTickSample(
                sequence,
                new Tick(nextTick),
                simulationRate,
                maxFutureTicks),
            clock.Elapsed);
    }
}