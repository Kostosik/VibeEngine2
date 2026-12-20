using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Engine.Hosting.Server.WebSockets;
using Engine.Networking.Connections;
using Engine.Networking.Packets;
using Engine.Networking.Protocol;
using Engine.Networking.Sessions;
using Engine.Networking.Transport;
using Engine.Tests.Application;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;

namespace Engine.Tests.Networking.Protocol;

public sealed class NetworkPeerRealTransportTests
{
    private static readonly NetworkProtocolIdentity Identity =
        new(1, new Guid("12345678-1234-5678-9abc-123456789abc"), 3);

    private static readonly NetworkPacket EarlyPacket =
        new(new PacketId(75), NetworkChannel.Reliable, new byte[] { 1 });

    private static readonly NetworkPacket GamePacket =
        new(new PacketId(76), NetworkChannel.Reliable, new byte[] { 2, 3, 4 });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Admission_GatesTrafficAndAllowsGracefulDisconnectAndReconnect(
        bool webSocket) =>
        RunAsync(webSocket, ServerOptions(), ClientOptions(), async pair =>
        {
            var serverProtocol = pair.Server.Protocol!;
            var clientProtocol = pair.Client.Protocol!;
            var serverIds = new List<NetworkClientId>();
            var clientIds = new List<NetworkClientId>();
            var serverLeft = new List<NetworkClientId>();
            var clientLeft = new List<NetworkClientId>();
            var serverClosed = new List<NetworkPeerCloseReason>();
            var clientClosed = new List<NetworkPeerCloseReason>();
            var receivedByServer = new List<NetworkPacket>();
            var receivedByClient = new List<NetworkPacket>();

            serverProtocol.PeerAdmitted += peer => serverIds.Add(peer.ClientId);
            clientProtocol.PeerAdmitted += peer => clientIds.Add(peer.ClientId);
            serverProtocol.PeerLeft += (_, id) => serverLeft.Add(id);
            clientProtocol.PeerLeft += (_, id) => clientLeft.Add(id);
            serverProtocol.PeerClosed += (_, reason) => serverClosed.Add(reason);
            clientProtocol.PeerClosed += (_, reason) => clientClosed.Add(reason);
            pair.Server.PacketReceived += (_, packet) => receivedByServer.Add(packet);
            pair.Client.PacketReceived += (_, packet) => receivedByClient.Add(packet);

            // Bypass the public send gate on each end to verify the receiving
            // session also discards unsolicited application traffic.
            pair.Server.ConnectionAccepted += connection =>
            {
                Assert.False(pair.Server.Send(connection.Id, EarlyPacket));
                Assert.True(pair.ServerTransport.Send(connection.Id, EarlyPacket));
            };
            pair.Client.ConnectionConnected += connection =>
            {
                Assert.False(pair.Client.Send(connection.Id, EarlyPacket));
                Assert.True(pair.ClientTransport.Send(connection.Id, EarlyPacket));
            };

            // The first application message follows the admission control
            // message on the same reliable ordered channel.
            pair.Server.ApplicationConnectionReady += connection =>
                Assert.True(pair.Server.Send(connection.Id, GamePacket));
            pair.Client.ApplicationConnectionReady += connection =>
                Assert.True(pair.Client.Send(connection.Id, GamePacket));

            for (var i = 0; i < 2; i++)
            {
                var connection = pair.Client.Connect(pair.Endpoint);
                Assert.False(clientProtocol.TryGetClientId(connection.Id, out _));

                await pair.WaitForAsync(() =>
                    serverIds.Count == i + 1 && clientIds.Count == i + 1 &&
                    receivedByServer.Count >= i + 1 &&
                    receivedByClient.Count >= i + 1, "admission and game packets");

                var serverPeer = Assert.Single(serverProtocol.Peers);
                var clientPeer = Assert.Single(clientProtocol.Peers);
                var id = serverPeer.ClientId;
                Assert.True(id.IsValid);
                Assert.Equal(id, clientPeer.ClientId);
                Assert.Equal(id, serverIds[i]);
                Assert.Equal(id, clientIds[i]);
                Assert.True(serverProtocol.TryGetConnectionId(id, out var serverConnection));
                Assert.Equal(serverPeer.ConnectionId, serverConnection);

                Assert.Equal(i + 1, receivedByServer.Count);
                Assert.Equal(i + 1, receivedByClient.Count);
                AssertGamePacket(receivedByServer[i]);
                AssertGamePacket(receivedByClient[i]);

                Assert.True(pair.Client.Disconnect(connection.Id));
                Assert.False(clientProtocol.TryGetClientId(connection.Id, out _));
                Assert.False(pair.Client.Send(connection.Id, GamePacket));

                await pair.WaitForAsync(() =>
                    pair.Server.Connections.Count == 0 &&
                    pair.Client.Connections.Count == 0, "graceful disconnect");

                Assert.Empty(serverProtocol.Peers);
                Assert.Empty(clientProtocol.Peers);
                Assert.False(serverProtocol.TryGetConnectionId(id, out _));
                Assert.Equal(id, serverLeft[i]);
                Assert.Equal(id, clientLeft[i]);
                Assert.Equal(NetworkPeerCloseReason.RemoteDisconnect, serverClosed[i]);
                Assert.Equal(NetworkPeerCloseReason.LocalDisconnect, clientClosed[i]);
                Assert.Equal(NetworkPeerCloseReason.LocalDisconnect, serverPeer.RemoteCloseReason);
            }

            Assert.NotEqual(serverIds[0], serverIds[1]);
            Assert.Equal(serverIds, serverLeft);
            Assert.Equal(clientIds, clientLeft);
            Assert.Equal(2, serverClosed.Count);
            Assert.Equal(2, clientClosed.Count);
        });

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public Task Rejection_DeliversReasonWithoutAdmissionOrApplicationTraffic(
        bool webSocket, bool policyDenial)
    {
        var reason = policyDenial
            ? NetworkAdmissionReason.AdmissionDenied
            : NetworkAdmissionReason.ApplicationVersionMismatch;

        var serverOptions = new NetworkProtocolOptions(NetworkProtocolRole.Server, Identity)
        {
            AdmissionPolicy = _ => NetworkAdmissionResult.Reject(NetworkAdmissionReason.AdmissionDenied)
        };
        var clientOptions = new NetworkProtocolOptions(
            NetworkProtocolRole.Client,
            policyDenial ? Identity : Identity with { ApplicationProtocolVersion = 4 });

        return RunAsync(webSocket, serverOptions, clientOptions, async pair =>
        {
            var serverProtocol = pair.Server.Protocol!;
            var clientProtocol = pair.Client.Protocol!;
            var serverRejections = new List<NetworkAdmissionReason>();
            var clientRejections = new List<NetworkAdmissionReason>();
            var serverClosed = new List<NetworkPeerCloseReason>();
            var clientClosed = new List<NetworkPeerCloseReason>();

            serverProtocol.PeerRejected += (peer, rejection) =>
            {
                Assert.False(peer.ClientId.IsValid);
                serverRejections.Add(rejection);
            };
            clientProtocol.PeerRejected += (peer, rejection) =>
            {
                Assert.False(peer.ClientId.IsValid);
                clientRejections.Add(rejection);
            };
            serverProtocol.PeerClosed += (_, closure) => serverClosed.Add(closure);
            clientProtocol.PeerClosed += (_, closure) => clientClosed.Add(closure);
            pair.Server.ApplicationConnectionReady += _ =>
                throw new Xunit.Sdk.XunitException("Rejected server peer became ready.");
            pair.Client.ApplicationConnectionReady += _ =>
                throw new Xunit.Sdk.XunitException("Rejected client peer became ready.");
            pair.Server.PacketReceived += (_, _) =>
                throw new Xunit.Sdk.XunitException("Server dispatched pre-admission traffic.");
            pair.Client.PacketReceived += (_, _) =>
                throw new Xunit.Sdk.XunitException("Client dispatched pre-admission traffic.");

            pair.Client.ConnectionConnected += connection =>
                Assert.True(pair.ClientTransport.Send(connection.Id, EarlyPacket));

            pair.Client.Connect(pair.Endpoint);
            await pair.WaitForAsync(() =>
                serverRejections.Count > 0 && clientRejections.Count > 0 &&
                pair.Server.Connections.Count == 0 && pair.Client.Connections.Count == 0,
                "rejection and transport cleanup");

            Assert.Equal(reason, Assert.Single(serverRejections));
            Assert.Equal(reason, Assert.Single(clientRejections));
            Assert.Equal(NetworkPeerCloseReason.AdmissionRejected, Assert.Single(serverClosed));
            Assert.Equal(NetworkPeerCloseReason.AdmissionRejected, Assert.Single(clientClosed));
            Assert.Empty(serverProtocol.Peers);
            Assert.Empty(clientProtocol.Peers);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Heartbeat_RoundTripsAndDetectsUnresponsivePeer(bool webSocket) =>
        RunAsync(webSocket, ServerOptions(), ClientOptions(), async pair =>
        {
            pair.Client.Connect(pair.Endpoint);
            await pair.WaitForAsync(() =>
                pair.Server.Protocol!.Peers.Any(peer => peer.ClientId.IsValid) &&
                pair.Client.Protocol!.Peers.Any(peer => peer.ClientId.IsValid),
                "admission");

            var serverPeer = Assert.Single(pair.Server.Protocol!.Peers);
            var clientPeer = Assert.Single(pair.Client.Protocol!.Peers);
            var id = serverPeer.ClientId;
            var serverLeft = new List<NetworkClientId>();
            var serverClosed = new List<NetworkPeerCloseReason>();
            pair.Server.Protocol.PeerLeft += (_, formerId) => serverLeft.Add(formerId);
            pair.Server.Protocol.PeerClosed += (_, reason) => serverClosed.Add(reason);

            // Advance only the protocol clocks. Each iteration exchanges real
            // Ping/Pong messages before advancing to the next heartbeat.
            for (var i = 0; i < 6; i++)
            {
                pair.ServerClock.Advance(TimeSpan.FromSeconds(2));
                pair.ClientClock.Advance(TimeSpan.FromSeconds(2));

                await pair.WaitForAsync(() =>
                    serverPeer.LastHeartbeatConfirmedAt == pair.ServerClock.Elapsed &&
                    clientPeer.LastHeartbeatConfirmedAt == pair.ClientClock.Elapsed,
                    "heartbeat acknowledgment");

                Assert.Equal(id, serverPeer.ClientId);
                Assert.Equal(id, clientPeer.ClientId);
            }

            // Leave the transport connected but stop processing the client
            // protocol. WebSocket I/O may continue; no Pong can be produced.
            pair.ServerClock.Advance(TimeSpan.FromSeconds(2));
            pair.Server.Update();
            Assert.NotEqual(0UL, serverPeer.OutstandingPing);
            Assert.True(serverPeer.ClientId.IsValid);

            pair.ServerClock.Advance(TimeSpan.FromSeconds(8));
            pair.Server.Update();

            Assert.Equal(id, Assert.Single(serverLeft));
            Assert.Equal(NetworkPeerCloseReason.HeartbeatTimeout, Assert.Single(serverClosed));
            Assert.Empty(pair.Server.Connections);
            Assert.Empty(pair.Server.Protocol.Peers);
            Assert.False(pair.Server.Protocol.TryGetConnectionId(id, out _));

            await pair.WaitForAsync(() => pair.Client.Connections.Count == 0,
                "client observes transport disconnect");
            Assert.Empty(pair.Client.Protocol!.Peers);
            Assert.Equal(NetworkPeerCloseReason.TransportDisconnected, clientPeer.CloseReason);
        });

    private static NetworkProtocolOptions ServerOptions() =>
        new(NetworkProtocolRole.Server, Identity);

    private static NetworkProtocolOptions ClientOptions() =>
        new(NetworkProtocolRole.Client, Identity);

    private static void AssertGamePacket(NetworkPacket packet)
    {
        Assert.Equal(GamePacket.Id, packet.Id);
        Assert.Equal(GamePacket.Channel, packet.Channel);
        Assert.Equal(GamePacket.Payload.ToArray(), packet.Payload.ToArray());
    }

    private static async Task RunAsync(
        bool webSocket,
        NetworkProtocolOptions serverOptions,
        NetworkProtocolOptions clientOptions,
        Func<SessionPair, Task> scenario)
    {
        await using var app = webSocket ? CreateWebApplication() : null;
        INetworkTransport serverTransport = webSocket
            ? new WebSocketTransport()
            : new ReliableNetworkTransport(new UdpTransport());
        INetworkTransport clientTransport = webSocket
            ? new WebSocketTransport()
            : new ReliableNetworkTransport(new UdpTransport());

        var serverClock = new TestClock();
        var clientClock = new TestClock();
        using var server = new NetworkSession(serverTransport, serverOptions, serverClock);
        using var client = new NetworkSession(clientTransport, clientOptions, clientClock);

        try
        {
            NetworkEndpoint endpoint;
            if (app is not null)
            {
                app.UseWebSocketTransport("/network", (WebSocketTransport)serverTransport);
                server.Start();
                client.Start();
                await app.StartAsync();
                var address = new Uri(app.Urls.Single());
                endpoint = new NetworkEndpoint(new UriBuilder(address)
                {
                    Scheme = "ws",
                    Path = "/network"
                }.Uri);
            }
            else
            {
                var (serverPort, clientPort) = GetUdpPorts();
                server.Start(new NetworkListenEndpoint("127.0.0.1", serverPort));
                client.Start(new NetworkListenEndpoint("127.0.0.1", clientPort));
                endpoint = new NetworkEndpoint("127.0.0.1", serverPort);
            }

            await scenario(new SessionPair(
                server, client, serverTransport, clientTransport,
                serverClock, clientClock, endpoint));
        }
        finally
        {
            // Close the sessions before stopping Kestrel so an assertion failure
            // cannot leave an accepted WebSocket request waiting indefinitely.
            try
            {
                client.Stop();
            }
            finally
            {
                try
                {
                    server.Stop();
                }
                finally
                {
                    if (app is not null)
                    {
                        await app.StopAsync();
                    }
                }
            }
        }
    }

    private static WebApplication CreateWebApplication()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        return builder.Build();
    }

    private static (int Server, int Client) GetUdpPorts()
    {
        using var server = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        using var client = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        server.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        client.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        return (((IPEndPoint)server.LocalEndPoint!).Port,
            ((IPEndPoint)client.LocalEndPoint!).Port);
    }

    private sealed record SessionPair(
        NetworkSession Server,
        NetworkSession Client,
        INetworkTransport ServerTransport,
        INetworkTransport ClientTransport,
        TestClock ServerClock,
        TestClock ClientClock,
        NetworkEndpoint Endpoint)
    {
        public async Task WaitForAsync(Func<bool> condition, string description)
        {
            var stopwatch = Stopwatch.StartNew();
            while (stopwatch.Elapsed < TimeSpan.FromSeconds(8))
            {
                Server.Update();
                Client.Update();

                if (condition())
                {
                    return;
                }

                await Task.Delay(5);
            }

            throw new Xunit.Sdk.XunitException(
                $"Timed out waiting for {description}. " +
                $"Server connections/peers: {Server.Connections.Count}/{Server.Protocol!.Peers.Count}; " +
                $"client connections/peers: {Client.Connections.Count}/{Client.Protocol!.Peers.Count}.");
        }
    }
}
