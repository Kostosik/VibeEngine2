using Engine.Core.Diagnostics.Metrics;

namespace Engine.Tests.Core.Diagnostics.Metrics;

public sealed class MetricCollectorTests
{
    [Fact]
    public void MetricTypeCannotBeChanged()
    {
        var metrics = new MetricCollector();

        metrics.Increment("Test", 5);

        Assert.Throws<InvalidOperationException>(
            () => metrics.Set("Test", 10));

        Assert.Throws<InvalidOperationException>(
            () => metrics.RecordTime(
                "Test",
                TimeSpan.Zero));

        Assert.True(metrics.TryGet("Test", out var metric));

        Assert.Equal(MetricType.Counter, metric.Type);
        Assert.Equal(5, metric.Value);

        metrics.Set("Gauge", 10);

        Assert.Throws<InvalidOperationException>(
            () => metrics.Increment("Gauge"));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void NonFiniteValuesAreRejected(double value)
    {
        var metrics = new MetricCollector();

        Assert.Throws<ArgumentOutOfRangeException>(
            () => metrics.Increment("Counter", value));

        Assert.Throws<ArgumentOutOfRangeException>(
            () => metrics.Set("Gauge", value));

        Assert.Empty(metrics.Metrics);
    }

    [Fact]
    public void NegativeCounterIncrementIsRejected()
    {
        var metrics = new MetricCollector();

        Assert.Throws<ArgumentOutOfRangeException>(
            () => metrics.Increment("Test", -1));

        Assert.Empty(metrics.Metrics);
    }

    [Fact]
    public void CounterOverflowPreservesPreviousValue()
    {
        var metrics = new MetricCollector();

        metrics.Increment("Test", double.MaxValue);

        Assert.Throws<OverflowException>(
            () => metrics.Increment("Test", double.MaxValue));

        Assert.True(metrics.TryGet("Test", out var metric));
        Assert.Equal(double.MaxValue, metric.Value);
    }

    [Fact]
    public void GaugeAcceptsNegativeValues()
    {
        var metrics = new MetricCollector();

        metrics.Set("Test", -10);

        Assert.True(metrics.TryGet("Test", out var metric));
        Assert.Equal(-10, metric.Value);
    }

    [Fact]
    public void NegativeDurationIsRejected()
    {
        var metrics = new MetricCollector();

        Assert.Throws<ArgumentOutOfRangeException>(
            () => metrics.RecordTime(
                "Test",
                TimeSpan.FromTicks(-1)));

        Assert.Empty(metrics.Metrics);
    }

    [Fact]
    public void RecordTimeReplacesPreviousDuration()
    {
        var metrics = new MetricCollector();

        metrics.RecordTime(
            "Test",
            TimeSpan.FromMilliseconds(5));

        metrics.RecordTime(
            "Test",
            TimeSpan.FromMilliseconds(2));

        Assert.True(metrics.TryGet("Test", out var metric));
        Assert.Equal(MetricType.Timing, metric.Type);
        Assert.Equal(2, metric.Value);
    }

    [Fact]
    public void ClearAllowsMetricTypeToBeChanged()
    {
        var metrics = new MetricCollector();

        metrics.Increment("Test");
        metrics.Clear();

        metrics.Set("Test", 10);

        Assert.Equal(1, metrics.Count);

        Assert.True(metrics.TryGet("Test", out var metric));
        Assert.Equal(MetricType.Gauge, metric.Type);
    }

    [Fact]
    public void Increment_CreatesCounter()
    {
        var metrics = new MetricCollector();

        metrics.Increment("Entities.Created", 5);

        Assert.True(
            metrics.TryGet(
                "Entities.Created",
                out var metric));

        Assert.Equal(
            MetricType.Counter,
            metric.Type);

        Assert.Equal(
            5,
            metric.Value);
    }

    [Fact]
    public void Increment_AddsToExistingCounter()
    {
        var metrics = new MetricCollector();

        metrics.Increment("Entities.Created", 5);
        metrics.Increment("Entities.Created", 3);

        metrics.TryGet(
            "Entities.Created",
            out var metric);

        Assert.Equal(8, metric.Value);
    }

    [Fact]
    public void Set_CreatesGauge()
    {
        var metrics = new MetricCollector();

        metrics.Set("Entities.Active", 42);

        metrics.TryGet(
            "Entities.Active",
            out var metric);

        Assert.Equal(
            MetricType.Gauge,
            metric.Type);

        Assert.Equal(
            42,
            metric.Value);
    }

    [Fact]
    public void Set_ReplacesGaugeValue()
    {
        var metrics = new MetricCollector();

        metrics.Set("Entities.Active", 42);
        metrics.Set("Entities.Active", 100);

        metrics.TryGet(
            "Entities.Active",
            out var metric);

        Assert.Equal(100, metric.Value);
    }

    [Fact]
    public void RecordTime_StoresMilliseconds()
    {
        var metrics = new MetricCollector();

        metrics.RecordTime(
            "Simulation.Update",
            TimeSpan.FromMilliseconds(2.5));

        metrics.TryGet(
            "Simulation.Update",
            out var metric);

        Assert.Equal(
            MetricType.Timing,
            metric.Type);

        Assert.Equal(
            2.5,
            metric.Value);
    }

    [Fact]
    public void Clear_RemovesAllMetrics()
    {
        var metrics = new MetricCollector();

        metrics.Increment("A");
        metrics.Set("B", 10);

        metrics.Clear();

        Assert.Empty(metrics.Metrics);
    }
}