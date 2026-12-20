using Engine.Networking.Connections;
using Engine.Networking.Packets;
using Engine.Networking.Protocol;
using Engine.Networking.Sessions;
using Engine.Networking.Transport;

namespace Engine.Tests.Networking.Protocol;

public sealed class NetworkSessionAdmissionTests
{
    private static readonly NetworkProtocolIdentity Identity =
        new(1, new Guid("12345678-1234-5678-9abc-123456789abc"), 3);

    private static readonly NetworkPacket GamePacket =
        new(new PacketId(71), NetworkChannel.Reliable, new byte[] { 42 });

    [Fact]
    public void ProtocolSession_BlocksRawIncomingAndOutgoingUntilAdmission()
    {
        var serverEndpoint = new NetworkListenEndpoint("admission-gate-server", 28111);
        var clientEndpoint = new NetworkListenEndpoint("admission-gate-client", 28112);
        var serverTransport = new LoopbackTransport();
        var clientTransport = new LoopbackTransport();

        using var server = Create(serverTransport, NetworkProtocolRole.Server);
        using var client = Create(clientTransport, NetworkProtocolRole.Client);

        var serverPackets = new List<NetworkPacket>();
        var clientPackets = new List<NetworkPacket>();
        var serverEvents = new List<string>();
        var clientEvents = new List<string>();

        server.PacketReceived += (_, packet) => serverPackets.Add(packet);
        client.PacketReceived += (_, packet) => clientPackets.Add(packet);

        server.ConnectionAccepted += connection =>
        {
            serverEvents.Add("connected");
            Assert.False(server.Send(connection.Id, GamePacket));
        };

        client.ConnectionConnected += connection =>
        {
            clientEvents.Add("connected");
            Assert.False(client.Send(connection.Id, GamePacket));
        };

        server.Protocol!.PeerAdmitted += _ => serverEvents.Add("admitted");
        client.Protocol!.PeerAdmitted += _ => clientEvents.Add("admitted");

        server.ApplicationConnectionReady += connection =>
        {
            Assert.True(server.Protocol.TryGetClientId(connection.Id, out _));
            serverEvents.Add("ready");
        };

        client.ApplicationConnectionReady += connection =>
        {
            Assert.True(client.Protocol.TryGetClientId(connection.Id, out _));
            clientEvents.Add("ready");
        };

        server.Start(serverEndpoint);
        client.Start(clientEndpoint);

        var outbound = client.Connect(
            new NetworkEndpoint(serverEndpoint.Host, serverEndpoint.Port));

        Assert.False(client.Send(outbound.Id, GamePacket));
        server.Update();

        var inbound = Assert.Single(server.Connections);
        Assert.Equal(NetworkConnectionState.Connected, inbound.State);
        Assert.False(server.Send(inbound.Id, GamePacket));

        Assert.Throws<InvalidOperationException>(() =>
            server.TryReceive(out _, out _));

        // Direct transport injection simulates a peer that does not enforce
        // its outgoing admission gate. Neither handler may receive these.
        Assert.True(clientTransport.Send(outbound.Id, GamePacket));
        Assert.True(serverTransport.Send(inbound.Id, GamePacket));

        server.Update();
        client.Update(); // Outbound connected, ClientHello sent.

        Assert.Empty(serverPackets);
        Assert.Empty(clientPackets);
        Assert.False(client.Send(outbound.Id, GamePacket));

        server.Update(); // Server reserves identity, waiting for acknowledgment.
        Assert.Equal(NetworkPeerState.AwaitingConfirmation,
            Assert.Single(server.Protocol.Peers).State);
        Assert.False(server.Send(inbound.Id, GamePacket));

        client.Update(); // Client acknowledges before publishing admission.
        Assert.True(client.Protocol.TryGetClientId(outbound.Id, out var clientId));
        Assert.False(server.Protocol.TryGetClientId(inbound.Id, out _));

        // Game packet following the reliable admission acknowledgment is valid.
        Assert.True(client.Send(outbound.Id, GamePacket));
        server.Update();

        Assert.True(server.Protocol.TryGetClientId(inbound.Id, out var confirmedId));
        Assert.Equal(clientId, confirmedId);
        Assert.Equal(GamePacket.Id, Assert.Single(serverPackets).Id);
        Assert.Empty(clientPackets);

        Assert.True(server.Send(inbound.Id, GamePacket));
        Assert.False(server.Send(inbound.Id,
            ProtocolMessageSerializer.CreatePacket(new ProtocolMessage.CloseAck())));
        Assert.False(client.Send(outbound.Id,
            ProtocolMessageSerializer.CreatePacket(new ProtocolMessage.CloseAck())));

        client.Update();
        Assert.Equal(GamePacket.Id, Assert.Single(clientPackets).Id);
        Assert.Equal(new[] { "connected", "admitted", "ready" }, serverEvents);
        Assert.Equal(new[] { "connected", "admitted", "ready" }, clientEvents);
    }

    [Fact]
    public void RawSession_KeepsReservedPacketIdAndDirectReceiveAvailable()
    {
        using var server = new NetworkSession(new LoopbackTransport());
        using var client = new NetworkSession(new LoopbackTransport());

        var endpoint = new NetworkListenEndpoint("legacy-gate-server", 28113);
        server.Start(endpoint);
        client.Start(new NetworkListenEndpoint("legacy-gate-client", 28114));

        var ready = 0;
        server.ApplicationConnectionReady += _ => ready++;

        var connection = client.Connect(new NetworkEndpoint(endpoint.Host, endpoint.Port));
        server.Update();
        client.Update();

        Assert.Null(server.Protocol);
        Assert.Equal(1, ready);

        var controlId = ProtocolMessageSerializer.ControlPacketId;
        var packet = new NetworkPacket(controlId, NetworkChannel.Reliable, new byte[] { 1 });

        Assert.True(client.Send(connection.Id, packet));
        Assert.True(server.TryReceive(out _, out var received));
        Assert.Equal(controlId, received.Id);
    }

    [Fact]
    public void ProtocolSession_RequiresReliableTransportAndRejectsServerConnect()
    {
        using var udp = new UdpTransport();
        Assert.Throws<ArgumentException>(() =>
            Create(udp, NetworkProtocolRole.Client));

        using var server = Create(new LoopbackTransport(), NetworkProtocolRole.Server);
        server.Start(new NetworkListenEndpoint("role-gate-server", 28115));

        Assert.Throws<InvalidOperationException>(() =>
            server.Connect(new NetworkEndpoint("client", 28116)));
    }

    [Fact]
    public void ProtocolSession_StopRevokesAdmissionAndReconnectUsesNewIdentity()
    {
        var serverEndpoint = new NetworkListenEndpoint("restart-gate-server", 28117);
        var clientEndpoint = new NetworkListenEndpoint("restart-gate-client", 28118);

        using var server = Create(new LoopbackTransport(), NetworkProtocolRole.Server);
        using var client = Create(new LoopbackTransport(), NetworkProtocolRole.Client);

        server.Start(serverEndpoint);
        client.Start(clientEndpoint);
        var remote = new NetworkEndpoint(serverEndpoint.Host, serverEndpoint.Port);

        client.Connect(remote);
        Pump(server, client);
        var peer = Assert.Single(server.Protocol!.Peers);
        var oldId = peer.ClientId;
        Assert.True(oldId.IsValid);

        var left = new List<NetworkClientId>();
        var closed = new List<NetworkPeerCloseReason>();
        server.Protocol.PeerLeft += (_, id) => left.Add(id);
        server.Protocol.PeerClosed += (_, reason) => closed.Add(reason);

        server.Stop();
        client.Update();

        Assert.Empty(server.Protocol.Peers);
        Assert.Empty(client.Protocol!.Peers);
        Assert.Equal(oldId, Assert.Single(left));
        Assert.Equal(NetworkPeerCloseReason.SessionStopped, Assert.Single(closed));

        server.Start(serverEndpoint);
        client.Connect(remote);
        Pump(server, client);
        Assert.True(Assert.Single(server.Protocol.Peers).ClientId.Value > oldId.Value);
    }

    private static NetworkSession Create(
        INetworkTransport transport,
        NetworkProtocolRole role) =>
        new(transport, new NetworkProtocolOptions(role, Identity));

    private static void Pump(NetworkSession server, NetworkSession client)
    {
        for (var i = 0; i < 10; i++)
        {
            client.Update();
            server.Update();
        }
    }
}
