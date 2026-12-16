using Engine.Networking.Connections;
using Engine.Networking.Packets;
using Engine.Networking.Sessions;
using Engine.Networking.Transport;

namespace Engine.Tests.Networking;

public sealed class NetworkSessionUdpTests
{
    [Fact]
    public void Connect_SendAndDisconnect_UsesUdpHandshake()
    {
        using var serverTransport = new UdpTransport();
        using var clientTransport = new UdpTransport();

        using var server = new NetworkSession(serverTransport);
        using var client = new NetworkSession(clientTransport);

        var serverEndpoint = new NetworkEndpoint("127.0.0.1", 29210);
        var clientEndpoint = new NetworkEndpoint("127.0.0.1", 29211);

        server.Start(serverEndpoint);
        client.Start(clientEndpoint);

        NetworkConnection? accepted = null;
        NetworkConnection? connected = null;
        NetworkConnection? serverDisconnected = null;
        NetworkPacket? received = null;

        server.ConnectionAccepted += connection =>
            accepted = connection;

        client.ConnectionConnected += connection =>
            connected = connection;

        server.ConnectionDisconnected += connection =>
            serverDisconnected = connection;

        server.PacketReceived += (_, packet) =>
            received = packet;

        var outbound = client.Connect(serverEndpoint);

        Assert.Equal(
            NetworkConnectionState.Connecting,
            outbound.State);

        WaitUntil(() =>
        {
            server.Update();
            client.Update();

            return accepted is not null &&
                   connected is not null;
        });

        Assert.Same(outbound, connected);

        Assert.Equal(
            NetworkConnectionState.Connected,
            outbound.State);

        Assert.Equal(
            NetworkConnectionState.Connected,
            accepted!.State);

        var packet = new NetworkPacket(
            new PacketId(10),
            NetworkChannel.Unreliable,
            new byte[] { 10, 20, 30 });

        Assert.True(
            client.Send(outbound.Id, packet));

        WaitUntil(() =>
        {
            server.Update();
            client.Update();

            return received.HasValue;
        });

        Assert.Equal(packet.Id, received!.Value.Id);

        Assert.Equal(
            packet.Payload.ToArray(),
            received.Value.Payload.ToArray());

        Assert.True(client.Disconnect(outbound.Id));

        WaitUntil(() =>
        {
            server.Update();
            client.Update();

            return serverDisconnected is not null;
        });

        Assert.Same(accepted, serverDisconnected);

        Assert.Equal(
            NetworkConnectionState.Disconnected,
            serverDisconnected!.State);
    }

    private static void WaitUntil(Func<bool> condition)
    {
        for (var i = 0; i < 1000; i++)
        {
            if (condition())
            {
                return;
            }

            Thread.Sleep(2);
        }

        throw new Xunit.Sdk.XunitException(
            "Network session condition was not satisfied before timeout.");
    }
}