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
}
