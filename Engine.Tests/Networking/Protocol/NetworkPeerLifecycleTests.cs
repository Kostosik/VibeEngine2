using Engine.Networking.Connections;
using Engine.Networking.Packets;
using Engine.Networking.Protocol;
using Engine.Networking.Sessions;
using Engine.Networking.Transport;
using Engine.Tests.Application;

namespace Engine.Tests.Networking.Protocol;

public sealed class NetworkPeerLifecycleTests
{
    private static readonly NetworkProtocolIdentity Identity =
        new(1, new Guid("12345678-1234-5678-9abc-123456789abc"), 3);

    private static readonly NetworkPacket GamePacket =
        new(new PacketId(75), NetworkChannel.Reliable, new byte[] { 1 });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HandshakeTimeout_RemovesSilentPeerOrUnconfirmedReservation(
        bool awaitingConfirmation)
    {
        var clock = new TestClock();
        using var server = Create(new LoopbackTransport(), NetworkProtocolRole.Server, clock);
        using var rawClient = new NetworkSession(new LoopbackTransport());
        var endpoint = new NetworkListenEndpoint("lifecycle-raw-server", 28121);
        server.Start(endpoint);
        rawClient.Start(new NetworkListenEndpoint("lifecycle-raw-client", 28122));

        var connection = rawClient.Connect(new NetworkEndpoint(endpoint.Host, endpoint.Port));
        rawClient.Update();
        server.Update();

        var peer = Assert.Single(server.Protocol!.Peers);
        var hello = ProtocolMessageSerializer.CreatePacket(
            new ProtocolMessage.ClientHello(Identity, default));

        if (awaitingConfirmation)
        {
            Assert.True(rawClient.Send(connection.Id, hello));
            server.Update();
            Assert.Equal(NetworkPeerState.AwaitingConfirmation, peer.State);
            Assert.True(peer.ReservedClientId.IsValid);
        }
        else
        {
            Assert.Equal(NetworkPeerState.Negotiating, peer.State);
        }

        var closures = new List<NetworkPeerCloseReason>();
        server.Protocol.PeerClosed += (_, reason) => closures.Add(reason);

        clock.Advance(TimeSpan.FromSeconds(9));
        if (awaitingConfirmation)
        {
            // Retrying Hello must not move the original deadline.
            Assert.True(rawClient.Send(connection.Id, hello));
        }
        server.Update();
        Assert.Single(server.Protocol.Peers);

        clock.Advance(TimeSpan.FromSeconds(1));
        server.Update();

        Assert.Equal(NetworkPeerCloseReason.HandshakeTimeout, Assert.Single(closures));
        Assert.Equal(NetworkPeerState.Closed, peer.State);
        Assert.False(peer.ReservedClientId.IsValid);
        Assert.Empty(server.Connections);
        Assert.Empty(server.Protocol.Peers);

        rawClient.Update();
        Assert.Empty(rawClient.Connections);
    }

    [Fact]
    public void Heartbeat_MatchingPongUpdatesRoundTripTime()
    {
        using var pair = new Pair();

        var peer = pair.ServerPeer;

        Assert.Null(peer.RoundTripTime);

        pair.ServerClock.Advance(
            TimeSpan.FromSeconds(2));

        pair.Server.Update();

        var sequence = peer.OutstandingPing;

        Assert.NotEqual(0UL, sequence);
        Assert.Null(peer.RoundTripTime);

        pair.ServerClock.Advance(
            TimeSpan.FromMilliseconds(100));

        pair.Client.Update();
        pair.Server.Update();

        Assert.Equal(
            TimeSpan.FromMilliseconds(100),
            peer.RoundTripTime);

        Assert.Equal(0UL, peer.OutstandingPing);

        // A duplicate Pong must not replace the measurement.

        pair.ServerClock.Advance(
            TimeSpan.FromMilliseconds(50));

        Assert.True(
            pair.ClientTransport.Send(
                pair.ClientPeer.ConnectionId,
                ProtocolMessageSerializer.CreatePacket(
                    new ProtocolMessage.Pong(sequence))));

        pair.Server.Update();

        Assert.Equal(
            TimeSpan.FromMilliseconds(100),
            peer.RoundTripTime);

        // A new measurement replaces the previous one.

        pair.ServerClock.Advance(
            TimeSpan.FromSeconds(2));

        pair.Server.Update();

        Assert.NotEqual(0UL, peer.OutstandingPing);

        pair.ServerClock.Advance(
            TimeSpan.FromMilliseconds(150));

        pair.Client.Update();
        pair.Server.Update();

        Assert.Equal(
            TimeSpan.FromMilliseconds(150),
            peer.RoundTripTime);

        // Disconnect invalidates the measurement.

        Assert.True(
            pair.Server.Disconnect(peer.ConnectionId));

        Assert.Null(peer.RoundTripTime);
    }

    [Fact]
    public void Heartbeat_MatchingPongsKeepBothAdmittedBeyondTimeout()
    {
        using var pair = new Pair();
        var clientId = pair.ServerPeer.ClientId;

        for (var i = 0; i < 8; i++)
        {
            pair.ServerClock.Advance(TimeSpan.FromSeconds(2));
            pair.ClientClock.Advance(TimeSpan.FromSeconds(2));
            pair.Pump();

            Assert.Equal(clientId, pair.ServerPeer.ClientId);
            Assert.Equal(clientId, pair.ClientPeer.ClientId);
            Assert.Equal(0UL, pair.ServerPeer.OutstandingPing);
            Assert.Equal(0UL, pair.ClientPeer.OutstandingPing);
        }

        Assert.True(pair.ServerPeer.NextPingSequence > 1);
        Assert.True(pair.ClientPeer.NextPingSequence > 1);
    }

    [Fact]
    public void Heartbeat_UnmatchedPongAndGameTrafficDoNotExtendDeadline()
    {
        using var pair = new Pair();
        var peer = pair.ServerPeer;
        var closed = new List<NetworkPeerCloseReason>();
        pair.Server.Protocol!.PeerClosed += (_, reason) => closed.Add(reason);

        pair.ServerClock.Advance(TimeSpan.FromSeconds(2));
        pair.Server.Update();
        Assert.NotEqual(0UL, peer.OutstandingPing);

        // Simulate a non-compliant peer. Do not pump the actual client,
        // which would otherwise reply with a valid Pong.
        Assert.True(pair.ClientTransport.Send(pair.ClientPeer.ConnectionId,
            ProtocolMessageSerializer.CreatePacket(
                new ProtocolMessage.Pong(peer.OutstandingPing + 1))));
        Assert.True(pair.ClientTransport.Send(pair.ClientPeer.ConnectionId, GamePacket));
        pair.Server.Update();
        Assert.True(peer.ClientId.IsValid);
        Assert.Null(peer.RoundTripTime);
        pair.ServerClock.Advance(TimeSpan.FromSeconds(8));
        pair.Server.Update();

        Assert.Equal(NetworkPeerCloseReason.HeartbeatTimeout, Assert.Single(closed));
        Assert.False(peer.ClientId.IsValid);
        Assert.Empty(pair.Server.Protocol.Peers);
        pair.Client.Update();
        Assert.Empty(pair.Client.Protocol!.Peers);
    }

    [Fact]
    public void Heartbeat_FailedSendStillExpiresPeer()
    {
        var clock = new TestClock();
        NetworkClientId reserved = default;
        var disconnected = new List<ConnectionId>();
        var protocol = new NetworkPeerProtocol(
            new NetworkProtocolOptions(NetworkProtocolRole.Server, Identity),
            (_, packet) =>
            {
                var message = ProtocolMessageSerializer.ReadPacket(packet);
                if (message is ProtocolMessage.AdmissionAccepted accepted)
                {
                    reserved = accepted.ClientId;
                }

                return message is not ProtocolMessage.Ping;
            },
            disconnected.Add,
            clock);

        var connection = new NetworkConnection(
            new ConnectionId(1),
            new NetworkEndpoint("127.0.0.1", 10000),
            NetworkConnectionDirection.Inbound)
        {
            State = NetworkConnectionState.Connected
        };

        protocol.OnTransportConnected(connection);
        protocol.HandleControlPacket(connection.Id,
            ProtocolMessageSerializer.CreatePacket(
                new ProtocolMessage.ClientHello(Identity, default)));
        protocol.HandleControlPacket(connection.Id,
            ProtocolMessageSerializer.CreatePacket(
                new ProtocolMessage.AdmissionAck(reserved)));

        var peer = Assert.Single(protocol.Peers);
        clock.Advance(TimeSpan.FromSeconds(2));
        protocol.Update();
        Assert.Equal(0UL, peer.OutstandingPing);
        Assert.True(peer.ClientId.IsValid);
        Assert.Null(peer.RoundTripTime);
        clock.Advance(TimeSpan.FromSeconds(8));
        protocol.Update();
        Assert.Equal(NetworkPeerCloseReason.HeartbeatTimeout, peer.CloseReason);
        Assert.Equal(connection.Id, Assert.Single(disconnected));
        Assert.Empty(protocol.Peers);
    }

    [Fact]
    public void GracefulDisconnect_SendExceptionStillRevokesAndClosesPeer()
    {
        NetworkClientId reserved = default;
        var disconnected = new List<ConnectionId>();
        var protocol = new NetworkPeerProtocol(
            new NetworkProtocolOptions(NetworkProtocolRole.Server, Identity),
            (_, packet) =>
            {
                var message = ProtocolMessageSerializer.ReadPacket(packet);
                if (message is ProtocolMessage.AdmissionAccepted accepted)
                {
                    reserved = accepted.ClientId;
                }

                if (message is ProtocolMessage.Close)
                {
                    throw new IOException("Simulated transport failure.");
                }

                return true;
            },
            disconnected.Add,
            new TestClock());

        var connection = new NetworkConnection(
            new ConnectionId(1),
            new NetworkEndpoint("127.0.0.1", 10000),
            NetworkConnectionDirection.Inbound)
        {
            State = NetworkConnectionState.Connected
        };

        protocol.OnTransportConnected(connection);
        protocol.HandleControlPacket(connection.Id,
            ProtocolMessageSerializer.CreatePacket(
                new ProtocolMessage.ClientHello(Identity, default)));
        protocol.HandleControlPacket(connection.Id,
            ProtocolMessageSerializer.CreatePacket(
                new ProtocolMessage.AdmissionAck(reserved)));

        var left = new List<NetworkClientId>();
        var closed = new List<NetworkPeerCloseReason>();
        protocol.PeerLeft += (_, id) => left.Add(id);
        protocol.PeerClosed += (_, reason) => closed.Add(reason);

        Assert.Throws<IOException>(() => protocol.RequestDisconnect(connection.Id));

        Assert.Equal(reserved, Assert.Single(left));
        Assert.Equal(NetworkPeerCloseReason.LocalDisconnect, Assert.Single(closed));
        Assert.Equal(connection.Id, Assert.Single(disconnected));
        Assert.False(protocol.TryGetConnectionId(reserved, out _));
        Assert.Empty(protocol.Peers);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GracefulDisconnect_RevokesImmediatelyAndCompletesAfterAcknowledgment(
        bool simultaneous)
    {
        using var pair = new Pair();
        var clientPeer = pair.ClientPeer;
        var serverPeer = pair.ServerPeer;
        var clientLeft = new List<NetworkClientId>();
        var serverLeft = new List<NetworkClientId>();
        var clientClosed = new List<NetworkPeerCloseReason>();
        var serverClosed = new List<NetworkPeerCloseReason>();
        pair.Client.Protocol!.PeerLeft += (_, id) => clientLeft.Add(id);
        pair.Server.Protocol!.PeerLeft += (_, id) => serverLeft.Add(id);
        pair.Client.Protocol.PeerClosed += (_, reason) => clientClosed.Add(reason);
        pair.Server.Protocol.PeerClosed += (_, reason) => serverClosed.Add(reason);
        var id = clientPeer.ClientId;

        Assert.True(pair.Client.Disconnect(clientPeer.ConnectionId));
        Assert.False(pair.Client.Disconnect(clientPeer.ConnectionId));
        Assert.Equal(NetworkPeerState.Closing, clientPeer.State);
        Assert.Equal(NetworkConnectionState.Connected, clientPeer.Connection.State);
        Assert.False(pair.Client.Send(clientPeer.ConnectionId, GamePacket));
        Assert.Equal(id, Assert.Single(clientLeft));
        Assert.Empty(clientClosed);

        if (simultaneous)
        {
            Assert.True(pair.Server.Disconnect(serverPeer.ConnectionId));
        }

        pair.Server.Update();
        Assert.Equal(NetworkPeerState.Closing, serverPeer.State);
        Assert.Equal(NetworkConnectionState.Connected, serverPeer.Connection.State);
        Assert.Equal(id, Assert.Single(serverLeft));
        Assert.False(pair.Server.Send(serverPeer.ConnectionId, GamePacket));
        Assert.Equal(NetworkPeerCloseReason.LocalDisconnect, serverPeer.RemoteCloseReason);

        pair.Pump();
        Assert.Empty(pair.Server.Connections);
        Assert.Empty(pair.Client.Connections);
        Assert.Empty(pair.Server.Protocol.Peers);
        Assert.Empty(pair.Client.Protocol.Peers);
        Assert.Equal(NetworkPeerCloseReason.LocalDisconnect, Assert.Single(clientClosed));
        Assert.Equal(simultaneous
            ? NetworkPeerCloseReason.LocalDisconnect
            : NetworkPeerCloseReason.RemoteDisconnect, Assert.Single(serverClosed));
    }

    [Fact]
    public void GracefulDisconnect_MissingAckForcesClosureAtDeadline()
    {
        using var pair = new Pair();
        var peer = pair.ServerPeer;
        var closures = new List<NetworkPeerCloseReason>();
        pair.Server.Protocol!.PeerClosed += (_, reason) => closures.Add(reason);

        Assert.True(pair.Server.Disconnect(peer.ConnectionId));
        pair.ServerClock.Advance(TimeSpan.FromSeconds(1));
        pair.Server.Update();
        Assert.Equal(NetworkPeerState.Closing, peer.State);

        pair.ServerClock.Advance(TimeSpan.FromSeconds(1));
        pair.Server.Update();
        Assert.Empty(pair.Server.Connections);
        Assert.Empty(pair.Server.Protocol.Peers);
        Assert.Equal(NetworkPeerCloseReason.LocalDisconnect, Assert.Single(closures));
    }

    [Fact]
    public void AdmissionRejection_WithoutAckDoesNotRetainPeer()
    {
        var clock = new TestClock();
        using var server = Create(new LoopbackTransport(), NetworkProtocolRole.Server, clock);
        using var rawClient = new NetworkSession(new LoopbackTransport());
        var endpoint = new NetworkListenEndpoint("reject-timeout-server", 28123);
        server.Start(endpoint);
        rawClient.Start(new NetworkListenEndpoint("reject-timeout-client", 28124));

        var connection = rawClient.Connect(new NetworkEndpoint(endpoint.Host, endpoint.Port));
        rawClient.Update();
        server.Update();

        Assert.True(rawClient.Send(connection.Id, ProtocolMessageSerializer.CreatePacket(
            new ProtocolMessage.ClientHello(Identity with { ApplicationProtocolVersion = 9 }, default))));
        server.Update();
        var peer = Assert.Single(server.Protocol!.Peers);
        Assert.Equal(NetworkPeerState.Closing, peer.State);
        Assert.Equal(NetworkAdmissionReason.ApplicationVersionMismatch, peer.AdmissionReason);

        clock.Advance(TimeSpan.FromSeconds(2));
        server.Update();
        Assert.Equal(NetworkPeerState.Closed, peer.State);
        Assert.Equal(NetworkPeerCloseReason.AdmissionRejected, peer.CloseReason);
        Assert.Empty(server.Protocol.Peers);
        Assert.Empty(server.Connections);
    }

    [Fact]
    public void UnexpectedTransportDisconnect_RemovesIdentityOnce()
    {
        using var pair = new Pair();
        var peer = pair.ServerPeer;
        var left = new List<NetworkClientId>();
        var closed = new List<NetworkPeerCloseReason>();
        pair.Server.Protocol!.PeerLeft += (_, id) => left.Add(id);
        pair.Server.Protocol.PeerClosed += (_, reason) => closed.Add(reason);
        var formerId = peer.ClientId;

        pair.ClientTransport.Disconnect(pair.ClientPeer.ConnectionId);
        pair.Server.Update();
        pair.Server.Update();

        Assert.Equal(formerId, Assert.Single(left));
        Assert.Equal(NetworkPeerCloseReason.TransportDisconnected, Assert.Single(closed));
        Assert.False(pair.Server.Protocol.TryGetConnectionId(formerId, out _));
        Assert.Empty(pair.Server.Protocol.Peers);
    }

    private static NetworkSession Create(
        INetworkTransport transport,
        NetworkProtocolRole role,
        TestClock clock) =>
        new(transport, new NetworkProtocolOptions(role, Identity), clock);

    private sealed class Pair : IDisposable
    {
        public Pair()
        {
            Server = Create(new LoopbackTransport(), NetworkProtocolRole.Server, ServerClock);
            Client = Create(ClientTransport, NetworkProtocolRole.Client, ClientClock);

            var endpoint = new NetworkListenEndpoint("lifecycle-server", 28125);
            Server.Start(endpoint);
            Client.Start(new NetworkListenEndpoint("lifecycle-client", 28126));
            Client.Connect(new NetworkEndpoint(endpoint.Host, endpoint.Port));
            Pump();

            ServerPeer = Assert.Single(Server.Protocol!.Peers);
            ClientPeer = Assert.Single(Client.Protocol!.Peers);
            Assert.Equal(NetworkPeerState.Admitted, ServerPeer.State);
            Assert.Equal(NetworkPeerState.Admitted, ClientPeer.State);
        }

        public TestClock ServerClock { get; } = new();
        public TestClock ClientClock { get; } = new();
        public LoopbackTransport ClientTransport { get; } = new();
        public NetworkSession Server { get; }
        public NetworkSession Client { get; }
        public NetworkPeer ServerPeer { get; }
        public NetworkPeer ClientPeer { get; }

        public void Pump()
        {
            for (var i = 0; i < 8; i++)
            {
                Client.Update();
                Server.Update();
            }
        }

        public void Dispose()
        {
            Client.Dispose();
            Server.Dispose();
        }
    }
}
