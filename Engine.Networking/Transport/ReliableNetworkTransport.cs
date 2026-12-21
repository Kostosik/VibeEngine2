using Engine.Networking.Connections;
using Engine.Networking.Packets;
using System.Buffers.Binary;
using Engine.Core.Time;

namespace Engine.Networking.Transport;

public sealed class ReliableNetworkTransport :
    INetworkTransport, ITransportPollScope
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

    private readonly INetworkTransport _inner;
    private readonly ReliableNetworkTransportOptions _options;
    private readonly IClock _clock;

    // A timed-out peer retains its connection slot until the owner observes
    // the disconnect notification, bounding these events under churn.
    private readonly Queue<ConnectionId> _timedOutConnections = new();

    private readonly Dictionary<
        ConnectionId,
        ConnectionState> _connections =
        new();

    private readonly Queue<
        PendingPacket> _incoming =
        new();

    // Avoid scanning all pending frames for every delivered application packet.
    private TimeSpan _nextDeliveryCheckAt = TimeSpan.MaxValue;
    private bool _polling;
    private bool _deliveryCheckedInPoll;
    private int _remainingFrames;
    private int _remainingConnectResults;
    private int _remainingDisconnects;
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
        : this(inner, options, new StopwatchClock())
    {
    }

    // The clock belongs exclusively to this transport's lifecycle.
    public ReliableNetworkTransport(
        INetworkTransport inner,
        ReliableNetworkTransportOptions options,
        IClock clock)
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
        ArgumentNullException.ThrowIfNull(clock);
        options.Validate();

        _inner =
            inner;
        _options = options;
        _clock = clock;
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
        _clock.Restart();
    }

    public void Stop()
    {
        if (_disposed)
        {
            return;
        }

        _clock.Stop();
        _connections.Clear();
        _incoming.Clear();
        _timedOutConnections.Clear();
        _polling = false;
        _nextDeliveryCheckAt = TimeSpan.MaxValue;
        _pendingSendBytes = 0;
        _reorderBufferBytes = 0;

        _inner.Stop();
    }

    public bool TryReceiveConnectResult(
    out NetworkTransportConnectResult result)
    {
        EnsureRunning();

        var budget = _polling ? _remainingConnectResults : _options.MaximumFramesPerPoll;
        for (var i = 0; i < budget && _inner.TryReceiveConnectResult(out result); i++)
        {
            if (_polling)
            {
                _remainingConnectResults--;
            }

            // An already closed connection cannot become connected again
            // because of a stale result from the underlying transport.
            if (!_connections.ContainsKey(result.Connection))
            {
                continue;
            }

            if (result.Status != NetworkTransportConnectStatus.Connected)
            {
                RemoveConnection(result.Connection);
            }

            return true;
        }

        result = default;
        return false;
    }

    private bool HasConnectionCapacity() =>
        (long)_connections.Count + _timedOutConnections.Count < _options.MaximumConnections;

    public ConnectionId Connect(
        NetworkEndpoint endpoint)
    {
        EnsureRunning();

        if (!HasConnectionCapacity())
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
                !HasConnectionCapacity())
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

        if (RemoveConnection(connection))
        {
            _inner.Disconnect(connection);
        }
    }

    public bool TryReceiveDisconnect(
        out ConnectionId connection)
    {
        EnsureRunning();

        if (_timedOutConnections.TryDequeue(out connection))
        {
            return true;
        }

        var budget = _polling ? _remainingDisconnects : _options.MaximumFramesPerPoll;
        for (var i = 0; i < budget && _inner.TryReceiveDisconnect(out connection); i++)
        {
            if (_polling)
            {
                _remainingDisconnects--;
            }

            // Ignore duplicate notifications and connections already closed
            // by the wrapper or rejected at its capacity boundary.
            if (RemoveConnection(connection))
            {
                return true;
            }
        }

        connection = ConnectionId.Invalid;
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

        var pending = new PendingSend(frame, _clock.Elapsed, _options.RetransmitInterval);
        state.Pending.Add(sequence, pending);
        ScheduleDeliveryCheck(pending);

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

        // Process already queued ACKs before evaluating retry deadlines.
        // Maintenance also runs when the application ready queue is nonempty.
        PumpIncoming();
        _deliveryCheckedInPoll = true;
        UpdateReliableDelivery();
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

    bool ITransportPollScope.HasDeferredEstablishmentEvents =>
        _polling && (_remainingConnectResults == 0 ||
            (_inner as ITransportPollScope)?.HasDeferredEstablishmentEvents == true);

    bool ITransportPollScope.HasDeferredDisconnectEvents =>
        _polling && (_remainingDisconnects == 0 ||
            (_inner as ITransportPollScope)?.HasDeferredDisconnectEvents == true);

    void ITransportPollScope.BeginPoll()
    {
        EnsureRunning();
        (_inner as ITransportPollScope)?.BeginPoll();
        _polling = true;
        _deliveryCheckedInPoll = false;
        _remainingFrames = _options.MaximumFramesPerPoll;
        _remainingConnectResults = _options.MaximumFramesPerPoll;
        _remainingDisconnects = _options.MaximumFramesPerPoll;
    }

    void ITransportPollScope.EndPoll()
    {
        try
        {
            // Session polling can defer all packets while draining lifecycle
            // events. Absolute delivery deadlines must still make progress.
            // Do not pump data here: some connections may not be published yet.
            if (_polling && !_deliveryCheckedInPoll)
            {
                UpdateReliableDelivery();
            }
        }
        finally
        {
            _polling = false;
            (_inner as ITransportPollScope)?.EndPoll();
        }
    }

    private void PumpIncoming()
    {
        var budget = _polling ? _remainingFrames : _options.MaximumFramesPerPoll;
        for (var i = 0; i < budget && _inner.TryReceive(out var connection, out var packet); i++)
        {
            if (_polling)
            {
                _remainingFrames--;
            }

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

    private bool RemoveConnection(ConnectionId connection)
    {
        if (!_connections.Remove(connection, out var state))
        {
            return false;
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

        return true;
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

    private void UpdateReliableDelivery()
    {
        var now = _clock.Elapsed;
        if (_pendingSendBytes == 0 || now < _nextDeliveryCheckAt)
        {
            return;
        }

        _nextDeliveryCheckAt = TimeSpan.MaxValue;
        List<ConnectionId>? expired = null;

        try
        {
            foreach (var (connection, state) in _connections)
            {
                // A gap in a reliable ordered stream cannot be abandoned in
                // isolation. Close the whole connection if any pending frame expires.
                if (HasExpiredFrame(state, now))
                {
                    (expired ??= new()).Add(connection);
                    continue;
                }

                foreach (var pending in state.Pending.Values)
                {
                    if (now - pending.LastAttemptAt >= pending.RetryDelay)
                    {
                        // Count attempts even if the inner transport is overloaded.
                        // A refused retry still advances the schedule; polling faster
                        // must never cause an unbounded retry storm.
                        pending.RetransmitAttempts++;
                        pending.LastAttemptAt = now;
                        pending.RetryDelay = NextRetryDelay(pending.RetryDelay);

                        _inner.Send(connection, new NetworkPacket(
                            new PacketId(DataPacketId), NetworkChannel.Unreliable, pending.Frame));
                    }

                    ScheduleDeliveryCheck(pending);
                }
            }

            if (expired is null)
            {
                return;
            }

            foreach (var connection in expired)
            {
                if (RemoveConnection(connection))
                {
                    // Publish locally even if the remote network is unreachable.
                    // The existing session disconnect lifecycle consumes this once.
                    _timedOutConnections.Enqueue(connection);
                    _inner.Disconnect(connection);
                }
            }
        }
        catch
        {
            // Unexpected inner-transport exceptions remain visible to the
            // caller; do not leave the surviving peers without maintenance.
            _nextDeliveryCheckAt = now;
            throw;
        }
    }

    private void ScheduleDeliveryCheck(PendingSend pending)
    {
        var expiry = AddSaturating(pending.FirstSentAt, _options.ReliableDeliveryTimeout);
        var retry = AddSaturating(pending.LastAttemptAt, pending.RetryDelay);
        var next = expiry < retry ? expiry : retry;
        if (next < _nextDeliveryCheckAt)
        {
            _nextDeliveryCheckAt = next;
        }
    }

    private static TimeSpan AddSaturating(TimeSpan timestamp, TimeSpan duration) =>
        timestamp > TimeSpan.MaxValue - duration
            ? TimeSpan.MaxValue
            : timestamp + duration;

    private bool HasExpiredFrame(ConnectionState state, TimeSpan now)
    {
        foreach (var pending in state.Pending.Values)
        {
            if (now - pending.FirstSentAt >= _options.ReliableDeliveryTimeout ||
                (pending.RetransmitAttempts >= _options.MaximumRetransmitAttempts &&
                 now - pending.LastAttemptAt >= pending.RetryDelay))
            {
                return true;
            }
        }

        return false;
    }

    private TimeSpan NextRetryDelay(TimeSpan delay) =>
        delay.Ticks > _options.MaximumRetransmitInterval.Ticks / 2
            ? _options.MaximumRetransmitInterval
            : TimeSpan.FromTicks(delay.Ticks * 2);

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
        public PendingSend(byte[] frame, TimeSpan sentAt, TimeSpan retryDelay)
        {
            Frame = frame;
            FirstSentAt = sentAt;
            LastAttemptAt = sentAt;
            RetryDelay = retryDelay;
        }

        public byte[] Frame { get; }
        public TimeSpan FirstSentAt { get; }
        public TimeSpan LastAttemptAt { get; set; }
        public TimeSpan RetryDelay { get; set; }
        public int RetransmitAttempts { get; set; }
    }

    private readonly record struct PendingPacket(
        ConnectionId Connection,
        NetworkPacket Packet);
}