using Engine.Networking.Connections;
using Engine.Networking.Packets;
using Engine.Networking.Transport;

namespace Engine.Tests.Networking;

public sealed class LoopbackTransportTests
{
    [Fact]
    public void Connect_QueuesSuccessfulConnectResult()
    {
        using var server =
            new LoopbackTransport();

        using var client =
            new LoopbackTransport();

        var serverEndpoint =
            new NetworkEndpoint(
                "server",
                1900);

        var clientEndpoint =
            new NetworkEndpoint(
                "client",
                1901);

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

        Assert.Null(result.FailureReason);

        Assert.False(
            client.TryReceiveConnectResult(out _));
    }

    [Fact]
    public void Connect_FromClient_IsAcceptedByServer()
    {
        using var server =
            new LoopbackTransport();

        using var client =
            new LoopbackTransport();

        var serverEndpoint =
            new NetworkEndpoint(
                "server",
                1900);

        var clientEndpoint =
            new NetworkEndpoint(
                "client",
                1901);

        server.Start(
            new NetworkListenEndpoint(serverEndpoint.Host, serverEndpoint.Port));

        client.Start(
            new NetworkListenEndpoint(clientEndpoint.Host, clientEndpoint.Port));

        var clientConnection =
            client.Connect(
                serverEndpoint);

        Assert.True(
            server.TryAccept(
                out var serverConnection,
                out var remoteEndpoint));

        Assert.Equal(
            clientEndpoint,
            remoteEndpoint);

        var packet =
            new NetworkPacket(
                new PacketId(1),
                NetworkChannel.Reliable,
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

        Assert.True(
            server.TryReceive(
                out var receivedConnection,
                out var received));

        Assert.Equal(
            serverConnection,
            receivedConnection);

        Assert.Equal(
            packet.Id,
            received.Id);

        Assert.Equal(
            packet.Channel,
            received.Channel);

        Assert.Equal(
            packet.Payload.ToArray(),
            received.Payload.ToArray());
    }

    [Fact]
    public void CapacityAndByteLimits_RejectWithoutTakingOwnership_AndRecoverOnDrain()
    {
        using var server = new LoopbackTransport(new LoopbackTransportOptions
        {
            MaximumConnections = 2,
            MaximumPayloadSizeBytes = 4,
            ReceiveQueueCapacity = 2,
            MaximumReceiveQueueBytes = 4,
            MaximumTotalReceiveQueueBytes = 5
        });
        using var first = new LoopbackTransport();
        using var second = new LoopbackTransport();
        using var third = new LoopbackTransport();
        var endpoint = new NetworkEndpoint("limits-server", 1900);
        server.Start(new NetworkListenEndpoint(endpoint.Host, endpoint.Port));
        first.Start(new NetworkListenEndpoint("limits-first", 1901));
        second.Start(new NetworkListenEndpoint("limits-second", 1902));
        third.Start(new NetworkListenEndpoint("limits-third", 1903));
        var a = first.Connect(endpoint);
        var b = second.Connect(endpoint);
        Assert.True(server.TryAccept(out var acceptedA, out _));
        Assert.True(server.TryAccept(out var acceptedB, out _));
        Assert.Throws<InvalidOperationException>(() => third.Connect(endpoint));

        var bytes = new byte[] { 1, 2, 3, 4 };
        var packet = new NetworkPacket(new PacketId(1), NetworkChannel.Reliable, bytes);
        var empty = new NetworkPacket(packet.Id, packet.Channel, ReadOnlyMemory<byte>.Empty);
        Assert.True(first.Send(a, packet));
        Assert.False(first.Send(a, new NetworkPacket(packet.Id, packet.Channel, new byte[] { 1 }))); // Per-peer bytes.
        Assert.True(first.Send(a, empty));
        Assert.False(first.Send(a, empty)); // Count limit even with no payload.
        Assert.False(second.Send(b, packet)); // Total bytes.
        Assert.False(second.Send(b, new NetworkPacket(packet.Id, packet.Channel, new byte[5])));
        bytes[0] = 99;

        Assert.True(server.TryReceive(out var received, out var owned));
        Assert.Equal(acceptedA, received);
        Assert.Equal((byte)1, owned.Payload.Span[0]);
        Assert.True(first.Send(a, packet));
        Assert.False(first.Send(a, new NetworkPacket(packet.Id, packet.Channel, new byte[] { 1 })));
        Assert.False(second.Send(b, packet));

        first.Disconnect(a);
        // Removal frees queued payload memory; outstanding disconnect retains its slot.
        Assert.True(second.Send(b, packet));
        Assert.Throws<InvalidOperationException>(() => third.Connect(endpoint));
        Assert.True(server.TryReceiveDisconnect(out var disconnected));
        Assert.Equal(acceptedA, disconnected);
        third.Connect(endpoint);
        Assert.True(server.TryReceive(out received, out _));
        Assert.Equal(acceptedB, received);
        Assert.False(server.TryReceive(out _, out _));
    }

    [Fact]
    public void Capabilities_SupportReliableAndUnreliable()
    {
        using var transport =
            new LoopbackTransport();

        Assert.True(
            (transport.Capabilities &
             NetworkTransportCapabilities.Reliable) != 0);

        Assert.True(
            (transport.Capabilities &
             NetworkTransportCapabilities.Unreliable) != 0);
    }
}