using Engine.Core.Time;
using Engine.ECS;
using Engine.ECS.Entities;
using Engine.Networking.Connections;
using Engine.Networking.Packets;
using Engine.Networking.Protocol;
using Engine.Networking.Replication;
using Engine.Networking.Sessions;
using Engine.Networking.Transport;
using Engine.Serialization.Binary;

namespace Engine.Tests.Networking.Replication;

public sealed class InitialSyncIntegrationTests
{
    [Fact]
    public void Snapshot_RequiresClientConfirmation()
    {
        using var fixture = new Fixture();

        fixture.CreateEntity(100, 42);

        fixture.Server.CaptureCompletedState(
            new Tick(10));

        fixture.Connect();

        Assert.Equal(
            3,
            fixture.Server.Update(fixture.Deliver));

        fixture.AssertPeerState(
            ServerReplicationPeerState.AwaitingConfirmation);

        Assert.Equal(0, fixture.Client.ReplicaCount);

        Assert.False(
            fixture.Client.HasPendingSnapshotConfirmation);

        Assert.Equal(3, fixture.Client.Update());

        Assert.True(fixture.Client.IsReady);

        Assert.Equal(42, fixture.GetClientValue(100));

        Assert.True(
            fixture.Client.HasPendingSnapshotConfirmation);

        fixture.AssertPeerState(
            ServerReplicationPeerState.AwaitingConfirmation);

        Assert.True(fixture.Confirm());

        fixture.AssertPeerState(
            ServerReplicationPeerState.Ready);

        Assert.False(
            fixture.Client.HasPendingSnapshotConfirmation);

        Assert.False(fixture.Confirm());

        // No redundant publication of the snapshot tick.
        Assert.Equal(
            0,
            fixture.Server.Update(fixture.Deliver));
    }

    [Fact]
    public void Snapshot_CatchesUpToLatestCapturedState()
    {
        using var fixture = new Fixture(
            new ServerReplicationOptions
            {
                MaxPacketsPerPeerPerUpdate = 1
            });

        var removed = fixture.CreateEntity(100, 10);

        var updated = fixture.CreateEntity(200, 20);

        fixture.Server.CaptureCompletedState(
            new Tick(10));

        fixture.Connect();

        // Send SnapshotBegin only.
        Assert.Equal(
            1,
            fixture.Server.Update(fixture.Deliver));

        fixture.Client.Update();

        // Modify authoritative World during transfer.
        fixture.ServerWorld.DestroyEntity(removed);

        fixture.ServerMap.Unregister(removed);

        fixture.ServerWorld.Get<TestComponent>(
            updated) = new TestComponent(50);

        fixture.CreateEntity(300, 30);

        fixture.Server.CaptureCompletedState(
            new Tick(11));

        fixture.Pump(3);

        Assert.True(fixture.Client.IsReady);

        // Snapshot must still represent tick 10.
        Assert.Equal(10, fixture.GetClientValue(100));

        Assert.Equal(20, fixture.GetClientValue(200));

        Assert.False(fixture.HasClientEntity(300));

        Assert.True(fixture.Confirm());

        // Despawn 100, Spawn 300, Update 200.
        fixture.Pump(3);

        Assert.False(fixture.HasClientEntity(100));

        Assert.Equal(50, fixture.GetClientValue(200));

        Assert.Equal(30, fixture.GetClientValue(300));

        Assert.Equal(2, fixture.Client.ReplicaCount);

        Assert.Equal(
            new Tick(11),
            fixture.Client.LastServerTick);

        Assert.Equal(
            0,
            fixture.Server.Update(fixture.Deliver));

        Assert.False(
            fixture.Server.HasActivePublication);

        Assert.False(
            fixture.Server.HasActiveInitialSnapshot);
    }

    [Fact]
    public void Reconnect_CreatesNewEpochAndSnapshot()
    {
        using var fixture = new Fixture();

        var entity = fixture.CreateEntity(100, 42);

        fixture.Server.CaptureCompletedState(
            new Tick(10));

        fixture.Connect();

        fixture.Pump(1);

        Assert.True(fixture.Confirm());

        var previousEpoch = fixture.Client.Epoch;

        fixture.Client.Disconnect();

        Assert.True(
            fixture.Server.RemovePeer(
                fixture.Connection));

        Assert.Equal(
            ClientReplicationState.Disconnected,
            fixture.Client.State);

        Assert.Equal(0, fixture.Client.ReplicaCount);

        Assert.Equal(0, fixture.Client.PendingPackets);

        Assert.Equal(0, fixture.ClientMap.Count);

        fixture.ServerWorld.Get<TestComponent>(
            entity) = new TestComponent(99);

        fixture.Server.CaptureCompletedState(
            new Tick(11));

        fixture.Client.Begin();

        Assert.True(
            fixture.Server.TryAddPeer(
                fixture.Connection,
                2));

        fixture.Pump(1);

        Assert.True(fixture.Client.IsReady);

        Assert.True(
            fixture.Client.Epoch > previousEpoch);

        Assert.Equal(99, fixture.GetClientValue(100));

        Assert.Equal(1, fixture.Client.ReplicaCount);

        Assert.True(
            fixture.Client.TrySendSnapshotConfirmation(
                payload =>
                    fixture.Server.TryAcceptSnapshotConfirmation(
                        fixture.Connection,
                        2,
                        payload.Span)));

        fixture.AssertPeerState(
            ServerReplicationPeerState.Ready);
    }

    [Fact]
    public void Reconnect_RejectsPreviousBindingConfirmation()
    {
        using var fixture = new Fixture();

        fixture.StartEmptySnapshot();

        var serializer =
            new ReplicationEnvelopeSerializer();

        var oldConfirmation = serializer.Serialize(
            new ReplicationEnvelope(
                fixture.Client.Epoch,
                fixture.Client.LastSequence,
                fixture.Client.LastServerTick,
                ReplicationStreamOperation.SnapshotApplied));

        fixture.Client.Disconnect();

        Assert.True(
            fixture.Server.RemovePeer(
                fixture.Connection));

        fixture.Client.Begin();

        Assert.True(
            fixture.Server.TryAddPeer(
                fixture.Connection,
                2));

        fixture.Pump(1);

        Assert.True(fixture.Client.IsReady);

        Assert.False(
            fixture.Server.TryAcceptSnapshotConfirmation(
                fixture.Connection,
                1,
                oldConfirmation));

        fixture.AssertPeerState(
            ServerReplicationPeerState.AwaitingConfirmation);

        Assert.True(
            fixture.Client.TrySendSnapshotConfirmation(
                payload =>
                    fixture.Server.TryAcceptSnapshotConfirmation(
                        fixture.Connection,
                        2,
                        payload.Span)));

        fixture.AssertPeerState(
            ServerReplicationPeerState.Ready);
    }

    [Fact]
    public void WorldRestore_InvalidatesPeersAndPreservesEpochMonotonicity()
    {
        using var fixture = new Fixture();

        fixture.StartEmptySnapshot();

        Assert.True(fixture.Confirm());

        var previousEpoch = fixture.Client.Epoch;

        var snapshot =
            fixture.ServerWorld.CreateSnapshot();

        fixture.Server.CaptureCompletedState(
            new Tick(11));

        fixture.ServerWorld.RestoreSnapshot(snapshot);

        Assert.False(
            fixture.Server.IsWorldStateCurrent);

        Assert.Throws<InvalidOperationException>(
            () => fixture.Server.CaptureCompletedState(
                new Tick(12)));

        Assert.Throws<InvalidOperationException>(
            () => fixture.Server.Update(
                fixture.Deliver));

        Assert.Throws<InvalidOperationException>(
            () => fixture.Server.TryAddPeer(
                new ConnectionId(2),
                1));

        Assert.True(
            fixture.Server.ResetAfterWorldRestore());

        Assert.True(
            fixture.Server.IsWorldStateCurrent);

        Assert.False(
            fixture.Server.HasActivePublication);

        Assert.False(
            fixture.Server.HasActiveInitialSnapshot);

        Assert.False(
            fixture.Server.HasPendingFrame);

        fixture.AssertPeerState(
            ServerReplicationPeerState.Faulted);

        Assert.False(
            fixture.Server.ResetAfterWorldRestore());

        fixture.Client.Disconnect();

        Assert.True(
            fixture.Server.RemovePeer(
                fixture.Connection));

        // Restored simulation may resume at an earlier tick.
        fixture.Server.CaptureCompletedState(
            new Tick(5));

        fixture.Client.Begin();

        Assert.True(
            fixture.Server.TryAddPeer(
                fixture.Connection,
                2));

        fixture.Pump(1);

        Assert.True(fixture.Client.IsReady);

        Assert.True(
            fixture.Client.Epoch > previousEpoch);

        Assert.Equal(
            new Tick(5),
            fixture.Client.LastServerTick);

        Assert.True(
            fixture.Client.TrySendSnapshotConfirmation(
                payload =>
                    fixture.Server.TryAcceptSnapshotConfirmation(
                        fixture.Connection,
                        2,
                        payload.Span)));

        fixture.AssertPeerState(
            ServerReplicationPeerState.Ready);
    }

    [Fact]
    public void NetworkChannels_RequireAdmissionAndDeferWorldMutation()
    {
        using var fixture = new Fixture();

        var identity = new NetworkProtocolIdentity(
            1,
            new Guid("12345678-1234-5678-9abc-123456789abc"),
            3);

        using var server = new NetworkSession(
            new LoopbackTransport(),
            new NetworkProtocolOptions(
                NetworkProtocolRole.Server,
                identity));

        using var client = new NetworkSession(
            new LoopbackTransport(),
            new NetworkProtocolOptions(
                NetworkProtocolRole.Client,
                identity));

        ulong bindingVersion = 0;

        using var serverChannel =
            new ServerReplicationChannel(
                server,
                fixture.Server,
                _ => bindingVersion);

        using var clientChannel =
            new ClientReplicationChannel(
                client,
                fixture.Client);

        var endpoint = new NetworkListenEndpoint(
            "replication-stream-server",
            28261);

        server.Start(endpoint);

        client.Start(
            new NetworkListenEndpoint(
                "replication-stream-client",
                28262));

        var outbound = client.Connect(
            new NetworkEndpoint(
                endpoint.Host,
                endpoint.Port));

        Assert.False(
            clientChannel.TryBindAuthority(
                outbound.Id));

        server.Update();

        var inbound = Assert.Single(
            server.Connections);

        Assert.False(
            serverChannel.TryRegisterPeer(
                inbound.Id));

        for (var i = 0; i < 10; i++)
        {
            client.Update();

            server.Update();
        }

        Assert.Equal(
            NetworkPeerState.Admitted,
            Assert.Single(server.Protocol!.Peers).State);

        Assert.Equal(
            NetworkPeerState.Admitted,
            Assert.Single(client.Protocol!.Peers).State);

        // Protocol admission alone is not game admission.
        Assert.False(
            serverChannel.TryRegisterPeer(
                inbound.Id));

        bindingVersion = 1;

        Assert.True(
            serverChannel.TryRegisterPeer(
                inbound.Id));

        Assert.True(
            clientChannel.TryBindAuthority(
                outbound.Id));

        // A different packet ID must not enter replication.
        Assert.True(
            server.Send(
                inbound.Id,
                new NetworkPacket(
                    new PacketId(71),
                    NetworkChannel.Reliable,
                    new byte[] { 255 })));

        client.Update();

        Assert.Equal(0, fixture.Client.PendingPackets);

        fixture.CreateEntity(100, 42);

        fixture.Server.CaptureCompletedState(
            new Tick(10));

        Assert.Equal(3, serverChannel.Update());

        client.Update();

        // Network callback only queues packets.
        Assert.Equal(3, fixture.Client.PendingPackets);

        Assert.Equal(0, fixture.Client.ReplicaCount);

        Assert.Equal(0, fixture.ClientMap.Count);

        Assert.Equal(3, clientChannel.Update());

        Assert.True(fixture.Client.IsReady);

        Assert.Equal(42, fixture.GetClientValue(100));

        server.Update();

        Assert.True(
            fixture.Server.TryGetPeerState(
                inbound.Id,
                out var state));

        Assert.Equal(
            ServerReplicationPeerState.Ready,
            state);

        server.Stop();

        client.Update();

        // Disconnect callback must not destroy replicas.
        Assert.Equal(1, fixture.Client.ReplicaCount);

        clientChannel.Update();

        serverChannel.Update();

        Assert.Equal(0, fixture.Client.ReplicaCount);

        Assert.Equal(0, fixture.ClientMap.Count);

        Assert.Equal(0, fixture.Server.PeerCount);

        Assert.False(
            clientChannel.AuthorityConnection.IsValid);

        Assert.Equal(
            ClientReplicationState.Disconnected,
            fixture.Client.State);
    }

    [Fact]
    public void Snapshot_RespectsGlobalSendBudget()
    {
        using var fixture = new Fixture(
            new ServerReplicationOptions
            {
                MaxPacketsPerPeerPerUpdate = 1,
                MaxPacketsPerUpdate = 1,

                MaxBytesPerPeerPerUpdate = 16 * 1024,
                MaxBytesPerUpdate = 16 * 1024
            });

        fixture.CreateEntity(100, 42);

        fixture.Server.CaptureCompletedState(
            new Tick(10));

        fixture.Connect();

        var second = new ConnectionId(2);

        Assert.True(
            fixture.Server.TryAddPeer(second, 1));

        var firstPackets = 0;

        var secondPackets = 0;

        bool Send(
            ConnectionId connectionId,
            ReadOnlyMemory<byte> payload)
        {
            if (connectionId == fixture.Connection)
            {
                firstPackets++;

                return fixture.Deliver(
                    connectionId,
                    payload);
            }

            Assert.Equal(second, connectionId);

            secondPackets++;

            return true;
        }

        for (var i = 0; i < 6; i++)
        {
            Assert.Equal(
                1,
                fixture.Server.Update(Send));

            fixture.Client.Update();
        }

        Assert.Equal(3, firstPackets);

        Assert.Equal(3, secondPackets);

        fixture.AssertPeerState(
            ServerReplicationPeerState.AwaitingConfirmation);

        Assert.True(
            fixture.Server.TryGetPeerState(
                second,
                out var secondState));

        Assert.Equal(
            ServerReplicationPeerState.AwaitingConfirmation,
            secondState);

        Assert.False(
            fixture.Server.HasActiveInitialSnapshot);

        Assert.True(fixture.Confirm());
    }

    [Fact]
    public void InvalidConfirmation_FaultsPeer()
    {
        using var fixture = new Fixture();

        fixture.StartEmptySnapshot();

        var serializer =
            new ReplicationEnvelopeSerializer();

        var payload = serializer.Serialize(
            new ReplicationEnvelope(
                fixture.Client.Epoch,
                fixture.Client.LastSequence + 1,
                fixture.Client.LastServerTick,
                ReplicationStreamOperation.SnapshotApplied));

        Assert.False(
            fixture.Server.TryAcceptSnapshotConfirmation(
                fixture.Connection,
                1,
                payload));

        fixture.AssertPeerState(
            ServerReplicationPeerState.Faulted);
    }

    [Fact]
    public void StaleBinding_DoesNotFaultCurrentPeer()
    {
        using var fixture = new Fixture();

        fixture.StartEmptySnapshot();

        var serializer =
            new ReplicationEnvelopeSerializer();

        var payload = serializer.Serialize(
            new ReplicationEnvelope(
                fixture.Client.Epoch,
                fixture.Client.LastSequence,
                fixture.Client.LastServerTick,
                ReplicationStreamOperation.SnapshotApplied));

        Assert.False(
            fixture.Server.TryAcceptSnapshotConfirmation(
                fixture.Connection,
                2,
                payload));

        fixture.AssertPeerState(
            ServerReplicationPeerState.AwaitingConfirmation);

        Assert.True(fixture.Confirm());

        fixture.AssertPeerState(
            ServerReplicationPeerState.Ready);
    }

    [Fact]
    public void LivePublication_Backpressure_DoesNotBlockOtherPeers()
    {
        using var fixture = new Fixture();

        fixture.CreateEntity(100, 42);

        var server = fixture.Server;
        var serializer = new ReplicationEnvelopeSerializer();

        var slowPeer = new ConnectionId(1);
        var fastPeer = new ConnectionId(2);

        server.CaptureCompletedState(new Tick(10));

        Assert.True(server.TryAddPeer(slowPeer, 1));
        Assert.True(server.TryAddPeer(fastPeer, 1));

        var slowPackets = new List<ReplicationEnvelope>();
        var fastPackets = new List<ReplicationEnvelope>();

        bool Deliver(
            ConnectionId connectionId,
            ReadOnlyMemory<byte> payload)
        {
            var envelope = serializer.Deserialize(payload.Span);

            if (connectionId == slowPeer)
            {
                slowPackets.Add(envelope);
            }
            else
            {
                Assert.Equal(fastPeer, connectionId);

                fastPackets.Add(envelope);
            }

            return true;
        }

        // Complete initial snapshots for both peers.
        Assert.Equal(6, server.Update(Deliver));

        void Confirm(
            ConnectionId connectionId,
            ReplicationEnvelope snapshotEnd)
        {
            Assert.Equal(
                ReplicationStreamOperation.SnapshotEnd,
                snapshotEnd.Operation);

            var confirmation = new ReplicationEnvelope(
                snapshotEnd.Epoch,
                snapshotEnd.Sequence,
                snapshotEnd.ServerTick,
                ReplicationStreamOperation.SnapshotApplied);

            Assert.True(
                server.TryAcceptSnapshotConfirmation(
                    connectionId,
                    1,
                    serializer.Serialize(confirmation)));
        }

        Confirm(slowPeer, slowPackets[^1]);
        Confirm(fastPeer, fastPackets[^1]);

        var slowSequence = slowPackets[^1].Sequence;
        var fastSequence = fastPackets[^1].Sequence;

        slowPackets.Clear();
        fastPackets.Clear();

        // Slow peer cannot accept live replication.
        bool DeliverWithBackpressure(
            ConnectionId connectionId,
            ReadOnlyMemory<byte> payload)
        {
            if (connectionId == slowPeer)
            {
                return false;
            }

            return Deliver(connectionId, payload);
        }

        server.CaptureCompletedState(new Tick(11));

        Assert.Equal(
            1,
            server.Update(DeliverWithBackpressure));

        server.CaptureCompletedState(new Tick(12));

        Assert.Equal(
            1,
            server.Update(DeliverWithBackpressure));

        server.CaptureCompletedState(new Tick(13));

        Assert.Equal(
            1,
            server.Update(DeliverWithBackpressure));

        Assert.Empty(slowPackets);

        Assert.Equal(
            new ulong[] { 11, 12, 13 },
            fastPackets.Select(packet => packet.ServerTick.Value));

        Assert.Equal(
            new[]
            {
            fastSequence + 1,
            fastSequence + 2,
            fastSequence + 3
            },
            fastPackets.Select(packet => packet.Sequence));

        Assert.True(
            server.TryGetPeerState(slowPeer, out var state));

        Assert.Equal(
            ServerReplicationPeerState.Ready,
            state);

        Assert.True(server.HasActivePublication);

        // Slow peer becomes available again.
        Assert.Equal(1, server.Update(Deliver));

        // It finishes tick 11, then skips directly to tick 13.
        Assert.Equal(1, server.Update(Deliver));

        Assert.Equal(
            new ulong[] { 11, 13 },
            slowPackets.Select(packet => packet.ServerTick.Value));

        Assert.Equal(
            new[]
            {
            slowSequence + 1,
            slowSequence + 2
            },
            slowPackets.Select(packet => packet.Sequence));

        Assert.All(
            slowPackets,
            packet => Assert.Equal(
                ReplicationStreamOperation.Update,
                packet.Operation));

        Assert.Equal(3, fastPackets.Count);

        Assert.False(server.HasActivePublication);
        Assert.False(server.HasPendingFrame);
    }

    [Fact]
    public void RejectedSend_PreservesPeerAndResumesSnapshot()
    {
        using var fixture = new Fixture();

        fixture.CreateEntity(100, 42);

        fixture.Server.CaptureCompletedState(
            new Tick(10));

        fixture.Connect();

        Assert.Equal(
            0,
            fixture.Server.Update(
                (_, _) => false));

        fixture.AssertPeerState(
            ServerReplicationPeerState.AwaitingSnapshot);

        Assert.True(
            fixture.Server.HasActiveInitialSnapshot);

        Assert.Equal(
            3,
            fixture.Server.Update(
                (_, _) => true));

        fixture.AssertPeerState(
            ServerReplicationPeerState.AwaitingConfirmation);

        Assert.False(
            fixture.Server.HasActiveInitialSnapshot);
    }

    [Fact]
    public void InitialSyncTimeout_FaultsUnconfirmedPeer()
    {
        var time = new ManualTimeProvider();

        using var fixture = new Fixture(
            new ServerReplicationOptions
            {
                InitialSyncTimeout =
                    TimeSpan.FromSeconds(5)
            },
            time);

        fixture.StartEmptySnapshot();

        time.Advance(TimeSpan.FromSeconds(5));

        Assert.Equal(
            0,
            fixture.Server.Update(fixture.Deliver));

        fixture.AssertPeerState(
            ServerReplicationPeerState.Faulted);

        Assert.False(fixture.Confirm());

        Assert.False(
            fixture.Server.HasActiveInitialSnapshot);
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

    private sealed class ManualTimeProvider : TimeProvider
    {
        private long _timestamp;

        public override long TimestampFrequency =>
            TimeSpan.TicksPerSecond;

        public override long GetTimestamp()
        {
            return _timestamp;
        }

        public void Advance(TimeSpan duration)
        {
            _timestamp += duration.Ticks;
        }
    }

    private sealed class Fixture : IDisposable
    {
        public Fixture(
            ServerReplicationOptions? options = null,
            TimeProvider? timeProvider = null)
        {
            ServerWorld = new World();

            ClientWorld = new World();

            ServerMap = new NetworkEntityMap(ServerWorld);

            ClientMap = new NetworkEntityMap(ClientWorld);

            var registry =
                new ReplicatedComponentRegistry();

            registry.Register(
                "test.component",
                new TestComponentSerializer());

            var stateService =
                new ReplicationStateService(registry);

            Server = new ServerReplicationService(
                ServerWorld,
                ServerMap,
                stateService,
                SerializationContext.Default,
                options,
                timeProvider: timeProvider);

            Client = new ClientReplicationService(
                ClientWorld,
                ClientMap,
                new ReplicationEntityService(stateService),
                SerializationContext.Default);
        }

        public ConnectionId Connection { get; } =
            new(1);

        public World ServerWorld { get; }

        public World ClientWorld { get; }

        public NetworkEntityMap ServerMap { get; }

        public NetworkEntityMap ClientMap { get; }

        public ServerReplicationService Server { get; }

        public ClientReplicationService Client { get; }

        public EntityId CreateEntity(
            ulong id,
            int value)
        {
            var entity = ServerWorld.CreateEntity();

            var networkId = new NetworkEntityId(id);

            ServerWorld.Add(
                entity,
                new NetworkIdentity(networkId));

            ServerWorld.Add(
                entity,
                new TestComponent(value));

            ServerMap.Register(entity, networkId);

            return entity;
        }

        public void Connect()
        {
            Client.Begin();

            Assert.True(
                Server.TryAddPeer(Connection, 1));
        }

        public bool Deliver(
            ConnectionId connectionId,
            ReadOnlyMemory<byte> payload)
        {
            Assert.Equal(Connection, connectionId);

            return Client.EnqueuePacket(payload.Span);
        }

        public bool Confirm()
        {
            return Client.TrySendSnapshotConfirmation(
                payload =>
                    Server.TryAcceptSnapshotConfirmation(
                        Connection,
                        1,
                        payload.Span));
        }

        public void Pump(int updates)
        {
            for (var i = 0; i < updates; i++)
            {
                Server.Update(Deliver);

                Client.Update();
            }
        }

        public void StartEmptySnapshot()
        {
            Server.CaptureCompletedState(
                new Tick(10));

            Connect();

            Assert.Equal(2, Server.Update(Deliver));

            Assert.Equal(2, Client.Update());

            Assert.True(Client.IsReady);

            AssertPeerState(
                ServerReplicationPeerState.AwaitingConfirmation);
        }

        public bool HasClientEntity(ulong id)
        {
            return ClientMap.TryGetEntity(
                new NetworkEntityId(id),
                out _);
        }

        public int GetClientValue(ulong id)
        {
            Assert.True(
                ClientMap.TryGetEntity(
                    new NetworkEntityId(id),
                    out var entity));

            return ClientWorld
                .GetReadOnly<TestComponent>(entity)
                .Value;
        }

        public void AssertPeerState(
            ServerReplicationPeerState expected)
        {
            Assert.True(
                Server.TryGetPeerState(
                    Connection,
                    out var actual));

            Assert.Equal(expected, actual);
        }

        public void Dispose()
        {
            Client.Dispose();

            Server.Dispose();

            ClientWorld.Dispose();

            ServerWorld.Dispose();
        }
    }
}