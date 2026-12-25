using System.Diagnostics;
using Engine.Core.Time;
using Engine.ECS;
using Engine.Networking.Replication;
using Engine.Serialization.Binary;

namespace Engine.Benchmarks;

internal static class ReplicationBenchmark
{
    private const int WarmupIterations = 10;

    private const int SampleCount = 9;

    private const int IterationsPerSample = 20;

    public static void Run()
    {
        Console.WriteLine(
            "Replication Performance Benchmark");

        Console.WriteLine(
            $"Runtime: {Environment.Version}");

        Console.WriteLine(
            $"ProcessorCount: {Environment.ProcessorCount}");

        Console.WriteLine(
            $"Samples: {SampleCount}");

        Console.WriteLine();

        BenchmarkCapture(100);
        BenchmarkCapture(1_000);
        BenchmarkCapture(10_000);
    }

    private static void BenchmarkCapture(
        int entityCount)
    {
        using var world = new World();

        var map = new NetworkEntityMap(world);

        var registry = CreateRegistry();

        var stateService =
            new ReplicationStateService(registry);

        for (var i = 0; i < entityCount; i++)
        {
            var entity = world.CreateEntity();

            var networkId =
                new NetworkEntityId((ulong)i + 1);

            world.Add(
                entity,
                new NetworkIdentity(networkId));

            world.Add(
                entity,
                new PositionComponent(i, i * 2));

            world.Add(
                entity,
                new VelocityComponent(1, 2));

            world.Add(
                entity,
                new HealthComponent(100, 100));

            map.Register(entity, networkId);
        }

        using var replication =
            new ServerReplicationService(
                world,
                map,
                stateService,
                SerializationContext.Default);

        ulong tick = 0;

        Measure(
            $"Capture completed state: {entityCount:N0} entities",
            () =>
            {
                replication.CaptureCompletedState(
                    new Tick(++tick));
            });

        if (replication.LastCapturedTick.Value != tick)
        {
            throw new InvalidOperationException(
                "Unexpected captured tick.");
        }
    }

    private static void Measure(
        string name,
        Action action)
    {
        for (var i = 0; i < WarmupIterations; i++)
        {
            action();
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        var times = new double[SampleCount];

        var allocations = new double[SampleCount];

        var gen0Before = GC.CollectionCount(0);
        var gen1Before = GC.CollectionCount(1);
        var gen2Before = GC.CollectionCount(2);

        for (var sample = 0;
             sample < SampleCount;
             sample++)
        {
            var allocatedBefore =
                GC.GetAllocatedBytesForCurrentThread();

            var startedAt =
                Stopwatch.GetTimestamp();

            for (var i = 0;
                 i < IterationsPerSample;
                 i++)
            {
                action();
            }

            var elapsed =
                Stopwatch.GetElapsedTime(startedAt);

            var allocatedAfter =
                GC.GetAllocatedBytesForCurrentThread();

            times[sample] =
                elapsed.TotalMilliseconds /
                IterationsPerSample;

            allocations[sample] =
                (allocatedAfter - allocatedBefore) /
                (double)IterationsPerSample;
        }

        Array.Sort(times);
        Array.Sort(allocations);

        Console.WriteLine(name);

        Console.WriteLine(
            $"  Median time: " +
            $"{times[SampleCount / 2]:F3} ms/op");

        Console.WriteLine(
            $"  Time range: " +
            $"{times[0]:F3} - {times[^1]:F3} ms/op");

        Console.WriteLine(
            $"  Median alloc: " +
            $"{allocations[SampleCount / 2]:N0} bytes/op");

        Console.WriteLine(
            $"  GC: " +
            $"Gen0={GC.CollectionCount(0) - gen0Before}, " +
            $"Gen1={GC.CollectionCount(1) - gen1Before}, " +
            $"Gen2={GC.CollectionCount(2) - gen2Before}");

        Console.WriteLine();
    }

    private static ReplicatedComponentRegistry CreateRegistry()
    {
        var registry =
            new ReplicatedComponentRegistry();

        registry.Register(
            "position",
            new PositionSerializer());

        registry.Register(
            "velocity",
            new VelocitySerializer());

        registry.Register(
            "health",
            new HealthSerializer());

        return registry;
    }

    private readonly record struct PositionComponent(
        int X,
        int Y);

    private readonly record struct VelocityComponent(
        int X,
        int Y);

    private readonly record struct HealthComponent(
        int Current,
        int Maximum);

    private sealed class PositionSerializer :
        IBinarySerializer<PositionComponent>
    {
        public void Serialize(
            ref SerializationWriter writer,
            PositionComponent value)
        {
            writer.WriteInt32(value.X);
            writer.WriteInt32(value.Y);
        }

        public PositionComponent Deserialize(
            ref SerializationReader reader)
        {
            return new PositionComponent(
                reader.ReadInt32(),
                reader.ReadInt32());
        }
    }

    private sealed class VelocitySerializer :
        IBinarySerializer<VelocityComponent>
    {
        public void Serialize(
            ref SerializationWriter writer,
            VelocityComponent value)
        {
            writer.WriteInt32(value.X);
            writer.WriteInt32(value.Y);
        }

        public VelocityComponent Deserialize(
            ref SerializationReader reader)
        {
            return new VelocityComponent(
                reader.ReadInt32(),
                reader.ReadInt32());
        }
    }

    private sealed class HealthSerializer :
        IBinarySerializer<HealthComponent>
    {
        public void Serialize(
            ref SerializationWriter writer,
            HealthComponent value)
        {
            writer.WriteInt32(value.Current);
            writer.WriteInt32(value.Maximum);
        }

        public HealthComponent Deserialize(
            ref SerializationReader reader)
        {
            return new HealthComponent(
                reader.ReadInt32(),
                reader.ReadInt32());
        }
    }
}