using System.Diagnostics;
using Engine.Input;

namespace Engine.Benchmarks;

internal static class InputBenchmark
{
    private const int WarmupIterations = 10_000;
    private const int Iterations = 100_000;
    private const int SampleCount = 7;

    public static void Run()
    {
        Console.WriteLine("Input Performance Benchmark");
        Console.WriteLine($"Runtime: {Environment.Version}");
        Console.WriteLine($"Processors: {Environment.ProcessorCount}");
        Console.WriteLine();

        BenchmarkActions(32);
        BenchmarkActions(128);
    }

    private static void BenchmarkActions(int actionCount)
    {
        var backend = new BenchmarkInputBackend();
        var map = new InputActionMap();

        for (var i = 0; i < actionCount; i++)
        {
            var action = new InputAction($"Action{i}");

            var keyboard =
                new InputBinding($"Keyboard.Key{i}");

            var gamepad =
                new InputBinding($"Gamepad.Button{i}");

            map.Bind(action, keyboard);
            map.Bind(action, gamepad);

            backend.Set(
                keyboard,
                i % 4 == 0 ? 1.0f : 0.0f);

            backend.Set(gamepad, 0.0f);
        }

        var input = new ActionInput(backend, map);

        Console.WriteLine(
            $"Actions: {actionCount}, " +
            $"Bindings: {actionCount * 2}");

        Measure(
            "Without consumption",
            () => input.UpdateActions());

        Measure(
            "Keyboard consumed",
            () => input.UpdateActions(
                InputDeviceCategory.Keyboard));

        Measure(
            "Held bindings suppressed",
            () => input.UpdateActions());

        Console.WriteLine();
    }

    private static void Measure(
        string name,
        Action operation)
    {
        var times = new double[SampleCount];
        var allocations = new double[SampleCount];

        for (var i = 0; i < WarmupIterations; i++)
        {
            operation();
        }

        for (var sample = 0;
             sample < SampleCount;
             sample++)
        {
            var allocatedBefore =
                GC.GetAllocatedBytesForCurrentThread();

            var started = Stopwatch.GetTimestamp();

            for (var i = 0; i < Iterations; i++)
            {
                operation();
            }

            var elapsed =
                Stopwatch.GetElapsedTime(started);

            var allocatedAfter =
                GC.GetAllocatedBytesForCurrentThread();

            times[sample] =
                elapsed.TotalMilliseconds *
                1_000_000.0 / Iterations;

            allocations[sample] =
                (allocatedAfter - allocatedBefore) /
                (double)Iterations;
        }

        Array.Sort(times);
        Array.Sort(allocations);

        Console.WriteLine(
            $"{name,-30} " +
            $"median={times[SampleCount / 2],12:F1} ns/frame, " +
            $"alloc={allocations[SampleCount / 2],8:F2} B/frame");
    }

    private sealed class BenchmarkInputBackend :
        IInputBackend
    {
        private readonly Dictionary<InputBinding, float>
            _values = new();

        public void Update()
        {
        }

        public float GetValue(InputBinding binding)
        {
            return _values.TryGetValue(
                binding,
                out var value)
                ? value
                : 0.0f;
        }

        public void Set(
            InputBinding binding,
            float value)
        {
            _values[binding] = value;
        }
    }
}