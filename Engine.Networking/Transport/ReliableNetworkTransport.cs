using Engine.Networking.Connections;
using Engine.Networking.Packets;
using System.Buffers.Binary;
using System.Diagnostics;

namespace Engine.Networking.Transport;

public sealed class ReliableNetworkTransport :
    INetworkTransport
{
    private const uint Magic =
        0x31544E52;

    private const byte Version =
        1;

    private const byte DataMessage =
        1;

    private const byte AckMessage =
        2;

    private const ushort DataPacketId =
        ushort.MaxValue;

    private const ushort AckPacketId =
        ushort.MaxValue - 1;

    private const int HeaderSize =
        14;

    private const int DataHeaderSize =
        21;

    private static readonly TimeSpan RetransmitInterval =
        TimeSpan.FromMilliseconds(100);

    private readonly INetworkTransport _inner;
    private readonly ReliableNetworkTransportOptions _options;

    private readonly Dictionary<
        ConnectionId,
        ConnectionState> _connections =
        new();

    private readonly Queue<
        PendingPacket> _incoming =
        new();

    private int _pendingSendBytes;
    private int _reorderBufferBytes;
    private bool _disposed;

    public ReliableNetworkTransport(INetworkTransport inner)
        : this(inner, new ReliableNetworkTransportOptions())
    {
    }

    public ReliableNetworkTransport(
        INetworkTransport inner,
        ReliableNetworkTransportOptions options)
    {
        ArgumentNullException.ThrowIfNull(
            inner);

        if ((inner.Capabilities &
             NetworkTransportCapabilities.Unreliable) == 0)
        {
            throw new ArgumentException(
                "Reliable network transport requires an unreliable-capable inner transport.",
                nameof(inner));
        }

        ArgumentNullException.ThrowIfNull(options);
        options.Validate();

        _inner =
            inner;
        _options = options;
    }

    public NetworkTransportCapabilities Capabilities =>
        NetworkTransportCapabilities.Reliable |
        NetworkTransportCapabilities.Unreliable;

    public bool IsRunning =>
        _inner.IsRunning;

    public void Start(
        NetworkListenEndpoint? listenEndpoint)
    {
        EnsureNotDisposed();

        _inner.Start(
            listenEndpoint);
    }

    public void Stop()
    {
        if (_disposed)
        {
            return;
        }

        _connections.Clear();
        _incoming.Clear();
        _pendingSendBytes = 0;
        _reorderBufferBytes = 0;

        _inner.Stop();
    }

    public bool TryReceiveConnectResult(
    out NetworkTransportConnectResult result)
    {
        EnsureRunning();

        if (!_inner.TryReceiveConnectResult(out result))
        {
            return false;
        }

        if (result.Status != NetworkTransportConnectStatus.Connected)
        {
            RemoveConnection(result.Connection);
        }

        return true;
    }

    public ConnectionId Connect(
        NetworkEndpoint endpoint)
    {
        EnsureRunning();

        if (_connections.Count >= _options.MaximumConnections)
        {
            throw new InvalidOperationException("Reliable transport connection limit reached.");
        }

        var connection =
            _inner.Connect(
                endpoint);

        _connections[connection] =
            new ConnectionState();

        return connection;
    }

    public bool TryAccept(
        out ConnectionId connection,
        out NetworkEndpoint remoteEndpoint)
    {
        EnsureRunning();

        if (_inner.TryAccept(
                out connection,
                out remoteEndpoint))
        {
            if (!_connections.ContainsKey(connection) &&
                _connections.Count >= _options.MaximumConnections)
            {
                _inner.Disconnect(connection);
                connection = ConnectionId.Invalid;
                remoteEndpoint = default;
                return false;
            }

            _connections.TryAdd(
                connection,
                new ConnectionState());

            return true;
        }

        return false;
    }

    public void Disconnect(
        ConnectionId connection)
    {
        EnsureRunning();

        RemoveConnection(connection);
        _inner.Disconnect(connection);
    }

    public bool TryReceiveDisconnect(
        out ConnectionId connection)
    {
        EnsureRunning();

        if (_inner.TryReceiveDisconnect(
                out connection))
        {
            RemoveConnection(connection);
            return true;
        }

        connection =
            ConnectionId.Invalid;

        return false;
    }

    public bool Send(
        ConnectionId connection,
        NetworkPacket packet)
    {
        EnsureRunning();

        if (!_connections.TryGetValue(
                connection,
                out var state) ||
            !packet.Id.IsValid || IsReserved(packet.Id) ||
            packet.Payload.Length > _options.MaximumPayloadSizeBytes)
        {
            return false;
        }

        if (packet.Channel ==
            NetworkChannel.Unreliable)
        {
            return _inner.Send(
                connection,
                packet);
        }

        if (packet.Channel !=
            NetworkChannel.Reliable)
        {
            return false;
        }

        // ACKs for newer packets must not slide the window past an
        // unacknowledged earlier packet, even if Pending.Count is small.
        if (state.NextSendSequence == ulong.MaxValue ||
            state.NextSendSequence - state.SendWindowStart >= (ulong)_options.SendWindowSize ||
            packet.Payload.Length + DataHeaderSize > _options.MaximumPendingSendBytes - state.PendingSendBytes ||
            packet.Payload.Length + DataHeaderSize > _options.MaximumTotalPendingSendBytes - _pendingSendBytes)
        {
            return false;
        }

        var sequence =
            state.NextSendSequence;

        var frame =
            CreateDataFrame(
                sequence,
                packet);

        var wrappedPacket =
            new NetworkPacket(
                new PacketId(DataPacketId),
                NetworkChannel.Unreliable,
                frame);

        if (!_inner.Send(
                connection,
                wrappedPacket))
        {
            return false;
        }

        state.Pending.Add(
            sequence,
            new PendingSend(
                frame,
                Stopwatch.GetTimestamp()));

        state.PendingSendBytes += frame.Length;
        _pendingSendBytes += frame.Length;
        state.NextSendSequence++;

        return true;
    }

    public bool TryReceive(
        out ConnectionId connection,
        out NetworkPacket packet)
    {
        EnsureRunning();

        if (TryDequeueIncoming(out connection, out packet))
        {
            return true;
        }

        RetransmitExpired();
        PumpIncoming();
        return TryDequeueIncoming(out connection, out packet);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        Stop();

        _inner.Dispose();

        _disposed =
            true;
    }

    private static bool IsReserved(PacketId id) =>
        id.Value is DataPacketId or AckPacketId;

    private static bool IsValidSequence(ulong sequence) =>
        sequence != 0 && sequence != ulong.MaxValue;

    private void PumpIncoming()
    {
        while (_inner.TryReceive(out var connection, out var packet))
        {
            if (!_connections.TryGetValue(connection, out var state))
            {
                continue;
            }

            // Outer control IDs are always consumed, including malformed
            // frames. They must never reach application packet handlers.
            if (packet.Id.Value == DataPacketId)
            {
                ProcessData(connection, state, packet);
                continue;
            }

            if (packet.Id.Value == AckPacketId)
            {
                ProcessAck(state, packet);
                continue;
            }

            // Only framed packets can acquire Reliable semantics here.
            if (packet.Id.IsValid &&
                packet.Channel == NetworkChannel.Unreliable &&
                packet.Payload.Length <= _options.MaximumPayloadSizeBytes &&
                CanEnqueueReady(state, packet.Payload.Length))
            {
                EnqueueIncoming(connection, state,
                    new NetworkPacket(packet.Id, packet.Channel, packet.Payload.ToArray()));
            }
        }
    }

    private void ProcessData(
        ConnectionId connection,
        ConnectionState state,
        NetworkPacket packet)
    {
        if (packet.Channel != NetworkChannel.Unreliable)
        {
            return;
        }

        var span = packet.Payload.Span;
        if (span.Length < DataHeaderSize || !ValidateHeader(span, DataMessage))
        {
            return;
        }

        var sequence = BinaryPrimitives.ReadUInt64LittleEndian(span.Slice(6, 8));
        var packetId = new PacketId(
            BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(14, 2)));
        var channel = (NetworkChannel)span[16];
        var payloadLength = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(17, 4));

        // Compare against the remaining span instead of adding an
        // untrusted length to the header size.
        if (!IsValidSequence(sequence) ||
            !packetId.IsValid || IsReserved(packetId) ||
            channel != NetworkChannel.Reliable ||
            payloadLength < 0 || payloadLength > _options.MaximumPayloadSizeBytes ||
            payloadLength != span.Length - DataHeaderSize)
        {
            return;
        }

        if (sequence < state.NextReceiveSequence)
        {
            // The sequence was already accepted into the ordered queue.
            SendAck(connection, sequence);
            return;
        }

        var payload = span.Slice(DataHeaderSize, payloadLength);
        if (state.Buffered.TryGetValue(sequence, out var previous))
        {
            // Do not replace already acknowledged content with a
            // different payload claiming the same buffered sequence.
            if (previous.Id == packetId &&
                previous.Payload.Span.SequenceEqual(payload))
            {
                SendAck(connection, sequence);
            }
            return;
        }

        if (sequence > state.NextReceiveSequence)
        {
            // Bound both storage and the distance from the missing head.
            // A refused packet is not acknowledged.
            if (sequence - state.NextReceiveSequence > (ulong)_options.ReorderWindowSize ||
                state.Buffered.Count >= _options.ReorderWindowSize ||
                payloadLength > _options.MaximumReorderBufferBytes - state.ReorderBytes ||
                payloadLength > _options.MaximumTotalReorderBufferBytes - _reorderBufferBytes)
            {
                return;
            }

            state.Buffered.Add(sequence,
                new NetworkPacket(packetId, channel, payload.ToArray()));
            state.ReorderBytes += payloadLength;
            _reorderBufferBytes += payloadLength;
            SendAck(connection, sequence);
            return;
        }

        // The expected packet has its own ready queue. Future packets cannot
        // consume its reorder slot and deadlock the stream.
        if (!CanEnqueueReady(state, payloadLength))
        {
            return;
        }

        EnqueueIncoming(connection, state,
            new NetworkPacket(packetId, channel, payload.ToArray()));
        state.NextReceiveSequence++;
        PromoteBuffered(connection, state);
        SendAck(connection, sequence);
    }

    private void PromoteBuffered(ConnectionId connection, ConnectionState state)
    {
        // Acknowledged future packets remain stored until there is room in
        // the ready queue. Promotion does not need to send another ACK.
        while (state.Buffered.TryGetValue(state.NextReceiveSequence, out var packet) &&
            CanEnqueueReady(state, packet.Payload.Length))
        {
            state.Buffered.Remove(state.NextReceiveSequence);
            state.ReorderBytes -= packet.Payload.Length;
            _reorderBufferBytes -= packet.Payload.Length;
            EnqueueIncoming(connection, state, packet);
            state.NextReceiveSequence++;
        }
    }

    private bool CanEnqueueReady(ConnectionState state, int payloadLength) =>
        state.ReadyCount < _options.ReceiveQueueCapacity &&
        payloadLength <= _options.MaximumReceiveQueueBytes - state.ReadyBytes;

    private void EnqueueIncoming(
        ConnectionId connection,
        ConnectionState state,
        NetworkPacket packet)
    {
        _incoming.Enqueue(new PendingPacket(connection, packet));
        state.ReadyCount++;
        state.ReadyBytes += packet.Payload.Length;
    }

    private bool TryDequeueIncoming(
        out ConnectionId connection,
        out NetworkPacket packet)
    {
        while (_incoming.TryDequeue(out var pending))
        {
            if (!_connections.TryGetValue(pending.Connection, out var state))
            {
                continue;
            }

            state.ReadyCount--;
            state.ReadyBytes -= pending.Packet.Payload.Length;
            PromoteBuffered(pending.Connection, state);
            connection = pending.Connection;
            packet = pending.Packet;
            return true;
        }

        connection = ConnectionId.Invalid;
        packet = default;
        return false;
    }

    private void ProcessAck(ConnectionState state, NetworkPacket packet)
    {
        if (packet.Channel != NetworkChannel.Unreliable)
        {
            return;
        }

        var span = packet.Payload.Span;
        if (span.Length != HeaderSize || !ValidateHeader(span, AckMessage))
        {
            return;
        }

        var sequence = BinaryPrimitives.ReadUInt64LittleEndian(span.Slice(6, 8));
        if (!IsValidSequence(sequence) || !state.Pending.Remove(sequence, out var pending))
        {
            return;
        }

        state.PendingSendBytes -= pending.Frame.Length;
        _pendingSendBytes -= pending.Frame.Length;

        while (state.SendWindowStart < state.NextSendSequence &&
            !state.Pending.ContainsKey(state.SendWindowStart))
        {
            state.SendWindowStart++;
        }
    }

    private void RemoveConnection(ConnectionId connection)
    {
        if (!_connections.Remove(connection, out var state))
        {
            return;
        }

        _pendingSendBytes -= state.PendingSendBytes;
        _reorderBufferBytes -= state.ReorderBytes;

        // Drop owned payloads immediately while preserving the order of
        // ready packets belonging to other connections.
        var count = _incoming.Count;
        for (var i = 0; i < count; i++)
        {
            var packet = _incoming.Dequeue();
            if (packet.Connection != connection)
            {
                _incoming.Enqueue(packet);
            }
        }
    }

    private void SendAck(
        ConnectionId connection,
        ulong sequence)
    {
        var frame =
            new byte[
                HeaderSize];

        WriteHeader(
            frame,
            AckMessage,
            sequence);

        _inner.Send(
            connection,
            new NetworkPacket(
                new PacketId(AckPacketId),
                NetworkChannel.Unreliable,
                frame));
    }

    private void RetransmitExpired()
    {
        var now =
            Stopwatch.GetTimestamp();

        foreach (var pair in
                 _connections)
        {
            var connection =
                pair.Key;

            var state =
                pair.Value;

            foreach (var pending in
                     state.Pending)
            {
                if (!HasElapsed(
                        pending.Value.LastSentTimestamp,
                        now))
                {
                    continue;
                }

                var packet =
                    new NetworkPacket(
                        new PacketId(DataPacketId),
                        NetworkChannel.Unreliable,
                        pending.Value.Frame);

                if (_inner.Send(
                        connection,
                        packet))
                {
                    pending.Value.LastSentTimestamp =
                        now;
                }
            }
        }
    }

    private static bool HasElapsed(
        long start,
        long end)
    {
        var elapsed =
            (double)(end - start) /
            Stopwatch.Frequency;

        return elapsed >=
               RetransmitInterval.TotalSeconds;
    }

    private static byte[] CreateDataFrame(
        ulong sequence,
        NetworkPacket packet)
    {
        var payloadLength =
            packet.Payload.Length;

        var frame =
            new byte[
                DataHeaderSize +
                payloadLength];

        WriteHeader(
            frame,
            DataMessage,
            sequence);

        BinaryPrimitives.WriteUInt16LittleEndian(
            frame.AsSpan(14, 2),
            packet.Id.Value);

        frame[16] =
            (byte)packet.Channel;

        BinaryPrimitives.WriteInt32LittleEndian(
            frame.AsSpan(17, 4),
            payloadLength);

        packet.Payload.Span.CopyTo(
            frame.AsSpan(
                DataHeaderSize,
                payloadLength));

        return frame;
    }

    private static void WriteHeader(
        byte[] frame,
        byte messageType,
        ulong sequence)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(
            frame.AsSpan(0, 4),
            Magic);

        frame[4] =
            Version;

        frame[5] =
            messageType;

        BinaryPrimitives.WriteUInt64LittleEndian(
            frame.AsSpan(6, 8),
            sequence);
    }

    private static bool ValidateHeader(
        ReadOnlySpan<byte> frame,
        byte expectedMessageType)
    {
        return BinaryPrimitives.ReadUInt32LittleEndian(
                   frame[..4]) ==
               Magic &&
               frame[4] ==
               Version &&
               frame[5] ==
               expectedMessageType;
    }

    private void EnsureRunning()
    {
        EnsureNotDisposed();

        if (!_inner.IsRunning)
        {
            throw new InvalidOperationException(
                "Transport is not running.");
        }
    }

    private void EnsureNotDisposed()
    {
        ObjectDisposedException.ThrowIf(
            _disposed,
            this);
    }

    private sealed class ConnectionState
    {
        public ulong NextSendSequence =
            1;

        public ulong SendWindowStart = 1;

        public ulong NextReceiveSequence =
            1;

        public int ReadyCount;
        public int ReadyBytes;
        public int PendingSendBytes;
        public int ReorderBytes;

        public Dictionary<
            ulong,
            PendingSend> Pending
        { get; } =
            new();

        public SortedDictionary<
            ulong,
            NetworkPacket> Buffered
        { get; } =
            new();
    }

    private sealed class PendingSend
    {
        public PendingSend(
            byte[] frame,
            long lastSentTimestamp)
        {
            Frame =
                frame;

            LastSentTimestamp =
                lastSentTimestamp;
        }

        public byte[] Frame { get; }

        public long LastSentTimestamp { get; set; }
    }

    private readonly record struct PendingPacket(
        ConnectionId Connection,
        NetworkPacket Packet);
}