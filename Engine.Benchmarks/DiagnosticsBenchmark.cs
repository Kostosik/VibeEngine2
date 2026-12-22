using System.Diagnostics;
using Engine.Core.Diagnostics;
using Engine.Core.Diagnostics.Metrics;
using Engine.Core.Logging;

namespace Engine.Benchmarks;

internal static class DiagnosticsBenchmark
{
    private const int WarmupSamples = 3;
    private const int SampleCount = 7;
    private const int Iterations = 100_000;

    private static long _checksum;

    public static void Run()
    {
        _checksum = 0;

        Console.WriteLine("Diagnostics Performance Benchmark");
        Console.WriteLine($"Runtime: {Environment.Version}");
        Console.WriteLine($"Processors: {Environment.ProcessorCount}");
        Console.WriteLine();

        BenchmarkReporter();
        BenchmarkCollector();
        BenchmarkLogger();
        BenchmarkMetrics();
        BenchmarkTimer();

        Console.WriteLine($"Checksum: {_checksum}");
        Console.WriteLine("Diagnostics benchmark complete.");
    }

    private static void BenchmarkReporter()
    {
        Console.WriteLine("DiagnosticReporter");

        var disabled = new DiagnosticReporter(
            NullDiagnosticSink.Instance,
            "BENCH");

        Measure(
            "Disabled reporter",
            () => disabled.Debug("001", "Message"));

        Measure(
            "Disabled reporter with guard",
            () =>
            {
                if (disabled.IsEnabled(DiagnosticLevel.Debug))
                {
                    disabled.Debug(
                        "001",
                        $"Message {_checksum}");
                }
            });

        var disabledComposite = new DiagnosticReporter(
            new CompositeDiagnosticSink(
                NullDiagnosticSink.Instance,
                NullDiagnosticSink.Instance),
            "BENCH");

        Measure(
            "Disabled composite reporter",
            () => disabledComposite.Debug("001", "Message"));

        var enabled = new DiagnosticReporter(
            new CountingSink(),
            "BENCH");

        Measure(
            "Enabled reporter",
            () => enabled.Debug("001", "Message"));

        Console.WriteLine();
    }

    private static void BenchmarkCollector()
    {
        Console.WriteLine("DiagnosticCollector");

        const int capacity = 4096;

        var collector = new DiagnosticCollector(capacity);

        var diagnostic = new Diagnostic(
            DiagnosticLevel.Info,
            "BENCH.001",
            "Message");

        for (var i = 0; i < capacity; i++)
        {
            collector.Report(diagnostic);
        }

        Measure(
            "Bounded collector overwrite",
            () => collector.Report(diagnostic));

        var view = collector.Diagnostics;
        var index = 0;

        Measure(
            "Collector indexed read",
            () =>
            {
                _checksum += view[index].Code.Length;

                index++;

                if (index == view.Count)
                    index = 0;
            });

        Measure(
            "Collector indexed traversal (4096)",
            () =>
            {
                long sum = 0;

                for (var i = 0; i < view.Count; i++)
                {
                    sum += view[i].Code.Length;
                }

                _checksum += sum;
            },
            iterations: 1000);

        Measure(
            "Collector foreach traversal (4096)",
            () =>
            {
                long sum = 0;

                foreach (var item in view)
                {
                    sum += item.Code.Length;
                }

                _checksum += sum;
            },
            iterations: 1000);

        Console.WriteLine();
    }

    private static void BenchmarkLogger()
    {
        Console.WriteLine("DiagnosticLogger");

        var diagnostic = new Diagnostic(
            DiagnosticLevel.Info,
            "BENCH.001",
            "Message");

        var disabled = new DiagnosticLogger(
            NullLogger.Instance);

        Measure(
            "Disabled diagnostic logger",
            () => disabled.Report(diagnostic));

        var enabled = new DiagnosticLogger(
            new CountingLogger());

        Measure(
            "Enabled diagnostic logger",
            () => enabled.Report(diagnostic));

        Console.WriteLine();
    }

    private static void BenchmarkMetrics()
    {
        Console.WriteLine("MetricCollector");

        var metrics = new MetricCollector();

        metrics.Increment("Counter");
        metrics.Set("Gauge", 0);

        metrics.RecordTime(
            "Timing",
            TimeSpan.Zero);

        var duration = TimeSpan.FromMilliseconds(2.5);

        Measure(
            "Counter increment",
            () => metrics.Increment("Counter"));

        Measure(
            "Gauge update",
            () => metrics.Set("Gauge", 42));

        Measure(
            "Timing update",
            () => metrics.RecordTime("Timing", duration));

        Measure(
            "Metric lookup",
            () =>
            {
                if (metrics.TryGet("Gauge", out var metric))
                {
                    _checksum += (long)metric.Value;
                }
            });

        Console.WriteLine();
    }

    private static void BenchmarkTimer()
    {
        Console.WriteLine("PerformanceTimer");

        Measure(
            "Stopwatch StartNew + Elapsed",
            () =>
            {
                var timer = Stopwatch.StartNew();

                _checksum += timer.Elapsed.Ticks;
            });

        Measure(
            "PerformanceTimer Start + Elapsed",
            () =>
            {
                var timer = PerformanceTimer.Start();

                _checksum += timer.Elapsed.Ticks;
            });

        var metrics = new MetricCollector();

        metrics.RecordTime(
            "Timing",
            TimeSpan.Zero);

        Measure(
            "PerformanceTimer + RecordTime",
            () =>
            {
                var timer = PerformanceTimer.Start();

                metrics.RecordTime(
                    "Timing",
                    timer.Elapsed);
            });

        Console.WriteLine();
    }

    private static void Measure(
        string name,
        Action operation,
        int iterations = Iterations)
    {
        var times = new double[SampleCount];
        var allocations = new double[SampleCount];

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        for (var sample = 0;
             sample < WarmupSamples;
             sample++)
        {
            for (var i = 0; i < iterations; i++)
            {
                operation();
            }
        }

        for (var sample = 0;
             sample < SampleCount;
             sample++)
        {
            var allocatedBefore =
                GC.GetAllocatedBytesForCurrentThread();

            var started = Stopwatch.GetTimestamp();

            for (var i = 0; i < iterations; i++)
            {
                operation();
            }

            var elapsed =
                Stopwatch.GetElapsedTime(started);

            var allocatedAfter =
                GC.GetAllocatedBytesForCurrentThread();

            times[sample] =
                elapsed.TotalMilliseconds * 1_000_000.0
                / iterations;

            allocations[sample] =
                (allocatedAfter - allocatedBefore)
                / (double)iterations;
        }

        Array.Sort(times);
        Array.Sort(allocations);

        Console.WriteLine(
            $"{name,-44} " +
            $"median={times[SampleCount / 2],12:F1} ns/op, " +
            $"alloc={allocations[SampleCount / 2],10:F2} B/op");
    }

    private sealed class CountingSink : IDiagnosticSink
    {
        public void Report(Diagnostic diagnostic)
        {
            _checksum += diagnostic.Code.Length;
        }
    }

    private sealed class CountingLogger : ILogger
    {
        public void Trace(string message) => Write(message);

        public void Debug(string message) => Write(message);

        public void Info(string message) => Write(message);

        public void Warning(string message) => Write(message);

        public void Error(string message) => Write(message);

        public void Critical(string message) => Write(message);

        private static void Write(string message)
        {
            _checksum += message.Length;
        }
    }
}