using System.Diagnostics;
using Engine.Core.Time;
using Engine.ECS;
using Engine.Networking.Connections;
using Engine.Networking.Protocol;
using Engine.Networking.Replication;
using Engine.Networking.Sessions;
using Engine.Networking.Transport;
using Engine.Serialization.Binary;

namespace Engine.Tests.Networking.Replication;

public sealed class ReplicationStreamUdpTests
{
    [Fact]
    public void ReplicationStream_TransfersLifecycle_OverUdp()
    {
        var identity = new NetworkProtocolIdentity(
            1,
            new Guid("12345678-1234-5678-9abc-123456789abc"),
            3);

        using var serverSession = new NetworkSession(
            new ReliableNetworkTransport(
                new UdpTransport()),
            new NetworkProtocolOptions(
                NetworkProtocolRole.Server,
                identity));

        using var clientSession = new NetworkSession(
            new ReliableNetworkTransport(
                new UdpTransport()),
            new NetworkProtocolOptions(
                NetworkProtocolRole.Client,
                identity));

        using var serverWorld = new World();
        using var clientWorld = new World();

        var serverMap = new NetworkEntityMap(serverWorld);
        var clientMap = new NetworkEntityMap(clientWorld);

        var serverStateService =
            new ReplicationStateService(CreateRegistry());

        var clientStateService =
            new ReplicationStateService(CreateRegistry());

        using var serverReplication =
            new ServerReplicationService(
                serverWorld,
                serverMap,
                serverStateService,
                SerializationContext.Default);

        using var clientReplication =
            new ClientReplicationService(
                clientWorld,
                clientMap,
                new ReplicationEntityService(
                    clientStateService),
                SerializationContext.Default);

        using var serverChannel =
            new ServerReplicationChannel(
                serverSession,
                serverReplication,
                _ => 1UL);

        using var clientChannel =
            new ClientReplicationChannel(
                clientSession,
                clientReplication);

        serverSession.ApplicationConnectionReady += connection =>
        {
            Assert.True(
                serverChannel.TryRegisterPeer(
                    connection.Id));
        };

        clientSession.ApplicationConnectionReady += connection =>
        {
            Assert.True(
                clientChannel.TryBindAuthority(
                    connection.Id));
        };

        var serverEndpoint = new NetworkEndpoint(
            "127.0.0.1",
            32100);

        var clientEndpoint = new NetworkEndpoint(
            "127.0.0.1",
            32101);

        var networkId = new NetworkEntityId(200);

        var serverEntity = serverWorld.CreateEntity();

        serverWorld.Add(
            serverEntity,
            new NetworkIdentity(networkId));

        serverWorld.Add(
            serverEntity,
            new TestComponent
            {
                Value = 10
            });

        serverMap.Register(
            serverEntity,
            networkId);

        serverReplication.CaptureCompletedState(
            new Tick(1));

        serverSession.Start(serverEndpoint);
        clientSession.Start(clientEndpoint);

        var clientConnection =
            clientSession.Connect(serverEndpoint);

        void Pump()
        {
            serverSession.Update();
            serverChannel.Update();

            clientSession.Update();
            clientChannel.Update();
        }

        // Initial snapshot and confirmation.
        WaitUntil(
            Pump,
            () =>
            {
                var peer = serverSession.Protocol!
                    .Peers.FirstOrDefault();

                return clientReplication.IsReady &&
                    peer is not null &&
                    serverReplication.TryGetPeerState(
                        peer.ConnectionId,
                        out var state) &&
                    state == ServerReplicationPeerState.Ready;
            });

        var serverConnection =
            Assert.Single(serverSession.Connections);

        Assert.True(
            clientMap.TryGetEntity(
                networkId,
                out var clientEntity));

        Assert.Equal(
            10,
            clientWorld.GetReadOnly<TestComponent>(
                clientEntity).Value);

        // Publish updated authoritative state.
        serverWorld.Get<TestComponent>(
            serverEntity).Value = 20;

        serverReplication.CaptureCompletedState(
            new Tick(2));

        WaitUntil(
            Pump,
            () => clientReplication.LastServerTick.Value >= 2);

        Assert.Equal(
            20,
            clientWorld.GetReadOnly<TestComponent>(
                clientEntity).Value);

        // Despawn is derived from the captured frame.
        serverMap.Unregister(serverEntity);
        serverWorld.DestroyEntity(serverEntity);

        serverReplication.CaptureCompletedState(
            new Tick(3));

        WaitUntil(
            Pump,
            () => clientReplication.LastServerTick.Value >= 3);

        Assert.False(
            clientWorld.Exists(clientEntity));

        Assert.False(
            clientMap.TryGetEntity(
                networkId,
                out _));

        Assert.Equal(
            0,
            clientReplication.ReplicaCount);

        Assert.True(clientReplication.IsReady);

        // The lifecycle must complete without reconnecting.
        Assert.Equal(
            clientConnection.Id,
            Assert.Single(clientSession.Connections).Id);

        Assert.Equal(
            serverConnection.Id,
            Assert.Single(serverSession.Connections).Id);
    }

    private static void WaitUntil(
        Action pump,
        Func<bool> condition)
    {
        var startedAt = Stopwatch.GetTimestamp();

        while (Stopwatch.GetElapsedTime(startedAt) <
               TimeSpan.FromSeconds(5))
        {
            pump();

            if (condition())
            {
                return;
            }

            Thread.Sleep(2);
        }

        throw new Xunit.Sdk.XunitException(
            "Timed out waiting for UDP replication.");
    }

    private static ReplicatedComponentRegistry CreateRegistry()
    {
        var registry =
            new ReplicatedComponentRegistry();

        registry.Register(
            "test.component",
            new TestComponentSerializer());

        return registry;
    }

    private struct TestComponent
    {
        public int Value { get; set; }
    }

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
            return new TestComponent
            {
                Value = reader.ReadInt32()
            };
        }
    }
}