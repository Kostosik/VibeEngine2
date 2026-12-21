using Engine.Networking.Connections;
using Engine.Networking.Packets;
using Engine.Tests.Application;
using Engine.Networking.Protocol;
using Engine.Networking.Sessions;
using Engine.Networking.Transport;

namespace Engine.Tests.Networking.Protocol;

public sealed class NetworkPeerProtocolIntegrationTests
{
    private static readonly NetworkProtocolIdentity Identity =
        new(1, new Guid("12345678-1234-5678-9abc-123456789abc"), 3);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Loopback_HandshakeReachesAdmissionOrDeliversRejection(
        bool compatible)
    {
        var serverEndpoint = new NetworkListenEndpoint("protocol-server", 28103);
        var clientEndpoint = new NetworkListenEndpoint("protocol-client", 28104);

        using var server = new NetworkSession(
            new LoopbackTransport(),
            new NetworkProtocolOptions(NetworkProtocolRole.Server, Identity));
        using var client = new NetworkSession(
            new LoopbackTransport(),
            new NetworkProtocolOptions(NetworkProtocolRole.Client,
                compatible ? Identity : Identity with { ApplicationProtocolVersion = 4 }));

        var serverProtocol = Assert.IsType<NetworkPeerProtocol>(server.Protocol);
        var clientProtocol = Assert.IsType<NetworkPeerProtocol>(client.Protocol);

        var serverAdmissions = new List<NetworkClientId>();
        var clientAdmissions = new List<NetworkClientId>();
        var clientRejections = new List<NetworkAdmissionReason>();
        var serverReady = 0;
        var clientReady = 0;
        server.ApplicationConnectionReady += _ => serverReady++;
        client.ApplicationConnectionReady += _ => clientReady++;

        serverProtocol.PeerAdmitted += peer => serverAdmissions.Add(peer.ClientId);
        clientProtocol.PeerAdmitted += peer => clientAdmissions.Add(peer.ClientId);
        clientProtocol.PeerRejected += (_, reason) => clientRejections.Add(reason);

        server.Start(serverEndpoint);
        client.Start(clientEndpoint);
        client.Connect(new NetworkEndpoint(serverEndpoint.Host, serverEndpoint.Port));

        for (var i = 0; i < 10; i++)
        {
            client.Update();
            server.Update();
        }

        if (compatible)
        {
            Assert.Equal(Assert.Single(serverAdmissions), Assert.Single(clientAdmissions));
            Assert.Empty(clientRejections);
            Assert.Equal(1, serverReady);
            Assert.Equal(1, clientReady);
            Assert.Single(serverProtocol.Peers);
            Assert.Single(clientProtocol.Peers);
        }
        else
        {
            Assert.Empty(serverAdmissions);
            Assert.Empty(clientAdmissions);
            Assert.Equal(0, serverReady);
            Assert.Equal(0, clientReady);
            Assert.Equal(NetworkAdmissionReason.ApplicationVersionMismatch,
                Assert.Single(clientRejections));

            Assert.Empty(server.Connections);
            Assert.Empty(client.Connections);
            Assert.Empty(serverProtocol.Peers);
            Assert.Empty(clientProtocol.Peers);
        }
    }

    [Fact]
    public void Heartbeat_RecoversAfterTemporaryPongBackpressure()
    {
        var endpoint = new NetworkEndpoint("heartbeat-budget-server", 28105);
        var serverClock = new TestClock();
        using var server = new NetworkSession(
            new LoopbackTransport(new LoopbackTransportOptions { ReceiveQueueCapacity = 1 }),
            new NetworkProtocolOptions(NetworkProtocolRole.Server, Identity), serverClock)
        {
            PollOptions = new NetworkSessionPollOptions { MaximumPacketsPerUpdate = 1 }
        };
        using var client = new NetworkSession(new LoopbackTransport(),
            new NetworkProtocolOptions(NetworkProtocolRole.Client, Identity), new TestClock());

        server.Start(new NetworkListenEndpoint(endpoint.Host, endpoint.Port));
        client.Start(new NetworkListenEndpoint("heartbeat-budget-client", 28106));
        var connection = client.Connect(endpoint);
        for (var i = 0; i < 8; i++)
        {
            client.Update();
            server.Update();
        }

        var peer = Assert.Single(server.Protocol!.Peers);
        var id = peer.ClientId;
        Assert.True(id.IsValid);
        Assert.Equal(id, Assert.Single(client.Protocol!.Peers).ClientId);

        serverClock.Advance(TimeSpan.FromSeconds(2));
        server.Update(); // Ping accepted by client transport.
        Assert.NotEqual(0UL, peer.OutstandingPing);
        var game = new NetworkPacket(new PacketId(42), NetworkChannel.Reliable, new byte[] { 1 });
        Assert.True(client.Send(connection.Id, game)); // Fill the server receive queue.
        Assert.False(client.Send(connection.Id, game));
        client.Update(); // Pong cannot be queued.
        server.Update(); // Drain the game packet.
        Assert.Equal(TimeSpan.Zero, peer.LastHeartbeatConfirmedAt);

        client.Update(); // Retry the one pending Pong.
        server.Update();
        Assert.Equal(serverClock.Elapsed, peer.LastHeartbeatConfirmedAt);
        Assert.Equal(0UL, peer.OutstandingPing);
        Assert.Equal(id, peer.ClientId);
    }

    [Fact]
    public void ReliableDeliveryTimeout_RevokesAdmissionOnce_AndReconnectUsesNewIdentity()
    {
        var endpoint = new NetworkEndpoint("delivery-budget-server", 28107);
        var transportClock = new TestClock();
        var transportOptions = new ReliableNetworkTransportOptions
        {
            MaximumFramesPerPoll = 1,
            SendWindowSize = 4,
            ReliableDeliveryTimeout = TimeSpan.FromSeconds(1)
        };
        using var server = new NetworkSession(
            new ReliableNetworkTransport(new LoopbackTransport(), transportOptions, transportClock),
            new NetworkProtocolOptions(NetworkProtocolRole.Server, Identity), new TestClock())
        {
            PollOptions = new NetworkSessionPollOptions
            {
                MaximumLifecycleEventsPerKind = 1,
                MaximumPacketsPerUpdate = 1
            }
        };
        using var client = new NetworkSession(
            new ReliableNetworkTransport(new LoopbackTransport(), transportOptions, new TestClock()),
            new NetworkProtocolOptions(NetworkProtocolRole.Client, Identity), new TestClock());

        server.Start(new NetworkListenEndpoint(endpoint.Host, endpoint.Port));
        client.Start(new NetworkListenEndpoint("delivery-budget-client", 28108));
        var connection = client.Connect(endpoint);
        var game = new NetworkPacket(new PacketId(42), NetworkChannel.Reliable, new byte[] { 1 });
        Assert.False(client.Send(connection.Id, game));
        void Pump()
        {
            for (var i = 0; i < 16; i++)
            {
                client.Update();
                server.Update();
            }
        }
        Pump();
        var protocol = server.Protocol!;
        var peer = Assert.Single(protocol.Peers);
        var id = peer.ClientId;
        Assert.True(id.IsValid);
        Assert.Equal(id, Assert.Single(client.Protocol!.Peers).ClientId);

        var left = new List<NetworkClientId>();
        var closed = new List<NetworkPeerCloseReason>();
        protocol.PeerLeft += (_, formerId) => left.Add(formerId);
        protocol.PeerClosed += (_, reason) => closed.Add(reason);
        for (var i = 0; i < 4; i++)
        {
            Assert.True(server.Send(peer.ConnectionId, game));
        }
        Assert.False(server.Send(peer.ConnectionId, game));

        // Stop pumping the receiver: its transport cannot acknowledge delivery.
        transportClock.Advance(TimeSpan.FromSeconds(1));
        server.Update();
        server.Update();
        server.Update();
        Assert.Equal(id, Assert.Single(left));
        Assert.Equal(NetworkPeerCloseReason.TransportDisconnected, Assert.Single(closed));
        Assert.Empty(protocol.Peers);
        Assert.Empty(server.Connections);
        Assert.False(protocol.TryGetConnectionId(id, out _));
        Assert.False(server.Send(peer.ConnectionId, game));

        client.Update();
        Assert.Empty(client.Protocol.Peers);
        Assert.Empty(client.Connections);
        client.Connect(endpoint);
        Pump();
        var newId = Assert.Single(protocol.Peers).ClientId;
        Assert.True(newId.IsValid);
        Assert.NotEqual(id, newId);
        Assert.Equal(newId, Assert.Single(client.Protocol.Peers).ClientId);
        Assert.Single(left);
        Assert.Single(closed);
    }
}
