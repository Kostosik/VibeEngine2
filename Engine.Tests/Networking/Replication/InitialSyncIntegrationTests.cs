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

        var metrics = fixture.Server.GetMetrics();
        Assert.Equal(1UL, metrics.WorldRestoredCount);
        Assert.Equal(0, metrics.ActivePublicationCount);
        Assert.Equal(0, metrics.ActiveInitialSyncCount);
        Assert.Equal(0L, metrics.RetainedFrameBytes);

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

        var faults = new List<ReplicationPeerFault>();
        serverChannel.PeerFaulted += faults.Add;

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
        Assert.Empty(faults);

        Assert.False(
            clientChannel.AuthorityConnection.IsValid);

        Assert.Equal(
            ClientReplicationState.Disconnected,
            fixture.Client.State);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NetworkChannel_FaultNotifications_AreIsolatedAndDeliveredOnce(
        bool disconnectBeforeChannelUpdate)
    {
        var time = new ManualTimeProvider();

        using var fixture = new Fixture(
            new ServerReplicationOptions
            {
                InitialSyncTimeout = TimeSpan.FromSeconds(5)
            },
            time);

        var identity = new NetworkProtocolIdentity(
            1,
            new Guid("12345678-1234-5678-9abc-123456789abc"),
            3);

        using var server = new NetworkSession(
            new LoopbackTransport(),
            new NetworkProtocolOptions(
                NetworkProtocolRole.Server,
                identity));

        using var firstClient = new NetworkSession(
            new LoopbackTransport(),
            new NetworkProtocolOptions(
                NetworkProtocolRole.Client,
                identity));

        using var secondClient = new NetworkSession(
            new LoopbackTransport(),
            new NetworkProtocolOptions(
                NetworkProtocolRole.Client,
                identity));

        using var channel = new ServerReplicationChannel(
            server,
            fixture.Server,
            _ => 1);

        var endpoint = new NetworkListenEndpoint(
            "replication-fault-server",
            28271);

        server.Start(endpoint);

        ConnectionId Admit(
            NetworkSession client,
            NetworkListenEndpoint clientEndpoint)
        {
            client.Start(clientEndpoint);

            client.Connect(
                new NetworkEndpoint(
                    endpoint.Host,
                    endpoint.Port));

            for (var i = 0; i < 10; i++)
            {
                client.Update();
                server.Update();
            }

            var clientPeer = Assert.Single(client.Protocol!.Peers);
            Assert.Equal(NetworkPeerState.Admitted, clientPeer.State);

            var serverPeer = Assert.Single(
                server.Protocol!.Peers.Where(
                    peer => peer.ClientId == clientPeer.ClientId));

            Assert.True(channel.TryRegisterPeer(serverPeer.ConnectionId));

            return serverPeer.ConnectionId;
        }

        var first = Admit(
            firstClient,
            new NetworkListenEndpoint(
                "replication-fault-first-client",
                28272));

        var second = Admit(
            secondClient,
            new NetworkListenEndpoint(
                "replication-fault-second-client",
                28273));

        var faults = new List<ReplicationPeerFault>();
        var peerCountsAtNotification = new List<int>();
        var reentrantErrors = new List<Exception?>();
        var failingObserverCalls = 0;

        channel.PeerFaulted += _ =>
        {
            failingObserverCalls++;
            throw new InvalidOperationException("Diagnostic observer failed.");
        };

        channel.PeerFaulted += fault =>
        {
            faults.Add(fault);
            peerCountsAtNotification.Add(fixture.Server.PeerCount);

            reentrantErrors.Add(Record.Exception(() =>
            {
                channel.Update();
            }));

            reentrantErrors.Add(Record.Exception(() =>
            {
                channel.TryRegisterPeer(fault.ConnectionId);
            }));

            reentrantErrors.Add(Record.Exception(channel.Dispose));
        };

        fixture.Server.CaptureCompletedState(new Tick(10));

        // A temporary send rejection is not a terminal fault.
        Assert.Equal(0, fixture.Server.Update((_, _) => false));
        channel.Update();

        Assert.Equal(2, fixture.Server.PeerCount);
        Assert.Empty(faults);

        time.Advance(TimeSpan.FromSeconds(5));

        if (disconnectBeforeChannelUpdate)
        {
            // Faults may already exist when a transport disconnect arrives.
            fixture.Server.Update((_, _) => false);
            firstClient.Stop();
            server.Update();
            Assert.False(server.TryGetConnection(first, out _));
        }

        channel.Update();

        Assert.Equal(2, faults.Count);
        Assert.Contains(
            new ReplicationPeerFault(
                first,
                ReplicationPeerFaultReason.InitialSyncTimeout),
            faults);
        Assert.Contains(
            new ReplicationPeerFault(
                second,
                ReplicationPeerFaultReason.InitialSyncTimeout),
            faults);

        Assert.Equal(2, failingObserverCalls);
        Assert.Equal(2, peerCountsAtNotification.Count);
        Assert.All(peerCountsAtNotification, count => Assert.Equal(0, count));
        Assert.Equal(6, reentrantErrors.Count);
        Assert.All(
            reentrantErrors,
            error => Assert.IsType<InvalidOperationException>(error));

        Assert.False(fixture.Server.TryGetPeerState(first, out _));
        Assert.False(fixture.Server.TryGetPeerState(second, out _));

        channel.Update();

        Assert.Equal(2, faults.Count);
        Assert.Equal(2, failingObserverCalls);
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

        Assert.False(fixture.Server.TryAcceptSnapshotConfirmation(
            fixture.Connection, 1, payload));
        Assert.Equal(1UL, fixture.Server.GetMetrics()
            .GetFaultCount(ReplicationPeerFaultReason.InvalidSnapshotConfirmation));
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

        var metrics = server.GetMetrics();
        Assert.Equal(3UL, metrics.RejectedSendCount);
        Assert.Equal(1, metrics.ActivePublicationCount);
        Assert.Equal(0, metrics.ActiveInitialSyncCount);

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

        Assert.Equal(0, server.GetMetrics().ActivePublicationCount);
        Assert.Equal(3UL, server.GetMetrics().RejectedSendCount);
        Assert.False(server.HasActivePublication);
        Assert.False(server.HasPendingFrame);
    }

    [Fact]
    public void Snapshot_Backpressure_DoesNotBlockNewPeer()
    {
        using var fixture = new Fixture();

        var entity = fixture.CreateEntity(100, 42);

        var server = fixture.Server;
        var slowPeer = new ConnectionId(2);

        server.CaptureCompletedState(new Tick(10));

        Assert.True(server.TryAddPeer(slowPeer, 1));

        // Slow peer cannot accept its initial snapshot.
        Assert.Equal(
            0,
            server.Update((_, _) => false));

        Assert.True(server.HasActiveInitialSnapshot);

        // Authoritative state changes.
        fixture.ServerWorld.Get<TestComponent>(entity) =
            new TestComponent(99);

        server.CaptureCompletedState(new Tick(11));

        // A new peer must receive the latest frame.
        fixture.Connect();

        Assert.Equal(
            3,
            server.Update((connectionId, payload) =>
                connectionId != slowPeer &&
                fixture.Deliver(connectionId, payload)));

        Assert.Equal(3, fixture.Client.Update());

        Assert.True(fixture.Client.IsReady);

        Assert.Equal(99, fixture.GetClientValue(100));

        Assert.Equal(
            new Tick(11),
            fixture.Client.LastServerTick);

        Assert.True(fixture.Confirm());

        fixture.AssertPeerState(
            ServerReplicationPeerState.Ready);

        Assert.True(
            server.TryGetPeerState(slowPeer, out var state));

        Assert.Equal(
            ServerReplicationPeerState.AwaitingSnapshot,
            state);

        // Removing the blocked peer releases its snapshot.
        Assert.True(server.RemovePeer(slowPeer));

        Assert.False(server.HasActiveInitialSnapshot);

        Assert.False(server.HasActivePublication);

        Assert.False(server.HasPendingFrame);
    }

    [Fact]
    public void RetainedFrameBudget_CountsSharedFrameOnceAndEvictsOldest()
    {
        const int frameBudget = 16 * 1024;

        using var fixture = new Fixture(
            new ServerReplicationOptions
            {
                MaxCapturedBytes = frameBudget,
                MaxRetainedFrameBytes = frameBudget
            });

        // Determine the encoded size of one entity.
        fixture.CreateEntity(100, 42);

        var server = fixture.Server;
        var serializer = new ReplicationEnvelopeSerializer();

        server.CaptureCompletedState(new Tick(1));

        fixture.Connect();

        var entityBytes = 0;

        server.Update((_, payload) =>
        {
            var envelope =
                serializer.Deserialize(payload.Span);

            if (envelope.Operation ==
                ReplicationStreamOperation.Spawn)
            {
                entityBytes = payload.Length;
            }

            return true;
        });

        Assert.True(entityBytes > 0);

        Assert.True(server.RemovePeer(fixture.Connection));

        // Fill more than half of the retained frame budget.
        var entityCount = frameBudget / entityBytes / 2 + 1;

        for (var i = 1; i < entityCount; i++)
        {
            fixture.CreateEntity((ulong)(100 + i), 42);
        }

        server.CaptureCompletedState(new Tick(10));

        var retainedBytes = server.RetainedFrameBytes;

        Assert.True(retainedBytes > frameBudget / 2);

        Assert.True(retainedBytes <= frameBudget);

        var firstPeer = new ConnectionId(2);
        var secondPeer = new ConnectionId(3);
        var newPeer = new ConnectionId(4);

        Assert.True(server.TryAddPeer(firstPeer, 1));
        Assert.True(server.TryAddPeer(secondPeer, 1));

        Assert.Equal(
            0,
            server.Update((_, _) => false));

        // Shared frame must be counted only once.
        Assert.Equal(
            retainedBytes,
            server.RetainedFrameBytes);
        var retainedMetrics = server.GetMetrics();
        Assert.Equal(retainedBytes, retainedMetrics.RetainedFrameBytes);
        Assert.Equal(2, retainedMetrics.ActiveInitialSyncCount);
        Assert.Equal(2UL, retainedMetrics.RejectedSendCount);

        Assert.True(
            server.TryGetPeerState(firstPeer, out var firstState));

        Assert.Equal(
            ServerReplicationPeerState.AwaitingSnapshot,
            firstState);

        Assert.True(
            server.TryGetPeerState(secondPeer, out var secondState));

        Assert.Equal(
            ServerReplicationPeerState.AwaitingSnapshot,
            secondState);

        // Backpressure is not a replication fault.
        Assert.False(
            server.TryGetPeerFaultReason(firstPeer, out _));

        Assert.False(
            server.TryGetPeerFaultReason(secondPeer, out _));

        Assert.True(server.HasActiveInitialSnapshot);

        // A second distinct frame exceeds the total budget.
        server.CaptureCompletedState(new Tick(11));

        Assert.True(
            server.TryGetPeerState(firstPeer, out firstState));

        Assert.Equal(
            ServerReplicationPeerState.Faulted,
            firstState);

        Assert.True(
            server.TryGetPeerState(secondPeer, out secondState));

        Assert.Equal(
            ServerReplicationPeerState.Faulted,
            secondState);

        // Both peers must report the actual fault reason.
        Assert.True(
            server.TryGetPeerFaultReason(
                firstPeer,
                out var firstReason));

        Assert.Equal(
            ReplicationPeerFaultReason.RetainedFrameBudgetExceeded,
            firstReason);

        Assert.True(
            server.TryGetPeerFaultReason(
                secondPeer,
                out var secondReason));

        Assert.Equal(
            ReplicationPeerFaultReason.RetainedFrameBudgetExceeded,
            secondReason);

        Assert.False(server.HasActiveInitialSnapshot);

        var evictionMetrics = server.GetMetrics();
        Assert.Equal(2UL, evictionMetrics.RetainedFrameBudgetExceededCount);
        Assert.Equal(0, evictionMetrics.ActiveInitialSyncCount);
        Assert.Equal(retainedBytes, evictionMetrics.RetainedFrameBytes);
        Assert.Equal(0UL, retainedMetrics.RetainedFrameBudgetExceededCount);

        Assert.Equal(new Tick(11), server.LastCapturedTick);

        // Only the latest frame remains retained.
        Assert.Equal(
            retainedBytes,
            server.RetainedFrameBytes);

        // New peers can still start synchronization.
        Assert.True(server.TryAddPeer(newPeer, 1));

        Assert.True(
            server.Update((connectionId, payload) =>
            {
                Assert.Equal(newPeer, connectionId);

                var envelope =
                    serializer.Deserialize(payload.Span);

                Assert.Equal(
                    new Tick(11),
                    envelope.ServerTick);

                return true;
            }) > 0);

        Assert.True(
            server.TryGetPeerState(newPeer, out var newState));

        Assert.True(
            newState is
                ServerReplicationPeerState.SendingSnapshot or
                ServerReplicationPeerState.AwaitingConfirmation);

        Assert.False(
            server.TryGetPeerFaultReason(newPeer, out _));

        // New synchronization shares the latest frame.
        Assert.Equal(
            retainedBytes,
            server.RetainedFrameBytes);

        // Releasing faulted peers must not lose cumulative fault totals.
        Assert.True(server.RemovePeer(firstPeer));
        Assert.True(server.RemovePeer(secondPeer));
        Assert.Equal(2UL, server.GetMetrics().RetainedFrameBudgetExceededCount);

        // Disposed service must reject diagnostic queries.
        server.Dispose();
        Assert.Throws<ObjectDisposedException>(() => server.GetMetrics());

        Assert.Throws<ObjectDisposedException>(() =>
        {
            _ = server.RetainedFrameBytes;
        });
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

        var rejectedMetrics = fixture.Server.GetMetrics();
        Assert.Equal(1UL, rejectedMetrics.RejectedSendCount);
        Assert.Equal(1, rejectedMetrics.ActiveInitialSyncCount);
        Assert.Equal(0, rejectedMetrics.ActivePublicationCount);
        Assert.Equal(fixture.Server.RetainedFrameBytes, rejectedMetrics.RetainedFrameBytes);
        foreach (var reason in Enum.GetValues<ReplicationPeerFaultReason>())
        {
            Assert.Equal(0UL, rejectedMetrics.GetFaultCount(reason));
        }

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

        var metrics = fixture.Server.GetMetrics();
        Assert.Equal(1UL, metrics.InitialSyncTimeoutCount);
        Assert.Equal(0, metrics.ActiveInitialSyncCount);

        fixture.Server.Update(fixture.Deliver);
        Assert.Equal(1UL, fixture.Server.GetMetrics().InitialSyncTimeoutCount);
    }

    [Fact]
    public void Metrics_PublicationTimeout_CountsOnceAfterBackpressure()
    {
        var time = new ManualTimeProvider();
        using var fixture = new Fixture(
            new ServerReplicationOptions
            {
                PublicationTimeout = TimeSpan.FromSeconds(5)
            },
            time);

        fixture.StartEmptySnapshot();
        Assert.True(fixture.Confirm());
        fixture.CreateEntity(100, 42);
        fixture.Server.CaptureCompletedState(new Tick(11));

        Assert.Equal(0, fixture.Server.Update((_, _) => false));
        var blocked = fixture.Server.GetMetrics();
        Assert.Equal(1UL, blocked.RejectedSendCount);
        Assert.Equal(1, blocked.ActivePublicationCount);
        Assert.Equal(0UL, blocked.PublicationTimeoutCount);

        time.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(0, fixture.Server.Update((_, _) => false));
        fixture.AssertPeerState(ServerReplicationPeerState.Faulted);

        var timedOut = fixture.Server.GetMetrics();
        Assert.Equal(1UL, timedOut.PublicationTimeoutCount);
        Assert.Equal(1UL, timedOut.RejectedSendCount);
        Assert.Equal(0, timedOut.ActivePublicationCount);
        Assert.Equal(0UL, blocked.PublicationTimeoutCount);

        Assert.True(fixture.Server.RemovePeer(fixture.Connection));
        Assert.Equal(1UL, fixture.Server.GetMetrics().PublicationTimeoutCount);
    }

    [Fact]
    public void Metrics_SendFailure_IsNotARejectedSend()
    {
        using var fixture = new Fixture();
        fixture.Server.CaptureCompletedState(new Tick(10));
        fixture.Connect();

        var failure = new InvalidOperationException("Sender failed.");
        Assert.Same(failure, Assert.Throws<InvalidOperationException>(
            () => fixture.Server.Update((_, _) => throw failure)));

        fixture.AssertPeerState(ServerReplicationPeerState.Faulted);
        var metrics = fixture.Server.GetMetrics();
        Assert.Equal(1UL, metrics.SendFailureCount);
        Assert.Equal(0UL, metrics.RejectedSendCount);
        Assert.Equal(0, metrics.ActiveInitialSyncCount);

        // World restore must preserve the first reason and not count twice.
        var snapshot = fixture.ServerWorld.CreateSnapshot();
        fixture.ServerWorld.RestoreSnapshot(snapshot);
        Assert.True(fixture.Server.ResetAfterWorldRestore());
        Assert.Equal(1UL, fixture.Server.GetMetrics().SendFailureCount);
        Assert.Equal(0UL, fixture.Server.GetMetrics().WorldRestoredCount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Metrics_WorldRestoredDuringSend_PreservesActualFaultReason(
        bool accepted)
    {
        using var fixture = new Fixture();
        var server = fixture.Server;
        var snapshot = fixture.ServerWorld.CreateSnapshot();

        server.CaptureCompletedState(new Tick(10));
        fixture.Connect();

        var secondPeer = new ConnectionId(2);
        Assert.True(server.TryAddPeer(secondPeer, 1));

        ConnectionId interruptedPeer = default;
        Assert.Throws<InvalidOperationException>(() => server.Update(
            (connectionId, _) =>
            {
                interruptedPeer = connectionId;
                fixture.ServerWorld.RestoreSnapshot(snapshot);
                return accepted;
            }));

        Assert.False(server.IsWorldStateCurrent);
        Assert.True(server.TryGetPeerFaultReason(interruptedPeer, out var reason));
        Assert.Equal(ReplicationPeerFaultReason.WorldRestored, reason);

        Assert.True(server.ResetAfterWorldRestore());

        Assert.True(server.TryGetPeerFaultReason(fixture.Connection, out reason));
        Assert.Equal(ReplicationPeerFaultReason.WorldRestored, reason);
        Assert.True(server.TryGetPeerFaultReason(secondPeer, out reason));
        Assert.Equal(ReplicationPeerFaultReason.WorldRestored, reason);

        var metrics = server.GetMetrics();
        Assert.Equal(0UL, metrics.SendFailureCount);
        Assert.Equal(2UL, metrics.WorldRestoredCount);
        Assert.Equal(accepted ? 0UL : 1UL, metrics.RejectedSendCount);
        Assert.Equal(0, metrics.ActiveInitialSyncCount);
        Assert.Equal(0, metrics.ActivePublicationCount);
        Assert.Equal(0L, metrics.RetainedFrameBytes);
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