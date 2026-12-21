using Engine.Networking.Connections;
using Engine.Networking.Packets;
using Engine.Networking.Sessions;
using Engine.Networking.Transport;
using Engine.Tests.Application;

namespace Engine.Tests.Networking;

public sealed class ReliableNetworkTransportTests
{
    [Fact]
    public void ConnectResult_IsForwardedFromInnerTransport()
    {
        using var server =
            new ReliableNetworkTransport(
                new LoopbackTransport());

        using var client =
            new ReliableNetworkTransport(
                new LoopbackTransport());

        var serverEndpoint =
            new NetworkEndpoint(
                "server",
                3100);

        var clientEndpoint =
            new NetworkEndpoint(
                "client",
                3101);

        server.Start(new NetworkListenEndpoint(serverEndpoint.Host, serverEndpoint.Port));
        client.Start(new NetworkListenEndpoint(clientEndpoint.Host, clientEndpoint.Port));

        var clientConnection =
            client.Connect(serverEndpoint);

        Assert.True(
            client.TryReceiveConnectResult(
                out var result));

        Assert.Equal(
            clientConnection,
            result.Connection);

        Assert.Equal(
            NetworkTransportConnectStatus.Connected,
            result.Status);
    }

    [Fact]
    public void ReliablePacket_IsDeliveredThroughTransport()
    {
        using var server =
            new ReliableNetworkTransport(
                new LoopbackTransport());

        using var client =
            new ReliableNetworkTransport(
                new LoopbackTransport());

        using var serverSession =
            new NetworkSession(
                server);

        using var clientSession =
            new NetworkSession(
                client);

        var serverEndpoint =
            new NetworkEndpoint(
                "server",
                3100);

        var clientEndpoint =
            new NetworkEndpoint(
                "client",
                3101);

        serverSession.Start(
            serverEndpoint);

        clientSession.Start(
            clientEndpoint);

        var clientConnection =
            clientSession.Connect(
                serverEndpoint);

        serverSession.Update();
        clientSession.Update();
        var serverConnection =
            Assert.Single(
                serverSession.Connections);

        NetworkPacket? received =
            null;

        serverSession.PacketReceived +=
            (_, packet) =>
            {
                received =
                    packet;
            };

        var packet =
            new NetworkPacket(
                new PacketId(42),
                NetworkChannel.Reliable,
                new byte[]
                {
                    1,
                    2,
                    3,
                    4
                });

        Assert.True(
            clientSession.Send(
                clientConnection.Id,
                packet));

        serverSession.Update();

        Assert.True(
            received.HasValue);

        Assert.Equal(
            packet.Id,
            received.Value.Id);

        Assert.Equal(
            packet.Channel,
            received.Value.Channel);

        Assert.Equal(
            packet.Payload.ToArray(),
            received.Value.Payload.ToArray());

        Assert.Equal(
            serverConnection.Id,
            serverSession.Connections.Single().Id);
    }

    [Fact]
    public void DeliveryTimeout_IsObservedByNetworkSessionAndRemovesConnection()
    {
        var clock = new TestClock();
        using var server = new NetworkSession(new ReliableNetworkTransport(new LoopbackTransport()));
        using var client = new NetworkSession(new ReliableNetworkTransport(
            new LoopbackTransport(),
            new ReliableNetworkTransportOptions
            {
                ReliableDeliveryTimeout = TimeSpan.FromMilliseconds(50)
            },
            clock));

        var endpoint = new NetworkEndpoint("timeout-server", 3100);
        server.Start(new NetworkListenEndpoint(endpoint.Host, endpoint.Port));
        client.Start(new NetworkListenEndpoint("timeout-client", 3101));
        var connection = client.Connect(endpoint);
        server.Update();
        client.Update();
        Assert.Equal(NetworkConnectionState.Connected, connection.State);
        var closed = new List<NetworkConnection>();
        client.ConnectionDisconnected += closed.Add;

        Assert.True(client.Send(connection.Id,
            new NetworkPacket(new PacketId(42), NetworkChannel.Reliable, new byte[] { 1 })));
        // Do not poll the server: no ACK can arrive.
        clock.Advance(TimeSpan.FromMilliseconds(50));
        client.Update(); // Delivery polling closes the underlying transport.
        client.Update(); // Existing lifecycle consumes the local disconnect event.
        client.Update();
        Assert.Equal(connection, Assert.Single(closed));
        Assert.Equal(NetworkConnectionState.Disconnected, connection.State);
        Assert.Empty(client.Connections);
        server.Update();
        Assert.Empty(server.Connections);
    }

    [Fact]
    public void Capabilities_SupportReliableAndUnreliable()
    {
        using var transport =
            new ReliableNetworkTransport(
                new LoopbackTransport());

        Assert.Equal(
            NetworkTransportCapabilities.Reliable |
            NetworkTransportCapabilities.Unreliable,
            transport.Capabilities);
    }
}