using Engine.Networking.Connections;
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

        using var server = new NetworkSession(new LoopbackTransport());
        using var client = new NetworkSession(new LoopbackTransport());

        var serverProtocol = Attach(server,
            new NetworkProtocolOptions(NetworkProtocolRole.Server, Identity));
        var clientProtocol = Attach(client,
            new NetworkProtocolOptions(NetworkProtocolRole.Client,
                compatible ? Identity : Identity with { ApplicationProtocolVersion = 4 }));

        var serverAdmissions = new List<NetworkClientId>();
        var clientAdmissions = new List<NetworkClientId>();
        var clientRejections = new List<NetworkAdmissionReason>();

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
            Assert.Single(serverProtocol.Peers);
            Assert.Single(clientProtocol.Peers);
        }
        else
        {
            Assert.Empty(serverAdmissions);
            Assert.Empty(clientAdmissions);
            Assert.Equal(NetworkAdmissionReason.ApplicationVersionMismatch,
                Assert.Single(clientRejections));

            Assert.Empty(server.Connections);
            Assert.Empty(client.Connections);
            Assert.Empty(serverProtocol.Peers);
            Assert.Empty(clientProtocol.Peers);
        }
    }

    // Test-only adapter. Runtime sessions are wired to the protocol and its
    // application admission gate in the next implementation step.
    private static NetworkPeerProtocol Attach(
        NetworkSession session,
        NetworkProtocolOptions options)
    {
        var protocol = new NetworkPeerProtocol(
            options,
            session.Send,
            id => session.Disconnect(id));

        session.ConnectionAccepted += protocol.OnTransportConnected;
        session.ConnectionConnected += protocol.OnTransportConnected;
        session.ConnectionDisconnected += connection =>
            protocol.OnTransportDisconnected(connection);
        session.PacketReceived += (id, packet) =>
            protocol.HandleControlPacket(id, packet);

        return protocol;
    }
}
