using System.Diagnostics;
using System.Text;
using Engine.Core.Collections;
using Engine.Core.Commands;
using Engine.Core.Determinism;
using Engine.Core.Replays;
using Engine.Core.Time;

namespace Engine.Benchmarks;

internal static class CollectionsBenchmark
{
    private const int WarmupSamples = 3;
    private const int SampleCount = 7;

    private static ulong _checksum;

    public static void Run()
    {
        Console.WriteLine("Collections Performance Benchmark");
        Console.WriteLine($"Runtime: {Environment.Version}");
        Console.WriteLine($"Processors: {Environment.ProcessorCount}");
        Console.WriteLine();

        BenchmarkSparseSet();
        BenchmarkReplay();
        BenchmarkHashing();

        Console.WriteLine($"Checksum: {_checksum}");
        Console.WriteLine("Collections benchmark complete.");
    }

    private static void BenchmarkSparseSet()
    {
        const int count = 10_000;

        Console.WriteLine("SparseSet");

        Measure(
            "Build with growth",
            100,
            () =>
            {
                var set = new SparseSet();

                for (var i = 0; i < count; i++)
                    set.Add(i);

                _checksum += (ulong)set.Count;
            });

        Measure(
            "Build with reserved capacity",
            100,
            () =>
            {
                var set = new SparseSet(count);

                for (var i = 0; i < count; i++)
                    set.Add(i);

                _checksum += (ulong)set.Count;
            });

        var reused = new SparseSet(count);

        Measure(
            "Clear and refill",
            100,
            () =>
            {
                reused.Clear();

                for (var i = 0; i < count; i++)
                    reused.Add(i);

                _checksum += (ulong)reused.Count;
            });

        Measure(
            "Contains",
            100_000,
            () =>
            {
                var value = (int)(_checksum % count);

                if (reused.Contains(value))
                    _checksum++;
            });

        Measure(
            "Remove and add",
            100_000,
            () =>
            {
                var value = (int)(_checksum % count);

                reused.Remove(value);
                reused.Add(value);

                _checksum++;
            });

        Console.WriteLine();
    }

    private static void BenchmarkReplay()
    {
        Console.WriteLine("Replay");

        foreach (var count in new[] { 100, 1_000, 10_000 })
        {
            var replay = new Replay();
            var command = new BenchmarkCommand();

            for (var i = 0; i < count; i++)
            {
                replay.GetOrCreateFrame(new Tick((ulong)i))
                    .Add(command);
            }

            var player = new ReplayPlayer(replay);
            var queue = new CommandQueue();

            // Прогреваем внутреннюю ёмкость очереди.
            queue.Enqueue(command);
            queue.Clear();

            var index = 0;

            Measure(
                $"Linear lookup ({count} frames)",
                10_000,
                () =>
                {
                    var tick = new Tick((ulong)index);

                    EnqueueLinear(replay, tick, queue);

                    _checksum += (ulong)queue.Count;

                    queue.Clear();
                    index = (index + 1) % count;
                });

            index = 0;

            Measure(
                $"Indexed lookup ({count} frames)",
                10_000,
                () =>
                {
                    var tick = new Tick((ulong)index);

                    player.EnqueueCommands(tick, queue);

                    _checksum += (ulong)queue.Count;

                    queue.Clear();
                    index = (index + 1) % count;
                });
        }

        Console.WriteLine();
    }

    private static void EnqueueLinear(
        Replay replay,
        Tick tick,
        CommandQueue queue)
    {
        foreach (var frame in replay.Frames)
        {
            if (frame.Tick != tick)
                continue;

            foreach (var command in frame.Commands)
                queue.Enqueue(command);

            return;
        }
    }

    private static void BenchmarkHashing()
    {
        Console.WriteLine("DeterministicStateHasher");

        var inputs = new[]
        {
            new string('a', 16),
            new string('a', 128),
            new string('Я', 128),
            new string('a', 257),
            new string('a', 4096)
        };

        foreach (var value in inputs)
        {
            var byteCount = Encoding.UTF8.GetByteCount(value);

            Measure(
                $"Legacy AddString ({byteCount} bytes)",
                10_000,
                () =>
                {
                    var hasher =
                        DeterministicStateHasher.Create();

                    var bytes = Encoding.UTF8.GetBytes(value);

                    hasher.AddUInt32((uint)bytes.Length);
                    hasher.AddBytes(bytes);

                    _checksum ^= hasher.GetHash().Value;
                });

            Measure(
                $"Optimized AddString ({byteCount} bytes)",
                10_000,
                () =>
                {
                    var hasher =
                        DeterministicStateHasher.Create();

                    hasher.AddString(value);

                    _checksum ^= hasher.GetHash().Value;
                });
        }

        Console.WriteLine();
    }

    private static void Measure(
        string name,
        int iterations,
        Action operation)
    {
        var times = new double[SampleCount];
        var allocations = new double[SampleCount];

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        for (var sample = 0; sample < WarmupSamples; sample++)
        {
            for (var i = 0; i < iterations; i++)
                operation();
        }

        for (var sample = 0; sample < SampleCount; sample++)
        {
            var allocatedBefore =
                GC.GetAllocatedBytesForCurrentThread();

            var started = Stopwatch.GetTimestamp();

            for (var i = 0; i < iterations; i++)
                operation();

            var elapsed = Stopwatch.GetElapsedTime(started);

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
            $"{name,-42} " +
            $"median={times[SampleCount / 2],12:F1} ns/op, " +
            $"alloc={allocations[SampleCount / 2],12:F2} B/op");
    }

    private sealed class BenchmarkCommand : ICommand
    {
    }
}