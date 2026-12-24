using Engine.Networking.Replication;

namespace Engine.Tests.Networking.Replication;

public sealed class ClientReplicationQueueTests
{
    [Fact]
    public void TryDequeue_PreservesPacketOrder()
    {
        var queue = CreateQueue();

        var first = CreatePacket(32, 1);
        var second = CreatePacket(48, 2);
        var third = CreatePacket(64, 3);

        Assert.Equal(
            ReplicationEnqueueResult.Accepted,
            queue.TryEnqueue(first));

        Assert.Equal(
            ReplicationEnqueueResult.Accepted,
            queue.TryEnqueue(second));

        Assert.Equal(
            ReplicationEnqueueResult.Accepted,
            queue.TryEnqueue(third));

        Assert.Equal(3, queue.Count);
        Assert.Equal(144, queue.PendingBytes);

        Assert.True(queue.TryPeekSize(out var size));
        Assert.Equal(32, size);

        Assert.True(queue.TryDequeue(out var payload));
        Assert.Equal(first, payload.ToArray());

        Assert.Equal(2, queue.Count);
        Assert.Equal(112, queue.PendingBytes);

        Assert.True(queue.TryDequeue(out payload));
        Assert.Equal(second, payload.ToArray());

        Assert.True(queue.TryDequeue(out payload));
        Assert.Equal(third, payload.ToArray());

        Assert.False(queue.TryDequeue(out _));
        Assert.False(queue.TryPeekSize(out _));

        Assert.Equal(0, queue.Count);
        Assert.Equal(0, queue.PendingBytes);
    }

    [Fact]
    public void TryEnqueue_RejectsPacketLimitWithoutDroppingPackets()
    {
        var queue = CreateQueue(
            maxPendingPackets: 2);

        var first = CreatePacket(32, 1);
        var second = CreatePacket(32, 2);
        var third = CreatePacket(32, 3);

        Assert.Equal(
            ReplicationEnqueueResult.Accepted,
            queue.TryEnqueue(first));

        Assert.Equal(
            ReplicationEnqueueResult.Accepted,
            queue.TryEnqueue(second));

        Assert.Equal(
            ReplicationEnqueueResult.PacketLimitExceeded,
            queue.TryEnqueue(third));

        Assert.Equal(2, queue.Count);
        Assert.Equal(64, queue.PendingBytes);

        Assert.True(queue.TryDequeue(out var payload));
        Assert.Equal(first, payload.ToArray());

        Assert.Equal(
            ReplicationEnqueueResult.Accepted,
            queue.TryEnqueue(third));

        Assert.True(queue.TryDequeue(out payload));
        Assert.Equal(second, payload.ToArray());

        Assert.True(queue.TryDequeue(out payload));
        Assert.Equal(third, payload.ToArray());

        Assert.Equal(0, queue.PendingBytes);
    }

    [Fact]
    public void TryEnqueue_RejectsByteLimitAndReusesReleasedCapacity()
    {
        var queue = CreateQueue(
            maxPendingBytes: 256);

        var packet = CreatePacket(128);

        Assert.Equal(
            ReplicationEnqueueResult.Accepted,
            queue.TryEnqueue(packet));

        Assert.Equal(
            ReplicationEnqueueResult.Accepted,
            queue.TryEnqueue(packet));

        Assert.Equal(
            ReplicationEnqueueResult.ByteLimitExceeded,
            queue.TryEnqueue(packet));

        Assert.Equal(2, queue.Count);
        Assert.Equal(256, queue.PendingBytes);

        Assert.True(queue.TryDequeue(out _));

        Assert.Equal(128, queue.PendingBytes);

        Assert.Equal(
            ReplicationEnqueueResult.Accepted,
            queue.TryEnqueue(packet));

        Assert.Equal(256, queue.PendingBytes);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(25)]
    [InlineData(257)]
    public void TryEnqueue_RejectsInvalidPacketSize(
        int size)
    {
        var queue = CreateQueue();

        Assert.Equal(
            ReplicationEnqueueResult.InvalidPacket,
            queue.TryEnqueue(new byte[size]));

        Assert.Equal(0, queue.Count);
        Assert.Equal(0, queue.PendingBytes);
    }

    [Fact]
    public void TryEnqueue_CopiesIncomingPayload()
    {
        var queue = CreateQueue();

        var packet = CreatePacket(32, 10);

        Assert.Equal(
            ReplicationEnqueueResult.Accepted,
            queue.TryEnqueue(packet));

        Array.Fill(packet, (byte)99);

        Assert.True(
            queue.TryDequeue(out var payload));

        Assert.Equal(
            CreatePacket(32, 10),
            payload.ToArray());
    }

    [Fact]
    public void Clear_ReleasesPendingPacketsAndResetsCounters()
    {
        var queue = CreateQueue();

        var packet = CreatePacket(64);

        Assert.Equal(
            ReplicationEnqueueResult.Accepted,
            queue.TryEnqueue(packet));

        Assert.Equal(
            ReplicationEnqueueResult.Accepted,
            queue.TryEnqueue(packet));

        queue.Clear();

        Assert.Equal(0, queue.Count);
        Assert.Equal(0, queue.PendingBytes);

        Assert.False(queue.TryPeekSize(out _));
        Assert.False(queue.TryDequeue(out _));

        Assert.Equal(
            ReplicationEnqueueResult.Accepted,
            queue.TryEnqueue(packet));

        Assert.Equal(1, queue.Count);
        Assert.Equal(64, queue.PendingBytes);
    }

    [Fact]
    public void Constructor_RejectsInsufficientUpdateByteBudget()
    {
        var options = new ClientReplicationOptions
        {
            MaxBytesPerUpdate = 128
        };

        Assert.Throws<ArgumentException>(
            () => new ClientReplicationQueue(
                options,
                CreateProtocolLimits()));
    }

    private static ClientReplicationQueue CreateQueue(
        int maxPendingPackets = 8,
        int maxPendingBytes = 1024)
    {
        var options = new ClientReplicationOptions
        {
            MaxPendingPackets = maxPendingPackets,

            MaxPendingBytes = maxPendingBytes,

            MaxPacketsPerUpdate = maxPendingPackets,

            MaxBytesPerUpdate = 256
        };

        return new ClientReplicationQueue(
            options,
            CreateProtocolLimits());
    }

    private static ReplicationProtocolLimits CreateProtocolLimits()
    {
        return new ReplicationProtocolLimits
        {
            MaxPacketBytes = 256,

            MaxComponentIdBytes = 64,

            MaxComponentPayloadBytes = 128
        };
    }

    private static byte[] CreatePacket(
        int size,
        byte value = 1)
    {
        var packet = new byte[size];

        Array.Fill(packet, value);

        return packet;
    }
}