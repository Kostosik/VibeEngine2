namespace Engine.Networking.Replication;

/// <summary>
/// Bounded FIFO queue of incoming replication packets.
/// Used on the owning application thread.
/// </summary>
internal sealed class ClientReplicationQueue
{
    private readonly Queue<byte[]> _packets = new();

    private readonly ClientReplicationOptions _options;

    private readonly int _maxPacketBytes;

    private int _pendingBytes;

    public ClientReplicationQueue(
        ClientReplicationOptions options,
        ReplicationProtocolLimits protocolLimits)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(protocolLimits);

        options.Validate(protocolLimits);

        _options = options;

        _maxPacketBytes =
            protocolLimits.MaxPacketBytes;
    }

    public int Count => _packets.Count;

    public int PendingBytes => _pendingBytes;

    public ReplicationEnqueueResult TryEnqueue(
        ReadOnlySpan<byte> payload)
    {
        if (payload.Length <
                ReplicationEnvelopeSerializer.HeaderSize ||
            payload.Length > _maxPacketBytes)
        {
            return ReplicationEnqueueResult.InvalidPacket;
        }

        if (_packets.Count >=
            _options.MaxPendingPackets)
        {
            return ReplicationEnqueueResult.PacketLimitExceeded;
        }

        if (payload.Length >
            _options.MaxPendingBytes - _pendingBytes)
        {
            return ReplicationEnqueueResult.ByteLimitExceeded;
        }

        // The transport owns the incoming memory.
        // Keep an independent copy for deferred processing.
        var packet = payload.ToArray();

        _packets.Enqueue(packet);

        _pendingBytes += packet.Length;

        return ReplicationEnqueueResult.Accepted;
    }

    public bool TryPeekSize(out int size)
    {
        if (!_packets.TryPeek(out var packet))
        {
            size = 0;

            return false;
        }

        size = packet.Length;

        return true;
    }

    public bool TryDequeue(
        out ReadOnlyMemory<byte> payload)
    {
        if (!_packets.TryDequeue(out var packet))
        {
            payload = default;

            return false;
        }

        _pendingBytes -= packet.Length;

        payload = packet;

        return true;
    }

    public void Clear()
    {
        _packets.Clear();

        _pendingBytes = 0;
    }
}