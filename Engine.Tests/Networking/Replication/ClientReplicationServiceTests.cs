using Engine.Core.Time;
using Engine.ECS;
using Engine.Networking.Replication;
using Engine.Serialization.Binary;

namespace Engine.Tests.Networking.Replication;

public sealed class ClientReplicationServiceTests
{
    [Fact]
    public void LiveSpawn_ExceedingReplicaLimit_FaultsAndRemovesReplicas()
    {
        using var fixture = new Fixture(
            new ClientReplicationOptions
            {
                MaxReplicaEntities = 1
            });

        var local = fixture.World.CreateEntity();

        fixture.StartSnapshotWithReplica();

        Assert.True(fixture.Service.IsReady);

        Assert.Equal(1, fixture.Service.ReplicaCount);

        Assert.True(
            fixture.Map.TryGetEntity(
                new NetworkEntityId(100),
                out var replica));

        fixture.Enqueue(
            4,
            ReplicationStreamOperation.Spawn,
            CreateState(200, 50),
            tick: 11);

        Assert.Equal(0, fixture.Service.Update());

        Assert.Equal(
            ClientReplicationState.Faulted,
            fixture.Service.State);

        Assert.IsType<InvalidDataException>(
            fixture.Service.Fault);

        Assert.Equal(0, fixture.Service.ReplicaCount);

        Assert.Equal(0, fixture.Service.PendingPackets);

        Assert.Equal(0, fixture.Map.Count);

        Assert.False(fixture.World.Exists(replica));

        Assert.False(
            fixture.Map.TryGetEntity(
                new NetworkEntityId(200),
                out _));

        Assert.True(fixture.World.Exists(local));
    }

    [Fact]
    public void Disconnect_ClearsPendingStreamState()
    {
        using var fixture = new Fixture();

        fixture.StartSnapshotWithReplica();

        var local = fixture.World.CreateEntity();

        fixture.Enqueue(
            4,
            ReplicationStreamOperation.Update,
            CreateState(100, 99),
            tick: 11);

        Assert.True(
            fixture.Service.HasPendingSnapshotConfirmation);

        Assert.Equal(1, fixture.Service.PendingPackets);

        fixture.Service.Disconnect();

        Assert.Equal(
            ClientReplicationState.Disconnected,
            fixture.Service.State);

        Assert.Equal(0, fixture.Service.ReplicaCount);

        Assert.Equal(0, fixture.Service.PendingPackets);

        Assert.Equal(0, fixture.Service.PendingBytes);

        Assert.Equal(0UL, fixture.Service.Epoch);

        Assert.Equal(0UL, fixture.Service.LastSequence);

        Assert.False(
            fixture.Service.HasPendingSnapshotConfirmation);

        Assert.True(fixture.World.Exists(local));

        fixture.Service.Begin();

        fixture.Enqueue(
            1,
            ReplicationStreamOperation.SnapshotBegin,
            epoch: 2);

        fixture.Enqueue(
            2,
            ReplicationStreamOperation.SnapshotEnd,
            epoch: 2);

        Assert.Equal(2, fixture.Service.Update());

        Assert.True(fixture.Service.IsReady);

        Assert.Equal(2UL, fixture.Service.Epoch);

        Assert.True(fixture.World.Exists(local));
    }

    [Fact]
    public void WorldRestore_InvalidatesStreamWithoutDestroyingRestoredEntities()
    {
        using var fixture = new Fixture();

        fixture.StartSnapshotWithReplica();

        Assert.True(
            fixture.Map.TryGetEntity(
                new NetworkEntityId(100),
                out var replica));

        var snapshot = fixture.World.CreateSnapshot();

        var previousVersion =
            fixture.World.StateRestoreVersion;

        fixture.Enqueue(
            4,
            ReplicationStreamOperation.Update,
            CreateState(100, 99),
            tick: 11);

        fixture.World.RestoreSnapshot(snapshot);

        Assert.True(
            fixture.World.StateRestoreVersion >
            previousVersion);

        fixture.Service.Update();

        Assert.Equal(
            ClientReplicationState.Faulted,
            fixture.Service.State);

        Assert.Equal(0, fixture.Service.ReplicaCount);

        Assert.Equal(0, fixture.Service.PendingPackets);

        Assert.False(
            fixture.Service.HasPendingSnapshotConfirmation);

        Assert.True(fixture.World.Exists(replica));

        Assert.Equal(
            42,
            fixture.World.GetReadOnly<TestComponent>(
                replica).Value);

        Assert.Equal(0, fixture.Map.Count);

        fixture.Service.Disconnect();

        Assert.Equal(
            ClientReplicationState.Disconnected,
            fixture.Service.State);

        Assert.True(fixture.World.Exists(replica));
    }

    [Fact]
    public void Begin_AfterDisconnectedWorldRestore_StartsNewStream()
    {
        using var fixture = new Fixture();

        var local = fixture.World.CreateEntity();

        var snapshot = fixture.World.CreateSnapshot();

        fixture.World.RestoreSnapshot(snapshot);

        fixture.StartEmptySnapshot();

        Assert.True(fixture.Service.IsReady);

        Assert.True(fixture.World.Exists(local));

        Assert.Equal(0, fixture.Service.ReplicaCount);
    }

    [Fact]
    public void Snapshot_AppliesOnlyDuringUpdate()
    {
        using var fixture = new Fixture();

        fixture.Service.Begin();

        fixture.Enqueue(
            1,
            ReplicationStreamOperation.SnapshotBegin,
            count: 1);

        fixture.Enqueue(
            2,
            ReplicationStreamOperation.Spawn,
            CreateState(100, 42));

        Assert.Equal(
            ClientReplicationState.AwaitingSnapshot,
            fixture.Service.State);

        Assert.Equal(0, fixture.Map.Count);

        Assert.Equal(2, fixture.Service.Update());

        Assert.Equal(
            ClientReplicationState.ReceivingSnapshot,
            fixture.Service.State);

        Assert.Equal(1, fixture.Service.ReplicaCount);

        Assert.False(fixture.Service.IsReady);

        Assert.Equal(42, fixture.GetValue(100));

        fixture.Enqueue(
            3,
            ReplicationStreamOperation.SnapshotEnd,
            count: 1);

        Assert.False(fixture.Service.IsReady);

        Assert.Equal(1, fixture.Service.Update());

        Assert.True(fixture.Service.IsReady);

        Assert.Equal(3UL, fixture.Service.LastSequence);
    }

    [Fact]
    public void LiveStream_SpawnsUpdatesAndDespawns()
    {
        using var fixture = new Fixture();

        fixture.StartEmptySnapshot();

        fixture.Enqueue(
            3,
            ReplicationStreamOperation.Spawn,
            CreateState(100, 10),
            tick: 11);

        fixture.Service.Update();

        Assert.Equal(10, fixture.GetValue(100));

        Assert.True(
            fixture.Map.TryGetEntity(
                new NetworkEntityId(100),
                out var entity));

        fixture.Enqueue(
            4,
            ReplicationStreamOperation.Update,
            CreateState(100, 50),
            tick: 12);

        fixture.Service.Update();

        Assert.Equal(50, fixture.GetValue(100));

        fixture.Enqueue(
            5,
            ReplicationStreamOperation.Despawn,
            CreateEmptyState(100),
            tick: 13);

        fixture.Service.Update();

        Assert.False(fixture.World.Exists(entity));

        Assert.Equal(0, fixture.Map.Count);

        Assert.Equal(0, fixture.Service.ReplicaCount);

        Assert.True(fixture.Service.IsReady);
    }

    [Fact]
    public void Disconnect_RemovesOnlyOwnedReplicas()
    {
        using var fixture = new Fixture();

        var local = fixture.World.CreateEntity();

        fixture.World.Add(
            local,
            new TestComponent(99));

        fixture.Map.Register(
            local,
            new NetworkEntityId(900));

        fixture.StartSnapshotWithReplica();

        Assert.True(
            fixture.Map.TryGetEntity(
                new NetworkEntityId(100),
                out var replica));

        fixture.Service.Disconnect();

        Assert.False(fixture.World.Exists(replica));

        Assert.True(fixture.World.Exists(local));

        Assert.Equal(
            99,
            fixture.World
                .GetReadOnly<TestComponent>(local).Value);

        Assert.Equal(1, fixture.Map.Count);

        Assert.Equal(0, fixture.Service.ReplicaCount);

        Assert.Equal(
            ClientReplicationState.Disconnected,
            fixture.Service.State);

        // A new stream can start after disconnect.
        fixture.StartEmptySnapshot();

        Assert.True(fixture.Service.IsReady);
    }

    [Fact]
    public void DuplicateSequence_IsIgnored()
    {
        using var fixture = new Fixture();

        fixture.StartSnapshotWithReplica();

        fixture.Enqueue(
            4,
            ReplicationStreamOperation.Update,
            CreateState(100, 50),
            tick: 11);

        fixture.Service.Update();

        fixture.Enqueue(
            4,
            ReplicationStreamOperation.Update,
            CreateState(100, 999),
            tick: 11);

        fixture.Service.Update();

        Assert.Equal(50, fixture.GetValue(100));

        Assert.Equal(4UL, fixture.Service.LastSequence);

        Assert.True(fixture.Service.IsReady);
    }

    [Theory]
    [InlineData(5UL, 1UL, 11UL)]
    [InlineData(4UL, 2UL, 11UL)]
    [InlineData(4UL, 1UL, 9UL)]
    public void InvalidStream_FaultsAndRemovesReplicas(
        ulong sequence,
        ulong epoch,
        ulong tick)
    {
        using var fixture = new Fixture();

        fixture.StartSnapshotWithReplica();

        Assert.True(
            fixture.Map.TryGetEntity(
                new NetworkEntityId(100),
                out var replica));

        fixture.Enqueue(
            sequence,
            ReplicationStreamOperation.Update,
            CreateState(100, 50),
            tick: tick,
            epoch: epoch);

        Assert.Equal(0, fixture.Service.Update());

        Assert.Equal(
            ClientReplicationState.Faulted,
            fixture.Service.State);

        Assert.IsType<InvalidDataException>(
            fixture.Service.Fault);

        Assert.False(fixture.World.Exists(replica));

        Assert.Equal(0, fixture.Service.ReplicaCount);

        Assert.Equal(0, fixture.Map.Count);
    }

    [Fact]
    public void IncompleteSnapshot_FaultsAndRemovesPartialState()
    {
        using var fixture = new Fixture();

        fixture.Service.Begin();

        fixture.Enqueue(
            1,
            ReplicationStreamOperation.SnapshotBegin,
            count: 2);

        fixture.Enqueue(
            2,
            ReplicationStreamOperation.Spawn,
            CreateState(100, 42));

        fixture.Service.Update();

        Assert.Equal(1, fixture.Service.ReplicaCount);

        fixture.Enqueue(
            3,
            ReplicationStreamOperation.SnapshotEnd,
            count: 2);

        fixture.Service.Update();

        Assert.Equal(
            ClientReplicationState.Faulted,
            fixture.Service.State);

        Assert.Equal(0, fixture.Service.ReplicaCount);

        Assert.Equal(0, fixture.Map.Count);
    }

    [Fact]
    public void Spawn_RejectsExistingLocalMapping()
    {
        using var fixture = new Fixture();

        var local = fixture.World.CreateEntity();

        fixture.World.Add(
            local,
            new TestComponent(99));

        fixture.Map.Register(
            local,
            new NetworkEntityId(100));

        fixture.StartEmptySnapshot();

        fixture.Enqueue(
            3,
            ReplicationStreamOperation.Spawn,
            CreateState(100, 42),
            tick: 11);

        fixture.Service.Update();

        Assert.Equal(
            ClientReplicationState.Faulted,
            fixture.Service.State);

        Assert.True(fixture.World.Exists(local));

        Assert.Equal(
            99,
            fixture.World
                .GetReadOnly<TestComponent>(local).Value);

        Assert.Equal(1, fixture.Map.Count);

        Assert.Equal(0, fixture.Service.ReplicaCount);
    }

    [Fact]
    public void Update_RespectsPacketBudget()
    {
        using var fixture = new Fixture(
            new ClientReplicationOptions
            {
                MaxPacketsPerUpdate = 1
            });

        fixture.Service.Begin();

        fixture.Enqueue(
            1,
            ReplicationStreamOperation.SnapshotBegin,
            count: 1);

        fixture.Enqueue(
            2,
            ReplicationStreamOperation.Spawn,
            CreateState(100, 42));

        fixture.Enqueue(
            3,
            ReplicationStreamOperation.SnapshotEnd,
            count: 1);

        Assert.Equal(1, fixture.Service.Update());

        Assert.Equal(2, fixture.Service.PendingPackets);

        Assert.Equal(0, fixture.Service.ReplicaCount);

        Assert.Equal(1, fixture.Service.Update());

        Assert.Equal(1, fixture.Service.PendingPackets);

        Assert.Equal(1, fixture.Service.ReplicaCount);

        Assert.False(fixture.Service.IsReady);

        Assert.Equal(1, fixture.Service.Update());

        Assert.Equal(0, fixture.Service.PendingPackets);

        Assert.Equal(0, fixture.Service.PendingBytes);

        Assert.True(fixture.Service.IsReady);
    }

    [Fact]
    public void QueueOverflow_DefersReplicaCleanupUntilUpdate()
    {
        using var fixture = new Fixture(
            new ClientReplicationOptions
            {
                MaxPendingPackets = 3,
                MaxPacketsPerUpdate = 3
            });

        fixture.StartSnapshotWithReplica();

        Assert.True(
            fixture.Map.TryGetEntity(
                new NetworkEntityId(100),
                out var replica));

        for (ulong sequence = 4; sequence <= 6; sequence++)
        {
            fixture.Enqueue(
                sequence,
                ReplicationStreamOperation.Update,
                CreateState(100, 50),
                tick: 11);
        }

        var overflow = fixture.Serialize(
            7,
            ReplicationStreamOperation.Update,
            CreateState(100, 60),
            tick: 11);

        Assert.False(
            fixture.Service.EnqueuePacket(overflow));

        Assert.Equal(
            ClientReplicationState.Faulted,
            fixture.Service.State);

        Assert.Equal(0, fixture.Service.PendingPackets);

        // Network callback must not mutate World.
        Assert.True(fixture.World.Exists(replica));

        Assert.Equal(42, fixture.GetValue(100));

        fixture.Service.Update();

        Assert.False(fixture.World.Exists(replica));

        Assert.Equal(0, fixture.Service.ReplicaCount);
    }

    private static ReplicatedEntityState CreateState(
        ulong id,
        int value)
    {
        var payload = BinarySerializer.Serialize(
            new TestComponent(value),
            new TestComponentSerializer(),
            SerializationContext.Default);

        return new ReplicatedEntityState(
            new NetworkEntityId(id),
            new[]
            {
                new ReplicatedComponentState(
                    "test.component",
                    payload)
            });
    }

    private static ReplicatedEntityState CreateEmptyState(
        ulong id)
    {
        return new ReplicatedEntityState(
            new NetworkEntityId(id),
            Array.Empty<ReplicatedComponentState>());
    }

    private readonly record struct TestComponent(
        int Value);

    private sealed class TestComponentSerializer :
        IBinarySerializer<TestComponent>
    {
        public void Serialize(
            ref SerializationWriter writer,
            TestComponent value)
        {
            writer.WriteInt32(value.Value);
        }

        public TestComponent Deserialize(
            ref SerializationReader reader)
        {
            return new TestComponent(
                reader.ReadInt32());
        }
    }

    private sealed class Fixture : IDisposable
    {
        private readonly ReplicationEnvelopeSerializer
            _serializer = new();

        public Fixture(
            ClientReplicationOptions? options = null)
        {
            World = new World();

            Map = new NetworkEntityMap(World);

            var registry =
                new ReplicatedComponentRegistry();

            registry.Register(
                "test.component",
                new TestComponentSerializer());

            var stateService =
                new ReplicationStateService(registry);

            var entityService =
                new ReplicationEntityService(stateService);

            Service = new ClientReplicationService(
                World,
                Map,
                entityService,
                SerializationContext.Default,
                options);
        }

        public World World { get; }

        public NetworkEntityMap Map { get; }

        public ClientReplicationService Service { get; }

        public void StartEmptySnapshot()
        {
            Service.Begin();

            Enqueue(
                1,
                ReplicationStreamOperation.SnapshotBegin);

            Enqueue(
                2,
                ReplicationStreamOperation.SnapshotEnd);

            Service.Update();

            Assert.True(Service.IsReady);
        }

        public void StartSnapshotWithReplica()
        {
            Service.Begin();

            Enqueue(
                1,
                ReplicationStreamOperation.SnapshotBegin,
                count: 1);

            Enqueue(
                2,
                ReplicationStreamOperation.Spawn,
                CreateState(100, 42));

            Enqueue(
                3,
                ReplicationStreamOperation.SnapshotEnd,
                count: 1);

            Service.Update();

            Assert.True(Service.IsReady);
        }

        public int GetValue(ulong id)
        {
            Assert.True(
                Map.TryGetEntity(
                    new NetworkEntityId(id),
                    out var entity));

            return World
                .GetReadOnly<TestComponent>(entity).Value;
        }

        public void Enqueue(
            ulong sequence,
            ReplicationStreamOperation operation,
            ReplicatedEntityState? state = null,
            int count = 0,
            ulong tick = 10,
            ulong epoch = 1)
        {
            Assert.True(
                Service.EnqueuePacket(
                    Serialize(
                        sequence,
                        operation,
                        state,
                        count,
                        tick,
                        epoch)));
        }

        public byte[] Serialize(
            ulong sequence,
            ReplicationStreamOperation operation,
            ReplicatedEntityState? state = null,
            int count = 0,
            ulong tick = 10,
            ulong epoch = 1)
        {
            return _serializer.Serialize(
                new ReplicationEnvelope(
                    epoch,
                    sequence,
                    new Tick(tick),
                    operation,
                    state,
                    count));
        }

        public void Dispose()
        {
            try
            {
                Service.Dispose();
            }
            finally
            {
                World.Dispose();
            }
        }
    }
}