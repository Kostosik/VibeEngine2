using Engine.Networking.Connections;
using Engine.Networking.Packets;

namespace Engine.Networking.Transport;

// Used under the owning transport's synchronization policy.
internal sealed class BoundedPacketQueue
{
    private readonly int _perConnectionCapacity;
    private readonly int _perConnectionBytes;
    private readonly int _totalBytes;
    private readonly Queue<(ConnectionId Connection, NetworkPacket Packet)> _packets = new();
    private readonly Dictionary<ConnectionId, (int Count, int Bytes)> _usage = new();
    private int _bytes;

    public BoundedPacketQueue(int perConnectionCapacity, int perConnectionBytes, int totalBytes)
    {
        _perConnectionCapacity = perConnectionCapacity;
        _perConnectionBytes = perConnectionBytes;
        _totalBytes = totalBytes;
    }

    public bool TryEnqueue(ConnectionId connection, PacketId id, NetworkChannel channel,
        ReadOnlySpan<byte> payload)
    {
        _usage.TryGetValue(connection, out var usage);
        if (usage.Count >= _perConnectionCapacity ||
            payload.Length > _perConnectionBytes - usage.Bytes ||
            payload.Length > _totalBytes - _bytes)
        {
            return false;
        }

        // Own exactly the received bytes, even for slices of large caller buffers.
        var packet = new NetworkPacket(id, channel, payload.ToArray());
        _packets.Enqueue((connection, packet));
        _usage[connection] = (usage.Count + 1, usage.Bytes + payload.Length);
        _bytes += payload.Length;
        return true;
    }

    public bool TryDequeue(out ConnectionId connection, out NetworkPacket packet)
    {
        if (!_packets.TryDequeue(out var pending))
        {
            connection = ConnectionId.Invalid;
            packet = default;
            return false;
        }

        connection = pending.Connection;
        packet = pending.Packet;
        var usage = _usage[connection];
        _bytes -= packet.Payload.Length;
        if (usage.Count == 1)
        {
            _usage.Remove(connection);
        }
        else
        {
            _usage[connection] = (usage.Count - 1, usage.Bytes - packet.Payload.Length);
        }

        return true;
    }

    public void Remove(ConnectionId connection)
    {
        if (!_usage.Remove(connection, out var usage))
        {
            return;
        }

        _bytes -= usage.Bytes;
        var count = _packets.Count;
        for (var i = 0; i < count; i++)
        {
            var pending = _packets.Dequeue();
            if (pending.Connection != connection)
            {
                _packets.Enqueue(pending);
            }
        }
    }

    public void Clear()
    {
        _packets.Clear();
        _usage.Clear();
        _bytes = 0;
    }
}
