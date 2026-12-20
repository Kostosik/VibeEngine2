using Engine.Networking.Connections;
using Engine.Networking.Packets;
using Engine.Networking.Sessions;
using Engine.Networking.Transport;
using System.Net;
using System.Net.Sockets;

namespace Engine.Tests.Networking;

public sealed class UdpTransportTests
{
    [Fact]
    public void Connect_WithoutPeer_FailsAfterTimeout()
    {
        using var silentPeer =
    new Socket(
        AddressFamily.InterNetwork,
        SocketType.Dgram,
        ProtocolType.Udp);

        silentPeer.Bind(
            new IPEndPoint(
                IPAddress.Loopback,
                0));

        var silentPeerPort =
            ((IPEndPoint)silentPeer.LocalEndPoint!).Port;

        using var client = new UdpTransport();

        client.Start(
            new NetworkListenEndpoint("127.0.0.1", 29102));

        var connection = client.Connect(
            new NetworkEndpoint(
                "127.0.0.1",
                silentPeerPort));

        NetworkTransportConnectResult? result = null;

        for (var i = 0; i < 3000; i++)
        {
            while (client.TryReceiveConnectResult(out var candidate))
            {
                if (candidate.Connection == connection)
                {
                    result = candidate;
                }
            }

            if (result.HasValue)
            {
                break;
            }

            Thread.Sleep(2);
        }

        Assert.True(result.HasValue);
        Assert.Equal(
            NetworkTransportConnectStatus.Failed,
            result.Value.Status);

        Assert.Equal(
            NetworkConnectionFailureReason.TimedOut,
            result.Value.FailureReason);
    }

    [Fact]
    public void Connect_SendAndReceive_UsesRealUdpSocket()
    {
        using var server =
            new UdpTransport();

        using var client =
            new UdpTransport();

        var serverEndpoint =
            new NetworkEndpoint(
                "127.0.0.1",
                29100);

        var clientEndpoint =
            new NetworkEndpoint(
                "127.0.0.1",
                29101);

        server.Start(
            new NetworkListenEndpoint(serverEndpoint.Host, serverEndpoint.Port));

        client.Start(
            new NetworkListenEndpoint(clientEndpoint.Host, clientEndpoint.Port));

        var clientConnection =
            client.Connect(
                serverEndpoint);

        var accepted =
            WaitForConnection(
                client,
                server,
                clientConnection);

        var packet =
            new NetworkPacket(
                new PacketId(1),
                NetworkChannel.Unreliable,
                new byte[]
                {
                    10,
                    20,
                    30
                });

        Assert.True(
            client.Send(
                clientConnection,
                packet));

        var received =
            WaitForPacket(
                server);

        Assert.Equal(
            packet.Id,
            received.Packet.Id);

        Assert.Equal(
            packet.Channel,
            received.Packet.Channel);

        Assert.Equal(
            packet.Payload.ToArray(),
            received.Packet.Payload.ToArray());

        client.Disconnect(
            clientConnection);

        AssertEventually(
            () =>
                server.TryReceiveDisconnect(
                    out var connection) &&
                connection ==
                received.Connection);
    }

    [Fact]
    public void DatagramAndQueueLimits_DropOversizedOrExcessPackets_AndRecover()
    {
        using var server = new UdpTransport(new UdpTransportOptions
        {
            MaximumDatagramSizeBytes = 24,
            ReceiveQueueCapacity = 1,
            MaximumReceiveQueueBytes = 5,
            MaximumTotalReceiveQueueBytes = 5
        });
        using var client = new UdpTransport(new UdpTransportOptions
        {
            MaximumDatagramSizeBytes = 25,
            MaximumConnections = 1
        });
        var endpoint = new NetworkEndpoint("127.0.0.1", 29100);
        server.Start(new NetworkListenEndpoint(endpoint.Host, endpoint.Port));
        client.Start(new NetworkListenEndpoint("127.0.0.1", 29101));
        var connection = client.Connect(endpoint);
        var accepted = WaitForConnection(client, server, connection);
        Assert.Throws<InvalidOperationException>(() =>
            client.Connect(new NetworkEndpoint("127.0.0.1", 29102)));

        var packet = new NetworkPacket(new PacketId(1), NetworkChannel.Unreliable, new byte[5]);
        var oversized = new NetworkPacket(packet.Id, packet.Channel, new byte[6]);
        Assert.False(client.Send(connection,
            new NetworkPacket(packet.Id, packet.Channel, new byte[7])));
        Assert.True(client.Send(connection, oversized)); // Receiver rejects its smaller limit.
        Assert.True(client.Send(connection, packet));
        Assert.True(client.Send(connection, packet)); // Full queue drops excess.
        var received = WaitForPacket(server);
        Assert.Equal(accepted.Connection, received.Connection);
        Assert.Equal(5, received.Packet.Payload.Length);
        Assert.False(server.TryReceive(out _, out _));
        Assert.True(client.Send(connection, packet));
        Assert.Equal(5, WaitForPacket(server).Packet.Payload.Length);

        client.Send(connection, packet);
        server.TryReceiveConnectResult(out _); // Queue it without draining data.
        client.Disconnect(connection);
        AssertEventually(() => server.TryReceiveDisconnect(out _));
        Assert.False(server.TryReceive(out _, out _));
    }

    [Fact]
    public void SessionUpdate_ProcessesOnlyOneDatagramBatch_WithRemainingDataNextUpdate()
    {
        using var server = new NetworkSession(new UdpTransport(new UdpTransportOptions
        {
            MaximumDatagramsPerPoll = 2
        }));
        using var client = new NetworkSession(new UdpTransport());
        var endpoint = new NetworkEndpoint("127.0.0.1", 29100);
        server.Start(new NetworkListenEndpoint(endpoint.Host, endpoint.Port));
        client.Start(new NetworkListenEndpoint("127.0.0.1", 29101));
        var connection = client.Connect(endpoint);
        AssertEventually(() =>
        {
            server.Update();
            client.Update();
            return server.Connections.Count == 1 &&
                connection.State == NetworkConnectionState.Connected;
        });

        var received = new List<byte>();
        server.PacketReceived += (_, packet) => received.Add(packet.Payload.Span[0]);
        for (byte i = 1; i <= 5; i++)
        {
            Assert.True(client.Send(connection.Id,
                new NetworkPacket(new PacketId(1), NetworkChannel.Unreliable, new[] { i })));
        }

        server.Update();
        Assert.Equal(new byte[] { 1, 2 }, received);
        server.Update();
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, received);
        server.Update();
        Assert.Equal(new byte[] { 1, 2, 3, 4, 5 }, received);
    }

    [Fact]
    public void Capabilities_SupportOnlyUnreliable()
    {
        using var transport =
            new UdpTransport();

        Assert.Equal(
            NetworkTransportCapabilities.Unreliable,
            transport.Capabilities);
    }

    private static (
        ConnectionId Connection,
        NetworkEndpoint Endpoint) WaitForAccept(
        UdpTransport transport)
    {
        for (var i = 0; i < 100; i++)
        {
            if (transport.TryAccept(
                    out var connection,
                    out var endpoint))
            {
                return (
                    connection,
                    endpoint);
            }

            Thread.Sleep(2);
        }

        throw new Xunit.Sdk.XunitException(
            "Timed out waiting for UDP connection.");
    }

    private static (
        ConnectionId Connection,
        NetworkPacket Packet) WaitForPacket(
        UdpTransport transport)
    {
        for (var i = 0; i < 100; i++)
        {
            if (transport.TryReceive(
                    out var connection,
                    out var packet))
            {
                return (
                    connection,
                    packet);
            }

            Thread.Sleep(2);
        }

        throw new Xunit.Sdk.XunitException(
            "Timed out waiting for UDP packet.");
    }

    private static void AssertEventually(
        Func<bool> predicate)
    {
        for (var i = 0; i < 100; i++)
        {
            if (predicate())
            {
                return;
            }

            Thread.Sleep(2);
        }

        throw new Xunit.Sdk.XunitException(
            "Condition was not satisfied before timeout.");
    }

    private static (
    ConnectionId Connection,
    NetworkEndpoint Endpoint) WaitForConnection(
    UdpTransport client,
    UdpTransport server,
    ConnectionId clientConnection)
    {
        NetworkTransportConnectResult? result = null;

        (ConnectionId Connection, NetworkEndpoint Endpoint)? accepted = null;

        for (var i = 0; i < 1000; i++)
        {
            if (server.TryAccept(
                    out var serverConnection,
                    out var endpoint))
            {
                accepted = (serverConnection, endpoint);
            }

            while (client.TryReceiveConnectResult(out var candidate))
            {
                if (candidate.Connection == clientConnection)
                {
                    result = candidate;
                }
            }

            if (result.HasValue &&
                result.Value.Status == NetworkTransportConnectStatus.Failed)
            {
                throw new Xunit.Sdk.XunitException(
                    $"UDP connection failed: {result.Value.FailureReason}");
            }

            if (result.HasValue &&
                result.Value.Status == NetworkTransportConnectStatus.Connected &&
                accepted.HasValue)
            {
                return accepted.Value;
            }

            Thread.Sleep(2);
        }

        throw new Xunit.Sdk.XunitException(
            "Timed out waiting for UDP handshake.");
    }
}