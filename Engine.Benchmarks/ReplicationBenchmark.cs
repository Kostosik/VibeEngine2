using System.Diagnostics;
using Engine.Core.Time;
using Engine.ECS;
using Engine.Networking.Replication;
using Engine.Serialization.Binary;
using Engine.Networking.Connections;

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

        BenchmarkPublication(100, 1);
        BenchmarkPublication(1_000, 1);
        BenchmarkPublication(1_000, 10);
        BenchmarkPublication(1_000, 100);

        BenchmarkClientSnapshot(100);
        BenchmarkClientSnapshot(1_000);
        BenchmarkClientSnapshot(10_000);

        BenchmarkClientUpdate(100);
        BenchmarkClientUpdate(1_000);
        BenchmarkClientUpdate(10_000);
    }

    private static void PopulateWorld(
    World world,
    NetworkEntityMap map,
    int entityCount)
    {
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
    }

    private static void BenchmarkCapture(
        int entityCount)
    {
        using var world = new World();

        var map = new NetworkEntityMap(world);

        var registry = CreateRegistry();

        var stateService =
            new ReplicationStateService(registry);

        PopulateWorld(world, map, entityCount);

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

    private static void InitializePeers(
    ServerReplicationService replication,
    int peerCount)
    {
        var serializer =
            new ReplicationEnvelopeSerializer();

        var confirmations =
            new List<(
                ConnectionId Connection,
                byte[] Payload)>();

        var readyCount = 0;

        for (var i = 0; i < peerCount; i++)
        {
            var connection =
                new ConnectionId((ulong)i + 1);

            if (!replication.TryAddPeer(connection, 1))
            {
                throw new InvalidOperationException(
                    "Cannot register benchmark peer.");
            }
        }

        bool SendSnapshot(
            ConnectionId connection,
            ReadOnlyMemory<byte> payload)
        {
            var envelope =
                serializer.Deserialize(payload.Span);

            if (envelope.Operation ==
                ReplicationStreamOperation.SnapshotEnd)
            {
                var confirmation =
                    new ReplicationEnvelope(
                        envelope.Epoch,
                        envelope.Sequence,
                        envelope.ServerTick,
                        ReplicationStreamOperation.SnapshotApplied);

                confirmations.Add(
                    (
                        connection,
                        serializer.Serialize(confirmation)
                    ));
            }

            return true;
        }

        ReplicationPacketSender sender = SendSnapshot;

        while (readyCount < peerCount)
        {
            var sent = replication.Update(sender);

            foreach (var confirmation in confirmations)
            {
                if (!replication.TryAcceptSnapshotConfirmation(
                        confirmation.Connection,
                        1,
                        confirmation.Payload))
                {
                    throw new InvalidOperationException(
                        "Snapshot confirmation rejected.");
                }

                readyCount++;
            }

            confirmations.Clear();

            if (sent == 0 && readyCount < peerCount)
            {
                throw new InvalidOperationException(
                    "Initial synchronization stalled.");
            }
        }

        for (var i = 0; i < peerCount; i++)
        {
            var connection =
                new ConnectionId((ulong)i + 1);

            if (!replication.TryGetPeerState(
                    connection,
                    out var state) ||
                state != ServerReplicationPeerState.Ready)
            {
                throw new InvalidOperationException(
                    "Benchmark peer is not ready.");
            }
        }
    }

    private static void BenchmarkPublication(
    int entityCount,
    int peerCount)
    {
        using var world = new World();

        var map = new NetworkEntityMap(world);

        var registry = CreateRegistry();

        var stateService =
            new ReplicationStateService(registry);

        PopulateWorld(world, map, entityCount);

        using var replication =
            new ServerReplicationService(
                world,
                map,
                stateService,
                SerializationContext.Default);

        ulong tick = 1;

        replication.CaptureCompletedState(
            new Tick(tick));

        InitializePeers(replication, peerCount);

        var expectedPackets =
            checked(entityCount * peerCount);

        var sentPackets = 0;

        long sentBytes = 0;

        var updateCount = 0;

        ReplicationPacketSender sender =
            (_, payload) =>
            {
                sentPackets++;

                sentBytes += payload.Length;

                return true;
            };

        void Prepare()
        {
            replication.CaptureCompletedState(
                new Tick(++tick));

            sentPackets = 0;

            sentBytes = 0;

            updateCount = 0;
        }

        void Publish()
        {
            do
            {
                var sent = replication.Update(sender);

                updateCount++;

                if (sent == 0)
                {
                    throw new InvalidOperationException(
                        "Replication publication stalled.");
                }
            }
            while (replication.HasActivePublication);

            if (sentPackets != expectedPackets)
            {
                throw new InvalidOperationException(
                    $"Expected {expectedPackets} packets, " +
                    $"but sent {sentPackets}.");
            }

            if (replication.HasPendingFrame)
            {
                throw new InvalidOperationException(
                    "Publication did not complete.");
            }
        }

        Measure(
            $"Publish state: {entityCount:N0} entities, " +
            $"{peerCount:N0} peers",
            Publish,
            Prepare);

        Console.WriteLine(
            $"  Packets/publication: {sentPackets:N0}");

        Console.WriteLine(
            $"  Payload bytes/publication: {sentBytes:N0}");

        Console.WriteLine(
            $"  Updates/publication: {updateCount:N0}");

        Console.WriteLine(
            $"  Average packet size: " +
            $"{sentBytes / (double)sentPackets:F1} bytes");

        Console.WriteLine();
    }

    private static byte[][] CreateClientPackets(
    int entityCount,
    bool snapshot,
    ulong firstSequence,
    ulong tick,
    int positionOffset)
    {
        using var world = new World();

        var map = new NetworkEntityMap(world);

        var stateService =
            new ReplicationStateService(
                CreateRegistry());

        var serializer =
            new ReplicationEnvelopeSerializer();

        PopulateWorld(world, map, entityCount);

        var packets = new byte[
            entityCount + (snapshot ? 2 : 0)][];

        var packetIndex = 0;

        var sequence = firstSequence;

        if (snapshot)
        {
            packets[packetIndex++] =
                serializer.Serialize(
                    new ReplicationEnvelope(
                        1,
                        sequence++,
                        new Tick(tick),
                        ReplicationStreamOperation.SnapshotBegin,
                        SnapshotEntityCount: entityCount));
        }

        for (var i = 0; i < entityCount; i++)
        {
            var networkId =
                new NetworkEntityId((ulong)i + 1);

            if (!map.TryGetEntity(
                    networkId,
                    out var entity))
            {
                throw new InvalidOperationException(
                    "Benchmark entity is not mapped.");
            }

            world.Get<PositionComponent>(entity) =
                new PositionComponent(
                    i + positionOffset,
                    i * 2 + positionOffset);

            var state = stateService.Capture(
                world,
                map,
                entity,
                SerializationContext.Default);

            packets[packetIndex++] =
                serializer.Serialize(
                    new ReplicationEnvelope(
                        1,
                        sequence++,
                        new Tick(tick),
                        snapshot
                            ? ReplicationStreamOperation.Spawn
                            : ReplicationStreamOperation.Update,
                        state));
        }

        if (snapshot)
        {
            packets[packetIndex] =
                serializer.Serialize(
                    new ReplicationEnvelope(
                        1,
                        sequence,
                        new Tick(tick),
                        ReplicationStreamOperation.SnapshotEnd,
                        SnapshotEntityCount: entityCount));
        }

        return packets;
    }

    private static ClientReplicationService CreateClient(
    World world,
    NetworkEntityMap map,
    int entityCount)
    {
        var stateService =
            new ReplicationStateService(
                CreateRegistry());

        var entityService =
            new ReplicationEntityService(
                stateService);

        return new ClientReplicationService(
            world,
            map,
            entityService,
            SerializationContext.Default,
            new ClientReplicationOptions
            {
                MaxPendingPackets =
                    Math.Max(4096, entityCount + 2)
            });
    }

    private static void EnqueueClientPackets(
        ClientReplicationService client,
        byte[][] packets)
    {
        foreach (var packet in packets)
        {
            if (!client.EnqueuePacket(packet))
            {
                throw new InvalidOperationException(
                    "Benchmark packet rejected.",
                    client.Fault);
            }
        }
    }

    private static int ApplyClientPackets(
        ClientReplicationService client,
        int expectedPackets)
    {
        var processed = 0;

        var updates = 0;

        while (client.PendingPackets > 0)
        {
            var count = client.Update();

            updates++;

            if (count == 0 ||
                client.State == ClientReplicationState.Faulted)
            {
                throw new InvalidOperationException(
                    "Client replication stalled or faulted.",
                    client.Fault);
            }

            processed += count;
        }

        if (processed != expectedPackets ||
            client.State == ClientReplicationState.Faulted)
        {
            throw new InvalidOperationException(
                "Unexpected client replication result.",
                client.Fault);
        }

        return updates;
    }

    private static void BenchmarkClientSnapshot(
    int entityCount)
    {
        var packets = CreateClientPackets(
            entityCount,
            snapshot: true,
            firstSequence: 1,
            tick: 1,
            positionOffset: 0);

        using var world = new World();

        var map = new NetworkEntityMap(world);

        using var client = CreateClient(
            world,
            map,
            entityCount);

        var updateCount = 0;

        void Prepare()
        {
            client.Disconnect();

            client.Begin();

            EnqueueClientPackets(client, packets);

            updateCount = 0;
        }

        void Apply()
        {
            updateCount = ApplyClientPackets(
                client,
                packets.Length);

            if (!client.IsReady ||
                client.ReplicaCount != entityCount ||
                client.LastSequence != (ulong)packets.Length ||
                !client.HasPendingSnapshotConfirmation)
            {
                throw new InvalidOperationException(
                    "Client snapshot did not complete.");
            }
        }

        Measure(
            $"Client initial snapshot: " +
            $"{entityCount:N0} entities",
            Apply,
            Prepare);

        Console.WriteLine(
            $"  Packets/snapshot: {packets.Length:N0}");

        Console.WriteLine(
            $"  Updates/snapshot: {updateCount:N0}");

        Console.WriteLine(
            $"  Replicas: {client.ReplicaCount:N0}");

        Console.WriteLine();
    }

    private static void BenchmarkClientUpdate(
    int entityCount)
    {
        var snapshotPackets = CreateClientPackets(
            entityCount,
            snapshot: true,
            firstSequence: 1,
            tick: 1,
            positionOffset: 0);

        var updatePackets = CreateClientPackets(
            entityCount,
            snapshot: false,
            firstSequence: 1,
            tick: 1,
            positionOffset: 100);

        using var world = new World();

        var map = new NetworkEntityMap(world);

        using var client = CreateClient(
            world,
            map,
            entityCount);

        client.Begin();

        EnqueueClientPackets(
            client,
            snapshotPackets);

        ApplyClientPackets(
            client,
            snapshotPackets.Length);

        if (!client.IsReady ||
            client.ReplicaCount != entityCount)
        {
            throw new InvalidOperationException(
                "Client initialization failed.");
        }

        if (!client.TrySendSnapshotConfirmation(
                static _ => true))
        {
            throw new InvalidOperationException(
                "Snapshot confirmation failed.");
        }

        var sequence = client.LastSequence;

        var tick = client.LastServerTick.Value;

        var updateCount = 0;

        void Prepare()
        {
            tick++;

            foreach (var packet in updatePackets)
            {
                System.Buffers.Binary.BinaryPrimitives
                    .WriteUInt64LittleEndian(
                        packet.AsSpan(10, sizeof(ulong)),
                        ++sequence);

                System.Buffers.Binary.BinaryPrimitives
                    .WriteUInt64LittleEndian(
                        packet.AsSpan(18, sizeof(ulong)),
                        tick);

                if (!client.EnqueuePacket(packet))
                {
                    throw new InvalidOperationException(
                        "Benchmark update packet rejected.",
                        client.Fault);
                }
            }

            updateCount = 0;
        }

        void Apply()
        {
            updateCount = ApplyClientPackets(
                client,
                entityCount);

            if (!client.IsReady ||
                client.ReplicaCount != entityCount ||
                client.LastSequence != sequence ||
                client.LastServerTick.Value != tick)
            {
                throw new InvalidOperationException(
                    "Unexpected client update result.");
            }
        }

        Measure(
            $"Client live update: " +
            $"{entityCount:N0} entities",
            Apply,
            Prepare);

        Console.WriteLine(
            $"  Packets/publication: {entityCount:N0}");

        Console.WriteLine(
            $"  Updates/publication: {updateCount:N0}");

        Console.WriteLine(
            $"  Replicas: {client.ReplicaCount:N0}");

        Console.WriteLine();
    }

    private static void Measure(
    string name,
    Action action,
    Action? prepare = null)
    {
        for (var i = 0; i < WarmupIterations; i++)
        {
            prepare?.Invoke();

            action();
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        var times = new double[SampleCount];

        var allocations = new double[SampleCount];

        var gen0 = 0;
        var gen1 = 0;
        var gen2 = 0;

        for (var sample = 0;
             sample < SampleCount;
             sample++)
        {
            double elapsedMilliseconds = 0;

            long allocatedBytes = 0;

            for (var i = 0;
                 i < IterationsPerSample;
                 i++)
            {
                prepare?.Invoke();

                var gen0Before = GC.CollectionCount(0);
                var gen1Before = GC.CollectionCount(1);
                var gen2Before = GC.CollectionCount(2);

                var allocatedBefore =
                    GC.GetAllocatedBytesForCurrentThread();

                var startedAt =
                    Stopwatch.GetTimestamp();

                action();

                var elapsed =
                    Stopwatch.GetElapsedTime(startedAt);

                var allocatedAfter =
                    GC.GetAllocatedBytesForCurrentThread();

                elapsedMilliseconds +=
                    elapsed.TotalMilliseconds;

                allocatedBytes +=
                    allocatedAfter - allocatedBefore;

                gen0 += GC.CollectionCount(0) - gen0Before;
                gen1 += GC.CollectionCount(1) - gen1Before;
                gen2 += GC.CollectionCount(2) - gen2Before;
            }

            times[sample] =
                elapsedMilliseconds /
                IterationsPerSample;

            allocations[sample] =
                allocatedBytes /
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
            $"  GC: Gen0={gen0}, Gen1={gen1}, Gen2={gen2}");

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