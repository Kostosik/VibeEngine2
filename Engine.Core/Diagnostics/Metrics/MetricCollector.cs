namespace Engine.Core.Diagnostics.Metrics;

public sealed class MetricCollector
{
    private readonly Dictionary<string, Metric> _metrics =
        new(StringComparer.Ordinal);

    public IReadOnlyCollection<Metric> Metrics =>
        _metrics.Values;

    public int Count => _metrics.Count;

    public void Increment(
        string name,
        double value = 1)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        ValidateFinite(value);
        ArgumentOutOfRangeException.ThrowIfNegative(value);

        if (_metrics.TryGetValue(name, out var metric))
        {
            ValidateType(metric, MetricType.Counter);

            var result = metric.Value + value;

            if (!double.IsFinite(result))
            {
                throw new OverflowException(
                    $"Counter '{name}' overflow.");
            }

            _metrics[name] = metric with
            {
                Value = result
            };

            return;
        }

        _metrics.Add(
            name,
            new Metric(
                name,
                MetricType.Counter,
                value));
    }

    public void Set(
        string name,
        double value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        ValidateFinite(value);

        SetValue(
            name,
            MetricType.Gauge,
            value);
    }

    public void RecordTime(
        string name,
        TimeSpan duration)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        ArgumentOutOfRangeException.ThrowIfLessThan(
            duration,
            TimeSpan.Zero);

        SetValue(
            name,
            MetricType.Timing,
            duration.TotalMilliseconds);
    }

    public bool TryGet(
        string name,
        out Metric metric)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        return _metrics.TryGetValue(
            name,
            out metric);
    }

    public void Clear()
    {
        _metrics.Clear();
    }

    private void SetValue(
        string name,
        MetricType type,
        double value)
    {
        if (_metrics.TryGetValue(name, out var metric))
        {
            ValidateType(metric, type);

            _metrics[name] = metric with
            {
                Value = value
            };

            return;
        }

        _metrics.Add(
            name,
            new Metric(name, type, value));
    }

    private static void ValidateType(
        Metric metric,
        MetricType expectedType)
    {
        if (metric.Type != expectedType)
        {
            throw new InvalidOperationException(
                $"Metric '{metric.Name}' has type " +
                $"'{metric.Type}', expected '{expectedType}'.");
        }
    }

    private static void ValidateFinite(double value)
    {
        if (!double.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(
                nameof(value),
                value,
                "Metric value must be finite.");
        }
    }
}