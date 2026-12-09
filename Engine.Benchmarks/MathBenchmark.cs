
using System.Diagnostics;
using Engine.Core.Math;

namespace Engine.Benchmarks;

internal static class MathBenchmark
{
    private const int InputCount = 256;
    private const int OperationsPerSample = 25_000;
    private const int WarmupSamples = 2;
    private const int SampleCount = 7;

    public static void Run()
    {
        Console.WriteLine();
        Console.WriteLine("Math Performance Benchmark");
        Console.WriteLine($"Runtime: {Environment.Version}");
        Console.WriteLine($"Processors: {Environment.ProcessorCount}");
        Console.WriteLine($"Operations per sample: {OperationsPerSample:N0}");
        Console.WriteLine($"Warmup samples: {WarmupSamples}");
        Console.WriteLine($"Measured samples: {SampleCount}");
        Console.WriteLine();

        var matricesA = new Matrix4x4[InputCount];
        var matricesB = new Matrix4x4[InputCount];
        var points = new Vector3[InputCount];

        var fixedA = new Fixed32[InputCount];
        var fixedB = new Fixed32[InputCount];

        var vectorsA = new FixedVector2[InputCount];
        var vectorsB = new FixedVector2[InputCount];

        CreateInputs(
            matricesA,
            matricesB,
            points,
            fixedA,
            fixedB,
            vectorsA,
            vectorsB);

        Measure(
            "Matrix4x4 Multiply",
            index =>
            {
                var result =
                    matricesA[index] * matricesB[index];

                return result.M11 +
                       result.M22 +
                       result.M33 +
                       result.M44;
            });

        Measure(
            "Matrix4x4 TransformPoint",
            index =>
            {
                var result =
                    matricesA[index].TransformPoint(points[index]);

                return result.X + result.Y + result.Z;
            });

        Measure(
            "Matrix4x4 TryInvert",
            index =>
            {
                if (!matricesA[index].TryInvert(out var inverse))
                    return 0.0;

                return inverse.M11 +
                       inverse.M22 +
                       inverse.M33 +
                       inverse.M44;
            });

        Measure(
            "Fixed32 Multiply",
            index =>
                (fixedA[index] * fixedB[index]).ToFloat());

        Measure(
            "Fixed32 Divide",
            index =>
                (fixedA[index] / fixedB[index]).ToFloat());

        Measure(
            "FixedVector2 Length",
            index =>
                vectorsA[index].Length().ToFloat());

        Measure(
            "FixedVector2 Distance",
            index =>
                FixedVector2.Distance(
                    vectorsA[index],
                    vectorsB[index]).ToFloat());

        Console.WriteLine();
        Console.WriteLine("Math benchmark complete.");
    }

    private static void CreateInputs(
        Matrix4x4[] matricesA,
        Matrix4x4[] matricesB,
        Vector3[] points,
        Fixed32[] fixedA,
        Fixed32[] fixedB,
        FixedVector2[] vectorsA,
        FixedVector2[] vectorsB)
    {
        for (var i = 0; i < InputCount; i++)
        {
            var offset = i * 0.01f;

            matricesA[i] =
                Matrix4x4.CreateScale(
                    new Vector3(
                        1.0f + offset,
                        1.5f + offset,
                        0.75f + offset)) *
                Matrix4x4.CreateTranslation(
                    new Vector3(
                        offset,
                        -offset,
                        offset * 2.0f));

            matricesB[i] =
                Matrix4x4.CreateTranslation(
                    new Vector3(
                        2.0f + offset,
                        -1.0f + offset,
                        3.0f)) *
                Matrix4x4.CreateScale(
                    new Vector3(
                        1.25f,
                        0.8f + offset * 0.1f,
                        1.5f));

            points[i] = new Vector3(
                0.5f + offset,
                -1.0f + offset,
                2.0f - offset);

            fixedA[i] = Fixed32.FromFloat(
                2.0f + (i % 31) * 0.125f);

            fixedB[i] = Fixed32.FromFloat(
                0.75f + (i % 19) * 0.03125f);

            vectorsA[i] = new FixedVector2(
                Fixed32.FromFloat(1.0f + i * 0.03125f),
                Fixed32.FromFloat(0.75f + (i % 17) * 0.0625f));

            vectorsB[i] = vectorsA[i] + new FixedVector2(
                Fixed32.FromFloat(0.5f + (i % 7) * 0.125f),
                Fixed32.FromFloat(-0.25f - (i % 5) * 0.125f));
        }
    }

    private static void Measure(
        string name,
        Func<int, double> operation)
    {
        double checksum = 0.0;

        for (var sample = 0; sample < WarmupSamples; sample++)
        {
            checksum += ExecuteSample(operation);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        var times = new double[SampleCount];
        var allocations = new long[SampleCount];

        for (var sample = 0; sample < SampleCount; sample++)
        {
            var allocatedBefore =
                GC.GetAllocatedBytesForCurrentThread();

            var started = Stopwatch.GetTimestamp();

            checksum += ExecuteSample(operation);

            var elapsed =
                Stopwatch.GetElapsedTime(started);

            allocations[sample] =
                GC.GetAllocatedBytesForCurrentThread()
                - allocatedBefore;

            times[sample] =
                elapsed.TotalMilliseconds / OperationsPerSample;
        }

        GC.KeepAlive(checksum);

        Array.Sort(times);
        Array.Sort(allocations);

        var medianTime = times[SampleCount / 2];
        var medianAllocation = allocations[SampleCount / 2];

        Console.WriteLine(
            $"{name,-30} " +
            $"median={medianTime * 1_000_000.0,9:F1} ns/op, " +
            $"alloc={medianAllocation / (double)OperationsPerSample,7:F2} B/op");
    }

    private static double ExecuteSample(
        Func<int, double> operation)
    {
        double checksum = 0.0;

        for (var i = 0; i < OperationsPerSample; i++)
        {
            var index = i & (InputCount - 1);
            checksum += operation(index);
        }

        return checksum;
    }
}
