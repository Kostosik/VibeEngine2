using Engine.Networking.Connections;
using Engine.Networking.Packets;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection.PortableExecutable;

namespace Engine.Networking.Transport;

public sealed class UdpTransport :
    INetworkTransport, ITransportPollScope
{
    private const ushort Magic = 0x5642;
    private const byte Version = 2;

    private const byte ConnectRequestMessage = 1;
    private const byte DisconnectMessage = 2;
    private const byte PacketMessage = 3;
    private const byte ConnectChallengeMessage = 4;
    private const byte ConnectConfirmMessage = 5;
    private const byte ConnectEstablishedMessage = 6;

    private const int HeaderSize = 12;
    private const int ControlHeaderSize = 20;
    private const int PacketHeaderSize = 19;

    private const int MaxDatagramSize = 65507;

    private static readonly TimeSpan ConnectTimeout =
        TimeSpan.FromSeconds(5);

    private static readonly TimeSpan HandshakeRetryInterval =
        TimeSpan.FromMilliseconds(250);

    private readonly Dictionary<
        ConnectionId,
        IPEndPoint> _connections =
        new();

    private readonly Dictionary<
        IPEndPoint,
        ConnectionId> _connectionsByEndpoint =
        new();

    private readonly Queue<
        PendingAccept> _accepts =
        new();

    private readonly Queue<
        ConnectionId> _disconnects =
        new();

    private readonly BoundedPacketQueue _packets;
    private readonly UdpTransportOptions _options;

    private readonly Dictionary<
    ConnectionId,
    ConnectionId> _remoteConnectionIds = new();

    private readonly Dictionary<
        ConnectionId,
        PendingOutboundConnection> _pendingOutbound = new();

    private readonly Dictionary<
        IPEndPoint,
        ConnectionId> _pendingOutboundByEndpoint = new();

    private readonly Dictionary<
        IPEndPoint,
        PendingInboundConnection> _pendingInbound = new();

    private readonly Queue<
        NetworkTransportConnectResult> _connectResults = new();

    private readonly byte[] _receiveBuffer =
    new byte[MaxDatagramSize];

    private Socket? _socket;

    private NetworkListenEndpoint? _listenEndpoint;

    private ulong _nextConnectionId =
        1;

    private bool _polling;
    private bool _running;

    private bool _disposed;

    public UdpTransport() : this(new UdpTransportOptions())
    {
    }

    public UdpTransport(UdpTransportOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        _options = options;
        _packets = new BoundedPacketQueue(options.ReceiveQueueCapacity,
            options.MaximumReceiveQueueBytes, options.MaximumTotalReceiveQueueBytes);
    }

    private bool HasConnectionCapacity() =>
        (long)_connections.Count + _pendingOutbound.Count + _pendingInbound.Count +
        _disconnects.Count < _options.MaximumConnections;

    public NetworkTransportCapabilities Capabilities =>
        NetworkTransportCapabilities.Unreliable;

    public bool IsRunning =>
        _running;

    public void Start(
        NetworkListenEndpoint? listenEndpoint)
    {
        EnsureNotDisposed();

        if (_running)
        {
            throw new InvalidOperationException(
                "Transport is already running.");
        }

        if (listenEndpoint is not { } endpoint)
        {
            throw new ArgumentException(
                "UDP transport requires a local listen endpoint.",
                nameof(listenEndpoint));
        }

        var address =
            ResolveIPv4(
                endpoint.Host);

        var socket =
            new Socket(
                AddressFamily.InterNetwork,
                SocketType.Dgram,
                ProtocolType.Udp);

        try
        {
            socket.Blocking = false;

            socket.Bind(
                new IPEndPoint(
                    address,
                    endpoint.Port));

            _socket =
                socket;

            _listenEndpoint =
                endpoint;

            _running =
                true;
        }
        catch
        {
            socket.Dispose();

            throw;
        }
    }

    public void Stop()
    {
        if (_disposed)
        {
            return;
        }

        if (!_running)
        {
            return;
        }

        var connections =
            _connections.Values.ToArray();

        foreach (var pair in _connections)
        {
            if (_remoteConnectionIds.TryGetValue(
                    pair.Key,
                    out var remoteConnection))
            {
                TrySendControl(
                    pair.Value,
                    DisconnectMessage,
                    pair.Key,
                    remoteConnection);
            }
        }

        _connections.Clear();
        _connectionsByEndpoint.Clear();
        _remoteConnectionIds.Clear();

        _pendingOutbound.Clear();
        _pendingOutboundByEndpoint.Clear();
        _pendingInbound.Clear();

        _accepts.Clear();
        _disconnects.Clear();
        _packets.Clear();
        _polling = false;
        _connectResults.Clear();

        _socket?.Dispose();

        _socket =
            null;

        _listenEndpoint =
            null;

        _running =
            false;
    }

    public bool TryReceiveConnectResult(
        out NetworkTransportConnectResult result)
    {
        EnsureRunning();

        PumpIncoming();

        return _connectResults.TryDequeue(
            out result);
    }

    public ConnectionId Connect(
    NetworkEndpoint endpoint)
    {
        EnsureRunning();

        var remote =
            ResolveEndpoint(endpoint);

        if (_connectionsByEndpoint.ContainsKey(remote) ||
            _pendingOutboundByEndpoint.ContainsKey(remote) ||
            _pendingInbound.ContainsKey(remote))
        {
            throw new InvalidOperationException(
                $"A connection to '{endpoint.Host}:{endpoint.Port}' already exists.");
        }

        if (!HasConnectionCapacity() ||
            (long)_pendingOutbound.Count + _connectResults.Count >= _options.MaximumConnections)
        {
            throw new InvalidOperationException(
                "UDP transport connection limit reached.");
        }

        var connection =
            new ConnectionId(_nextConnectionId++);

        var timestamp =
            Stopwatch.GetTimestamp();

        var pending =
            new PendingOutboundConnection(
                remote,
                timestamp);

        _pendingOutbound.Add(
            connection,
            pending);

        _pendingOutboundByEndpoint.Add(
            remote,
            connection);

        try
        {
            SendControl(
                remote,
                ConnectRequestMessage,
                connection,
                ConnectionId.Invalid);
        }
        catch
        {
            RemovePendingOutbound(connection);
            throw;
        }

        return connection;
    }

    private void RemovePendingOutbound(
    ConnectionId connection)
    {
        if (!_pendingOutbound.Remove(
                connection,
                out var pending))
        {
            return;
        }

        _pendingOutboundByEndpoint.Remove(
            pending.Endpoint);
    }

    public bool TryAccept(
        out ConnectionId connection,
        out NetworkEndpoint remoteEndpoint)
    {
        EnsureRunning();

        PumpIncoming();

        if (_accepts.TryDequeue(
                out var pending))
        {
            connection =
                pending.Connection;

            remoteEndpoint =
                pending.RemoteEndpoint;

            return true;
        }

        connection =
            ConnectionId.Invalid;

        remoteEndpoint =
            default;

        return false;
    }

    public void Disconnect(
    ConnectionId connection)
    {
        EnsureRunning();

        if (_pendingOutbound.ContainsKey(connection))
        {
            RemovePendingOutbound(connection);
            return;
        }

        if (!_connections.TryGetValue(
                connection,
                out var endpoint))
        {
            return;
        }

        if (!_remoteConnectionIds.TryGetValue(
                connection,
                out var remoteConnection))
        {
            RemoveConnection(connection);
            return;
        }

        try
        {
            TrySendControl(
                endpoint,
                DisconnectMessage,
                connection,
                remoteConnection);
        }
        finally
        {
            RemoveConnection(connection);
        }
    }

    public bool TryReceiveDisconnect(
        out ConnectionId connection)
    {
        EnsureRunning();

        PumpIncoming();

        if (_disconnects.TryDequeue(
                out connection))
        {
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
                out var endpoint))
        {
            return false;
        }

        if (packet.Channel !=
            NetworkChannel.Unreliable || !packet.Id.IsValid)
        {
            return false;
        }

        var payloadLength =
            packet.Payload.Length;

        if (payloadLength > _options.MaximumDatagramSizeBytes - PacketHeaderSize)
        {
            return false;
        }

        var data =
            new byte[
                PacketHeaderSize +
                payloadLength];

        WriteHeader(
            data,
            PacketMessage,
            connection);

        BinaryPrimitives.WriteUInt16LittleEndian(
            data.AsSpan(12, 2),
            packet.Id.Value);

        data[14] =
            (byte)packet.Channel;

        BinaryPrimitives.WriteInt32LittleEndian(
            data.AsSpan(15, 4),
            payloadLength);

        packet.Payload.Span.CopyTo(
            data.AsSpan(
                PacketHeaderSize,
                payloadLength));

        try
        {
            _socket!.SendTo(
                data,
                SocketFlags.None,
                endpoint);

            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    public bool TryReceive(
        out ConnectionId connection,
        out NetworkPacket packet)
    {
        EnsureRunning();

        PumpIncoming();

        return _packets.TryDequeue(out connection, out packet);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        Stop();

        _disposed =
            true;
    }

    // All events generated by the one input batch are available to poll.
    bool ITransportPollScope.HasDeferredEstablishmentEvents => false;
    bool ITransportPollScope.HasDeferredDisconnectEvents => false;

    void ITransportPollScope.BeginPoll()
    {
        EnsureRunning();
        _polling = true;
        try
        {
            PumpIncomingBatch();
        }
        catch
        {
            _polling = false;
            throw;
        }
    }

    void ITransportPollScope.EndPoll() => _polling = false;

    private void PumpIncoming()
    {
        if (!_polling)
        {
            PumpIncomingBatch();
        }
    }

    private void PumpIncomingBatch()
    {
        var socket = _socket!;

        // A nonblocking receive also consumes zero-length datagrams. Checking
        // Available alone would mistake them for an empty socket.
        for (var i = 0; i < _options.MaximumDatagramsPerPoll; i++)
        {
            EndPoint remote = new IPEndPoint(IPAddress.Any, 0);
            int length;
            try
            {
                length = socket.ReceiveFrom(_receiveBuffer, SocketFlags.None, ref remote);
            }
            catch (SocketException exception)
                when (exception.SocketErrorCode == SocketError.WouldBlock)
            {
                break;
            }
            catch (SocketException exception)
                when (exception.SocketErrorCode is SocketError.ConnectionReset or SocketError.ConnectionRefused)
            {
                continue; // A UDP ICMP error is not a transport-wide failure.
            }

            if (remote is IPEndPoint endpoint)
            {
                ProcessDatagram(_receiveBuffer, length, endpoint);
            }
        }

        UpdatePendingConnections();
    }

    private void UpdatePendingConnections()
    {
        var now = Stopwatch.GetTimestamp();

        foreach (var pair in _pendingOutbound.ToArray())
        {
            var connection = pair.Key;
            var pending = pair.Value;

            if (HasElapsed(
                    pending.StartedTimestamp,
                    now,
                    ConnectTimeout))
            {
                RemovePendingOutbound(connection);

                _connectResults.Enqueue(
                    new NetworkTransportConnectResult(
                        connection,
                        NetworkTransportConnectStatus.Failed,
                        NetworkConnectionFailureReason.TimedOut));

                continue;
            }

            if (!HasElapsed(
                    pending.LastSentTimestamp,
                    now,
                    HandshakeRetryInterval))
            {
                continue;
            }

            var message = pending.RemoteConnection.IsValid
                ? ConnectConfirmMessage
                : ConnectRequestMessage;

            TrySendControl(
                pending.Endpoint,
                message,
                connection,
                pending.RemoteConnection);

            pending.LastSentTimestamp = now;
        }

        foreach (var pair in _pendingInbound.ToArray())
        {
            if (HasElapsed(
                    pair.Value.StartedTimestamp,
                    now,
                    ConnectTimeout))
            {
                _pendingInbound.Remove(pair.Key);
            }
        }
    }

    private void ProcessDatagram(
    byte[] buffer,
    int length,
    IPEndPoint remoteEndpoint)
    {
        if (length < HeaderSize || length > _options.MaximumDatagramSizeBytes)
        {
            return;
        }

        var span = buffer.AsSpan(0, length);

        if (BinaryPrimitives.ReadUInt16LittleEndian(span[..2]) != Magic ||
            span[2] != Version)
        {
            return;
        }

        var kind = span[3];

        var senderConnection = new ConnectionId(
            BinaryPrimitives.ReadUInt64LittleEndian(span[4..12]));

        if (!senderConnection.IsValid)
        {
            return;
        }

        if (kind == PacketMessage)
        {
            ProcessPacket(
                span,
                remoteEndpoint,
                senderConnection);

            return;
        }

        if (length != ControlHeaderSize)
        {
            return;
        }

        var targetConnection = new ConnectionId(
            BinaryPrimitives.ReadUInt64LittleEndian(span[12..20]));

        switch (kind)
        {
            case ConnectRequestMessage:
                ProcessConnectRequest(remoteEndpoint, senderConnection);
                break;

            case ConnectChallengeMessage:
                ProcessConnectChallenge(
                    remoteEndpoint,
                    senderConnection,
                    targetConnection);
                break;

            case ConnectConfirmMessage:
                ProcessConnectConfirm(
                    remoteEndpoint,
                    senderConnection,
                    targetConnection);
                break;

            case ConnectEstablishedMessage:
                ProcessConnectEstablished(
                    remoteEndpoint,
                    senderConnection,
                    targetConnection);
                break;

            case DisconnectMessage:
                ProcessDisconnect(
                    remoteEndpoint,
                    senderConnection,
                    targetConnection);
                break;
        }
    }

    private void ProcessConnectRequest(
    IPEndPoint remoteEndpoint,
    ConnectionId remoteConnection)
    {
        if (!remoteConnection.IsValid)
        {
            return;
        }

        if (_connectionsByEndpoint.TryGetValue(
                remoteEndpoint,
                out var existingConnection))
        {
            if (_remoteConnectionIds.TryGetValue(
                    existingConnection,
                    out var knownRemote) &&
                knownRemote == remoteConnection)
            {
                TrySendControl(
                    remoteEndpoint,
                    ConnectChallengeMessage,
                    existingConnection,
                    remoteConnection);
            }

            return;
        }

        if (_pendingInbound.TryGetValue(
                remoteEndpoint,
                out var existingPending))
        {
            if (existingPending.RemoteConnection == remoteConnection)
            {
                TrySendControl(
                    remoteEndpoint,
                    ConnectChallengeMessage,
                    existingPending.LocalConnection,
                    remoteConnection);
            }

            return;
        }

        if (!HasConnectionCapacity() || _pendingOutboundByEndpoint.ContainsKey(remoteEndpoint))
        {
            return;
        }

        var localConnection = new ConnectionId(_nextConnectionId++);

        _pendingInbound.Add(
            remoteEndpoint,
            new PendingInboundConnection(
                localConnection,
                remoteConnection,
                Stopwatch.GetTimestamp()));

        TrySendControl(
            remoteEndpoint,
            ConnectChallengeMessage,
            localConnection,
            remoteConnection);
    }

    private void ProcessConnectChallenge(
        IPEndPoint remoteEndpoint,
        ConnectionId remoteConnection,
        ConnectionId targetConnection)
    {
        if (!_pendingOutboundByEndpoint.TryGetValue(
                remoteEndpoint,
                out var localConnection))
        {
            return;
        }

        if (targetConnection != localConnection ||
            !_pendingOutbound.TryGetValue(
                localConnection,
                out var pending))
        {
            return;
        }

        if (!remoteConnection.IsValid)
        {
            return;
        }

        if (pending.RemoteConnection.IsValid &&
            pending.RemoteConnection != remoteConnection)
        {
            return;
        }

        pending.RemoteConnection = remoteConnection;
        pending.LastSentTimestamp = Stopwatch.GetTimestamp();

        TrySendControl(
            remoteEndpoint,
            ConnectConfirmMessage,
            localConnection,
            remoteConnection);
    }

    private void ProcessConnectConfirm(
        IPEndPoint remoteEndpoint,
        ConnectionId remoteConnection,
        ConnectionId targetConnection)
    {
        if (!_pendingInbound.TryGetValue(
                remoteEndpoint,
                out var pending))
        {
            if (_connectionsByEndpoint.TryGetValue(
                    remoteEndpoint,
                    out var existingConnection) &&
                existingConnection == targetConnection &&
                _remoteConnectionIds.TryGetValue(
                    existingConnection,
                    out var knownRemote) &&
                knownRemote == remoteConnection)
            {
                TrySendControl(
                    remoteEndpoint,
                    ConnectEstablishedMessage,
                    existingConnection,
                    remoteConnection);
            }

            return;
        }

        if (pending.LocalConnection != targetConnection ||
            pending.RemoteConnection != remoteConnection)
        {
            return;
        }

        _pendingInbound.Remove(remoteEndpoint);

        ActivateConnection(
            pending.LocalConnection,
            remoteEndpoint,
            pending.RemoteConnection);

        _accepts.Enqueue(
            new PendingAccept(
                pending.LocalConnection,
                new NetworkEndpoint(
                    remoteEndpoint.Address.ToString(),
                    remoteEndpoint.Port)));

        TrySendControl(
            remoteEndpoint,
            ConnectEstablishedMessage,
            pending.LocalConnection,
            pending.RemoteConnection);
    }

    private void ProcessConnectEstablished(
        IPEndPoint remoteEndpoint,
        ConnectionId remoteConnection,
        ConnectionId targetConnection)
    {
        if (!_pendingOutboundByEndpoint.TryGetValue(
                remoteEndpoint,
                out var localConnection))
        {
            return;
        }

        if (targetConnection != localConnection ||
            !_pendingOutbound.TryGetValue(
                localConnection,
                out var pending) ||
            pending.RemoteConnection != remoteConnection)
        {
            return;
        }

        RemovePendingOutbound(localConnection);

        ActivateConnection(
            localConnection,
            remoteEndpoint,
            remoteConnection);

        _connectResults.Enqueue(
            new NetworkTransportConnectResult(
                localConnection,
                NetworkTransportConnectStatus.Connected));
    }

    private void ProcessDisconnect(
        IPEndPoint remoteEndpoint,
        ConnectionId remoteConnection,
        ConnectionId targetConnection)
    {
        if (!_connectionsByEndpoint.TryGetValue(
                remoteEndpoint,
                out var localConnection) ||
            localConnection != targetConnection)
        {
            return;
        }

        if (!_remoteConnectionIds.TryGetValue(
                localConnection,
                out var knownRemote) ||
            knownRemote != remoteConnection)
        {
            return;
        }

        RemoveConnection(localConnection);
        _disconnects.Enqueue(localConnection);
    }

    private void ActivateConnection(
    ConnectionId localConnection,
    IPEndPoint endpoint,
    ConnectionId remoteConnection)
    {
        _connections.Add(
            localConnection,
            endpoint);

        _connectionsByEndpoint.Add(
            endpoint,
            localConnection);

        _remoteConnectionIds.Add(
            localConnection,
            remoteConnection);
    }

    private void ProcessPacket(
        ReadOnlySpan<byte> span,
        IPEndPoint remoteEndpoint,
        ConnectionId remoteConnection)
    {
        if (span.Length < PacketHeaderSize)
        {
            return;
        }

        if (!_connectionsByEndpoint.TryGetValue(
                remoteEndpoint,
                out var connection))
        {
            return;
        }

        if (!_remoteConnectionIds.TryGetValue(
                connection,
                out var knownRemote) ||
            knownRemote != remoteConnection)
        {
            return;
        }

        var packetId =
            new PacketId(
                BinaryPrimitives.ReadUInt16LittleEndian(
                    span.Slice(
                        12,
                        2)));

        if (!packetId.IsValid)
        {
            return;
        }

        var channel =
            (NetworkChannel)span[14];

        if (channel != NetworkChannel.Unreliable)
        {
            return;
        }

        var payloadLength =
            BinaryPrimitives.ReadInt32LittleEndian(
                span.Slice(
                    15,
                    4));

        if (payloadLength < 0 || payloadLength != span.Length - PacketHeaderSize)
        {
            return;
        }

        // UDP has no receive backpressure; drop without allocating when full.
        _packets.TryEnqueue(connection, packetId, channel,
            span.Slice(PacketHeaderSize, payloadLength));
    }

    private void RemoveConnection(
        ConnectionId connection)
    {
        _remoteConnectionIds.Remove(connection);

        if (!_connections.Remove(
                connection,
                out var endpoint))
        {
            return;
        }

        _connectionsByEndpoint.Remove(endpoint);
        _packets.Remove(connection);

        var count = _accepts.Count;
        for (var i = 0; i < count; i++)
        {
            var pending = _accepts.Dequeue();
            if (pending.Connection != connection)
            {
                _accepts.Enqueue(pending);
            }
        }

    }

    private void SendControl(
    IPEndPoint endpoint,
    byte kind,
    ConnectionId localConnection,
    ConnectionId remoteConnection)
    {
        var data =
            new byte[ControlHeaderSize];

        BinaryPrimitives.WriteUInt16LittleEndian(
            data.AsSpan(0, 2),
            Magic);

        data[2] = Version;
        data[3] = kind;

        BinaryPrimitives.WriteUInt64LittleEndian(
            data.AsSpan(4, 8),
            localConnection.Value);

        BinaryPrimitives.WriteUInt64LittleEndian(
            data.AsSpan(12, 8),
            remoteConnection.Value);

        _socket!.SendTo(
            data,
            SocketFlags.None,
            endpoint);
    }

    private bool TrySendControl(
    IPEndPoint endpoint,
    byte kind,
    ConnectionId localConnection,
    ConnectionId remoteConnection)
    {
        try
        {
            SendControl(
                endpoint,
                kind,
                localConnection,
                remoteConnection);

            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    private static bool HasElapsed(
    long start,
    long end,
    TimeSpan duration)
    {
        var elapsed =
            (double)(end - start) /
            Stopwatch.Frequency;

        return elapsed >= duration.TotalSeconds;
    }

    private static void WriteHeader(
        byte[] data,
        byte kind,
        ConnectionId connection)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(
            data.AsSpan(0, 2),
            Magic);

        data[2] =
            Version;

        data[3] =
            kind;

        BinaryPrimitives.WriteUInt64LittleEndian(
            data.AsSpan(4, 8),
            connection.Value);
    }

    private static IPEndPoint ResolveEndpoint(
        NetworkEndpoint endpoint)
    {
        if (endpoint.Uri is not null)
        {
            throw new NotSupportedException(
                "UDP transport supports host/port endpoints only.");
        }

        return new IPEndPoint(
            ResolveIPv4(
                endpoint.Host),
            endpoint.Port);
    }

    private static IPAddress ResolveIPv4(
        string host)
    {
        if (IPAddress.TryParse(
                host,
                out var parsed) &&
            parsed.AddressFamily ==
            AddressFamily.InterNetwork)
        {
            return parsed;
        }

        var addresses =
            Dns.GetHostAddresses(
                host);

        foreach (var address in
                 addresses)
        {
            if (address.AddressFamily ==
                AddressFamily.InterNetwork)
            {
                return address;
            }
        }

        throw new InvalidOperationException(
            $"Host '{host}' does not resolve to an IPv4 address.");
    }

    private void EnsureRunning()
    {
        EnsureNotDisposed();

        if (!_running)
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
    private sealed class PendingOutboundConnection
    {
        public PendingOutboundConnection(
            IPEndPoint endpoint,
            long timestamp)
        {
            Endpoint = endpoint;
            StartedTimestamp = timestamp;
            LastSentTimestamp = timestamp;
        }

        public IPEndPoint Endpoint { get; }

        public ConnectionId RemoteConnection { get; set; }

        public long StartedTimestamp { get; }

        public long LastSentTimestamp { get; set; }
    }

    private sealed record PendingInboundConnection(
        ConnectionId LocalConnection,
        ConnectionId RemoteConnection,
        long StartedTimestamp);
    private readonly record struct PendingAccept(
        ConnectionId Connection,
        NetworkEndpoint RemoteEndpoint);

}