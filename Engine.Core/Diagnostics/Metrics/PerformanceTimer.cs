using System.Diagnostics;

namespace Engine.Core.Diagnostics.Metrics;

public readonly struct PerformanceTimer
{
    private readonly long _startTimestamp;
    private readonly bool _started;

    private PerformanceTimer(long startTimestamp)
    {
        _startTimestamp = startTimestamp;
        _started = true;
    }

    public static PerformanceTimer Start()
    {
        return new PerformanceTimer(
            Stopwatch.GetTimestamp());
    }

    public TimeSpan Elapsed =>
        _started
            ? Stopwatch.GetElapsedTime(_startTimestamp)
            : TimeSpan.Zero;
}