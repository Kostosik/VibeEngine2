using System.Diagnostics;
using Engine.Navigation;
using Engine.Navigation.Chunks;
using Engine.Navigation.Maps;
using Engine.Navigation.Pathfinding;
using Engine.Navigation.Pathfinding.Algorithms;

namespace Engine.Benchmarks;

internal static class NavigationBenchmark
{
    private const int Samples = 9;

    public static void Run()
    {
        Console.WriteLine("Navigation Performance Benchmark");
        Console.WriteLine($"Runtime: {Environment.Version}");
        Console.WriteLine($"ProcessorCount: {Environment.ProcessorCount}");
        Console.WriteLine($"Samples: {Samples}");

        var small = new NavigationGrid(128, 128);
        var large = new NavigationGrid(512, 512);
        var weighted = new NavigationGrid(128, 128);
        for (var y = 0; y < 128; y++)
        for (var x = 0; x < 128; x++)
            weighted.SetTraversalCost(new NavigationCoordinate(x, y),
                0.25f + ((x * 17 + y * 31) % 13) * 0.25f);

        var chunked = new ChunkedNavigationMap(16, 16);
        for (var y = -4; y < 4; y++)
        for (var x = -4; x < 4; x++)
            chunked.AddChunk(new NavigationChunk(
                new NavigationChunkCoordinate(x, y), 16, 16));

        var detour = new NavigationGrid(128, 128);
        for (var y = 0; y < 127; y++)
            detour.SetTraversable(new NavigationCoordinate(64, y), false);

        var disconnected = new NavigationGrid(128, 128);
        for (var y = 0; y < 128; y++)
            disconnected.SetTraversable(new NavigationCoordinate(64, y), false);

        Measure("Grid 128 x 128", small, new(0, 0), new(127, 127), 5, true);
        Measure("Grid 512 x 512", large, new(0, 0), new(511, 511), 2, true);
        Measure("Weighted Grid 128 x 128", weighted, new(0, 0), new(127, 127), 5, true);
        Measure("Chunked Grid 128 x 128", chunked, new(-64, -64), new(63, 63), 5, true);
        Measure("Grid 128 x 128 detour", detour, new(0, 0), new(127, 0), 5, true);
        Measure("Unreachable Grid 128 x 128", disconnected, new(0, 0), new(127, 127), 5, false);
        Measure("100 sequential short queries", small, new(32, 32), new(52, 48), 100, true);
    }

    private static void Measure(string name, INavigationMap map,
        NavigationCoordinate start, NavigationCoordinate goal, int iterations, bool expectedSuccess)
    {
        var service = new NavigationQueryService(map, new AStarPathfinder());
        var query = new NavigationPathQuery(start, goal);
        var expectedStatus = expectedSuccess ? NavigationQueryStatus.Success : NavigationQueryStatus.NoPath;
        for (var i = 0; i < 3; i++)
        {
            var result = service.FindPath(query);
            if (result.Status != expectedStatus ||
                (expectedSuccess && (result.Path is null ||
                    result.Path.Coordinates[0] != start || result.Path.Coordinates[^1] != goal)))
                throw new InvalidOperationException($"Unexpected result: {name}");
        }

        var times = new double[Samples];
        var allocations = new long[Samples];
        var gen0 = GC.CollectionCount(0);
        var gen1 = GC.CollectionCount(1);
        var gen2 = GC.CollectionCount(2);

        for (var sample = 0; sample < Samples; sample++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            var began = Stopwatch.GetTimestamp();
            for (var i = 0; i < iterations; i++)
            {
                var result = service.FindPath(query);
                if (result.Status != expectedStatus)
                    throw new InvalidOperationException($"Unexpected result: {name}");
            }
            times[sample] = Stopwatch.GetElapsedTime(began).TotalMilliseconds / iterations;
            allocations[sample] = (GC.GetAllocatedBytesForCurrentThread() - before) / iterations;
        }

        Array.Sort(times);
        Array.Sort(allocations);
        Console.WriteLine(name);
        Console.WriteLine($"  Median time: {times[Samples / 2]:F3} ms/op");
        Console.WriteLine($"  Time range: {times[0]:F3} - {times[^1]:F3} ms/op");
        Console.WriteLine($"  Median alloc: {allocations[Samples / 2]:N0} bytes/op");
        Console.WriteLine($"  GC: Gen0={GC.CollectionCount(0) - gen0}, Gen1={GC.CollectionCount(1) - gen1}, Gen2={GC.CollectionCount(2) - gen2}");
    }
}
