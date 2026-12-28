using Engine.Core.Time;

namespace Engine.Networking.Simulation;

/// <summary>
/// Estimates authoritative simulation timing and
/// selects target ticks for outgoing commands.
/// </summary>
public sealed class ClientTickCoordinator
{
    private readonly IClock _clock;

    private readonly ClientTickCoordinatorOptions _options;

    private ReceivedSimulationTickSample? _latestSample;

    private TimeSpan? _roundTripTime;

    public ClientTickCoordinator(
        IClock clock,
        ClientTickCoordinatorOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(clock);

        options ??= new ClientTickCoordinatorOptions();

        options.Validate();

        _clock = clock;
        _options = options;
    }

    public ReceivedSimulationTickSample? LatestSample =>
        _latestSample;

    public TimeSpan RoundTripTime =>
        _roundTripTime ??
        _options.InitialRoundTripTime;

    public bool HasRoundTripTime =>
        _roundTripTime.HasValue;

    public bool ObserveSample(
        ReceivedSimulationTickSample received)
    {
        if (!received.Sample.IsValid ||
            received.ReceivedAt < TimeSpan.Zero ||
            received.ReceivedAt > _clock.Elapsed)
        {
            return false;
        }

        if (_latestSample is { } previous &&
            received.Sample.Sequence <=
                previous.Sample.Sequence)
        {
            return false;
        }

        _latestSample = received;

        return true;
    }

    public void ObserveRoundTripTime(
        TimeSpan roundTripTime)
    {
        if (roundTripTime < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(roundTripTime));
        }

        _roundTripTime = roundTripTime;
    }

    public bool TryEstimateServerTick(
        out Tick tick)
    {
        tick = default;

        if (!TryGetFreshSample(
                out var received,
                out var age))
        {
            return false;
        }

        var elapsedSeconds =
            age.TotalSeconds +
            RoundTripTime.TotalSeconds * 0.5;

        var elapsedTicks = Math.Floor(
            elapsedSeconds *
            received.Sample.SimulationRate);

        return TryAdvanceTick(
            received.Sample.NextTick,
            elapsedTicks,
            out tick);
    }

    public bool TryGetTargetTick(
        out Tick targetTick)
    {
        targetTick = default;

        if (!TryEstimateServerTick(
                out var estimatedTick) ||
            _latestSample is not { } received)
        {
            return false;
        }

        var lead = Math.Ceiling(
            RoundTripTime.TotalSeconds *
            0.5 *
            received.Sample.SimulationRate);

        lead += _options.SafetyTicks;

        if (lead > received.Sample.MaxFutureTicks)
        {
            return false;
        }

        return TryAdvanceTick(
            estimatedTick,
            lead,
            out targetTick);
    }

    private bool TryGetFreshSample(
        out ReceivedSimulationTickSample received,
        out TimeSpan age)
    {
        received = default;
        age = default;

        if (!_clock.IsRunning ||
            _latestSample is not { } latest)
        {
            return false;
        }

        age = _clock.Elapsed - latest.ReceivedAt;

        if (age < TimeSpan.Zero ||
            age > _options.MaxSampleAge)
        {
            return false;
        }

        received = latest;

        return true;
    }

    private static bool TryAdvanceTick(
        Tick tick,
        double offset,
        out Tick result)
    {
        result = default;

        if (!double.IsFinite(offset) ||
            offset < 0 ||
            offset >= 18446744073709551616.0)
        {
            return false;
        }

        var value = (ulong)offset;

        if (value > ulong.MaxValue - tick.Value)
        {
            return false;
        }

        result = tick + value;

        return true;
    }

    public void Reset()
    {
        _latestSample = null;

        _roundTripTime = null;
    }
}