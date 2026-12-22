using Engine.Core.Diagnostics.Metrics;

namespace Engine.Tests.Core.Diagnostics.Metrics;

public sealed class PerformanceTimerTests
{
    [Fact]
    public void ElapsedDoesNotDecrease()
    {
        var timer = PerformanceTimer.Start();

        var previous = timer.Elapsed;

        for (var i = 0; i < 100; i++)
        {
            var current = timer.Elapsed;

            Assert.True(current >= previous);

            previous = current;
        }
    }
    [Fact]
    public void Start_CreatesRunningTimer()
    {
        var timer = PerformanceTimer.Start();

        Thread.Sleep(10);

        Assert.True(
            timer.Elapsed > TimeSpan.Zero);
    }

    [Fact]
    public void DefaultTimerHasZeroElapsedTime()
    {
        var timer = default(PerformanceTimer);

        Assert.Equal(
            TimeSpan.Zero,
            timer.Elapsed);
    }
}