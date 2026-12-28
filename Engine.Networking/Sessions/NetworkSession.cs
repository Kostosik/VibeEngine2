using Engine.Core.Time;
using Engine.Networking.Connections;
using Engine.Networking.Packets;
using Engine.Networking.Protocol;
using Engine.Networking.Transport;

namespace Engine.Networking.Sessions;

public sealed class NetworkSession :
    IDisposable
{
    private readonly INetworkTransport _transport;
    private readonly NetworkSessionPollOptions _pollOptions = new();

    public NetworkSessionPollOptions PollOptions
    {
        get => _pollOptions;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            value.Validate();
            _pollOptions = value;
        }
    }
    private NetworkListenEndpoint? _listenEndpoint;
    private readonly Dictionary<ConnectionId,NetworkConnection> _connections = new();

    public event Action<NetworkConnection,NetworkConnectionFailureReason>? ConnectionFailed;

    private bool _started;
    private bool _disposed;
    private bool _updating;
    private bool _stopping;

    public NetworkSession(
        INetworkTransport transport)
    {
        ArgumentNullException.ThrowIfNull(
            transport);

        _transport =
            transport;
    }

    public NetworkSession(
        INetworkTransport transport,
        NetworkProtocolOptions protocolOptions)
        : this(transport, protocolOptions, new StopwatchClock())
    {
    }

    internal NetworkSession(
        INetworkTransport transport,
        NetworkProtocolOptions protocolOptions,
        IClock clock)
        : this(transport)
    {
        ArgumentNullException.ThrowIfNull(protocolOptions);
        ArgumentNullException.ThrowIfNull(clock);

        if ((_transport.Capabilities & NetworkTransportCapabilities.Reliable) == 0)
        {
            throw new ArgumentException(
                "The peer protocol requires reliable ordered delivery.",
                nameof(transport));
        }

        Protocol = new NetworkPeerProtocol(
            protocolOptions,
            SendControl,
            id => DisconnectCore(id, NetworkPeerCloseReason.LocalDisconnect),
            clock);
    }

    /// <summary>
    /// Optional client/server protocol. Null preserves raw transport semantics.
    /// </summary>
    public NetworkPeerProtocol? Protocol { get; }
    public NetworkTransportCapabilities TransportCapabilities =>
    _transport.Capabilities;
    public bool IsStarted =>
        _started;

    public NetworkListenEndpoint? ListenEndpoint
    {
        get
        {
            EnsureStarted();
            return _listenEndpoint;
        }
    }

    public IReadOnlyCollection<NetworkConnection> Connections =>
        _connections.Values;

    [Obsolete("Use Start(NetworkListenEndpoint?) instead.")]
    public void Start(NetworkEndpoint endpoint)
    {
        if (endpoint.Uri is not null)
        {
            throw new ArgumentException(
                "A remote URI cannot be used as a local listen endpoint.",
                nameof(endpoint));
        }

        Start(new NetworkListenEndpoint(
            endpoint.Host,
            endpoint.Port));
    }

    public void Start(
        NetworkListenEndpoint? listenEndpoint = null)
    {
        EnsureNotDisposed();

        if (_started || _updating || _stopping)
        {
            throw new InvalidOperationException(
                "Network session is already started or processing a lifecycle operation.");
        }

        _transport.Start(listenEndpoint);
        Protocol?.Start();

        _listenEndpoint = listenEndpoint;
        _started = true;
    }

    public NetworkConnection Connect(
        NetworkEndpoint endpoint)
    {
        EnsureStarted();

        if (_stopping)
        {
            throw new InvalidOperationException("Network session is stopping.");
        }

        if (Protocol is { Role: NetworkProtocolRole.Server })
        {
            throw new InvalidOperationException(
                "A server protocol session accepts inbound connections only.");
        }

        if (Protocol is { Role: NetworkProtocolRole.Client } &&
            _connections.Count != 0)
        {
            throw new InvalidOperationException(
                "A client protocol session supports one server connection.");
        }

        if (TryGetConnection(
                endpoint,
                out _))
        {
            throw new InvalidOperationException(
                $"A connection to '{endpoint.Host}:{endpoint.Port}' already exists.");
        }

        var connectionId =
     _transport.Connect(
         endpoint);

        if (!connectionId.IsValid)
        {
            throw new InvalidOperationException(
                "Network transport returned an invalid connection ID.");
        }

        if (_connections.ContainsKey(
                connectionId))
        {
            throw new InvalidOperationException(
                $"Network transport returned an already registered connection ID '{connectionId.Value}'.");
        }

        var connection =
            new NetworkConnection(
                connectionId,
                endpoint,
                NetworkConnectionDirection.Outbound);

        _connections.Add(
            connectionId,
            connection);

        return connection;
    }

    /// <summary>
    /// Requests graceful protocol disconnect for an established peer. Raw or
    /// still-connecting connections are disconnected immediately.
    /// </summary>
    public bool Disconnect(ConnectionId connection)
    {
        EnsureStarted();

        if (Protocol is { } protocol &&
            protocol.TryGetPeer(connection, out _))
        {
            return protocol.RequestDisconnect(connection);
        }

        return DisconnectCore(connection, NetworkPeerCloseReason.LocalDisconnect);
    }

    private bool DisconnectCore(
        ConnectionId connection,
        NetworkPeerCloseReason reason)
    {
        EnsureStarted();

        if (!_connections.TryGetValue(
                connection,
                out var networkConnection))
        {
            return false;
        }

        if (networkConnection.State !=
                NetworkConnectionState.Connecting &&
            networkConnection.State !=
                NetworkConnectionState.Connected)
        {
            return false;
        }

        _connections.Remove(connection);

        var wasConnected =
            networkConnection.State ==
            NetworkConnectionState.Connected;

        networkConnection.State =
            wasConnected
                ? NetworkConnectionState.Disconnecting
                : NetworkConnectionState.Disconnected;

        try
        {
            _transport.Disconnect(connection);
        }
        finally
        {
            networkConnection.State = NetworkConnectionState.Disconnected;

            if (wasConnected)
            {
                NotifyDisconnected(networkConnection, reason);
            }
        }

        return true;
    }

    public bool Send(
        ConnectionId connection,
        NetworkPacket packet)
    {
        EnsureStarted();

        if (Protocol is { } protocol &&
            (packet.Id == ProtocolMessageSerializer.ControlPacketId ||
             !protocol.TryGetClientId(connection, out _)))
        {
            return false;
        }

        return SendCore(connection, packet);
    }

    // Only the protocol controller can emit control messages.
    private bool SendControl(
        ConnectionId connection,
        NetworkPacket packet)
    {
        if (packet.Id != ProtocolMessageSerializer.ControlPacketId ||
            packet.Channel != NetworkChannel.Reliable)
        {
            return false;
        }

        return SendCore(connection, packet);
    }

    private bool SendCore(
        ConnectionId connection,
        NetworkPacket packet)
    {
        EnsureStarted();

        if (!_connections.TryGetValue(
                connection,
                out var networkConnection))
        {
            return false;
        }

        if (networkConnection.State !=
            NetworkConnectionState.Connected)
        {
            return false;
        }

        var capability =
    packet.Channel switch
    {
        NetworkChannel.Reliable =>
            NetworkTransportCapabilities.Reliable,

        NetworkChannel.Unreliable =>
            NetworkTransportCapabilities.Unreliable,

        _ =>
            NetworkTransportCapabilities.None
    };

        if ((_transport.Capabilities & capability) == 0)
        {
            return false;
        }

        return _transport.Send(
            connection,
            packet);
    }

    public bool TryReceive(
        out ConnectionId connection,
        out NetworkPacket packet)
    {
        EnsureStarted();

        if (Protocol is not null)
        {
            throw new InvalidOperationException(
                "Protocol sessions receive application packets through Update and PacketReceived.");
        }

        return _transport.TryReceive(
            out connection,
            out packet);
    }

    public void Update()
    {
        EnsureStarted();

        if (_updating || _stopping)
        {
            throw new InvalidOperationException(
                "Network session updates cannot be reentrant.");
        }

        _updating = true;

        var scope = _transport as ITransportPollScope;
        try
        {
            scope?.BeginPoll();
            try
            {
                UpdateCore(scope);
            }
            finally
            {
                scope?.EndPoll();
            }
        }
        finally
        {
            _updating = false;
        }
    }

    private void UpdateCore(ITransportPollScope? scope)
    {
        var limit = _pollOptions.MaximumLifecycleEventsPerKind;
        var outboundCount = 0;
        // Count all events, including invalid or stale IDs.
        for (; outboundCount < limit && _started &&
             _transport.TryReceiveConnectResult(out var result); outboundCount++)
        {
            if (!result.Connection.IsValid)
            {
                continue;
            }

            if (!_connections.TryGetValue(
                    result.Connection,
                    out var connection))
            {
                continue;
            }

            if (connection.Direction !=
                    NetworkConnectionDirection.Outbound ||
                connection.State !=
                    NetworkConnectionState.Connecting)
            {
                continue;
            }

            if (result.Status ==
                NetworkTransportConnectStatus.Connected)
            {
                connection.FailureReason = null;

                connection.State =
                    NetworkConnectionState.Connected;

                NotifyEstablished(connection, ConnectionConnected);

                continue;
            }

            var reason =
                result.FailureReason ??
                NetworkConnectionFailureReason.Unknown;

            connection.FailureReason = reason;

            connection.State =
                NetworkConnectionState.Failed;

            try
            {
                ConnectionFailed?.Invoke(
                    connection,
                    reason);
            }
            finally
            {
                _connections.Remove(
                    connection.Id);
            }
        }

        // 2. Inbound connections.
        var acceptCount = 0;
        for (; acceptCount < limit && _started &&
             _transport.TryAccept(out var connectionId, out var remoteEndpoint); acceptCount++)
        {
            if (!connectionId.IsValid ||
                _connections.ContainsKey(connectionId))
            {
                continue;
            }

            var connection =
                new NetworkConnection(
                    connectionId,
                    remoteEndpoint,
                    NetworkConnectionDirection.Inbound);

            connection.State =
                NetworkConnectionState.Connected;

            _connections.Add(
                connectionId,
                connection);

            NotifyEstablished(connection, ConnectionAccepted);
        }

        // Preserve lifecycle ordering if we deferred establishment events.
        // A disconnect for an as-yet unpublished connection must not be lost.
        var establishmentDrained = outboundCount < limit && acceptCount < limit &&
            scope?.HasDeferredEstablishmentEvents != true;
        var disconnectCount = 0;
        // 3. Remote disconnects.
        for (; establishmentDrained && disconnectCount < limit && _started &&
             _transport.TryReceiveDisconnect(out var disconnected); disconnectCount++)
        {
            if (!_connections.Remove(
                    disconnected,
                    out var connection))
            {
                continue;
            }

            var wasConnected =
                connection.State ==
                NetworkConnectionState.Connected;

            connection.State =
                NetworkConnectionState.Disconnected;

            if (wasConnected)
            {
                NotifyDisconnected(
                    connection,
                    NetworkPeerCloseReason.TransportDisconnected);
            }
        }

        // 4. Protocol deadlines. A late packet cannot revive an expired peer.
        if (_started)
        {
            Protocol?.Update();
        }

        // Do not consume data belonging to a deferred accept/connect result.
        if (!establishmentDrained || disconnectCount == limit ||
            scope?.HasDeferredDisconnectEvents == true)
        {
            return;
        }

        // 5. Packets.
        for (var i = 0; i < _pollOptions.MaximumPacketsPerUpdate && _started &&
             _transport.TryReceive(out var connectionId, out var packet); i++)
        {
            if (!_connections.TryGetValue(
                    connectionId,
                    out var connection))
            {
                continue;
            }

            if (connection.State !=
                NetworkConnectionState.Connected)
            {
                continue;
            }

            if (Protocol is { } protocol)
            {
                if (packet.Id == ProtocolMessageSerializer.ControlPacketId)
                {
                    var wasAdmitted = protocol.TryGetClientId(connectionId, out _);

                    try
                    {
                        protocol.HandleControlPacket(connectionId, packet);
                    }
                    finally
                    {
                        // Publish readiness after protocol admission callbacks, so
                        // application participants may be initialized before replication.
                        if (!wasAdmitted &&
                            protocol.TryGetClientId(connectionId, out _) &&
                            IsCurrentConnected(connection))
                        {
                            ApplicationConnectionReady?.Invoke(connection);
                        }
                    }

                    continue;
                }

                if (!protocol.TryGetClientId(connectionId, out _))
                {
                    continue;
                }
            }

            PacketReceived?.Invoke(
                connectionId,
                packet);
        }
    }

    private void NotifyEstablished(
        NetworkConnection connection,
        Action<NetworkConnection>? transportEvent)
    {
        // Publish the raw connection first. Its handlers cannot send game
        // packets in protocol mode, even before the peer has been created.
        // Run internal bookkeeping even when a user transport handler throws.
        try
        {
            transportEvent?.Invoke(connection);
        }
        finally
        {
            if (IsCurrentConnected(connection))
            {
                if (Protocol is { } protocol)
                {
                    protocol.OnTransportConnected(connection);
                }
                else
                {
                    ApplicationConnectionReady?.Invoke(connection);
                }
            }
        }
    }

    private bool IsCurrentConnected(NetworkConnection connection) =>
        _started &&
        !_stopping &&
        connection.State == NetworkConnectionState.Connected &&
        _connections.TryGetValue(connection.Id, out var current) &&
        ReferenceEquals(connection, current);

    private void NotifyDisconnected(
        NetworkConnection connection,
        NetworkPeerCloseReason reason)
    {
        try
        {
            Protocol?.OnTransportDisconnected(connection, reason);
        }
        finally
        {
            ConnectionDisconnected?.Invoke(connection);
        }
    }

    /// <summary>
    /// Raised when a connection can exchange application packets. In raw mode
    /// this follows transport establishment; in protocol mode it follows admission.
    /// </summary>
    public event Action<NetworkConnection>? ApplicationConnectionReady;

    public event Action<
        NetworkConnection>? ConnectionConnected;

    public event Action<
        NetworkConnection>? ConnectionAccepted;

    public event Action<
        NetworkConnection>? ConnectionDisconnected;

    public event Action<
        ConnectionId,
        NetworkPacket>? PacketReceived;

    public void Stop()
    {
        if (!_started || _stopping)
        {
            return;
        }

        _stopping = true;
        var connections = _connections.Values.ToArray();
        _connections.Clear();
        List<Exception>? errors = null;

        try
        {
            foreach (var connection in connections)
            {
                if (connection.State == NetworkConnectionState.Failed)
                {
                    continue;
                }

                var wasConnected =
                    connection.State == NetworkConnectionState.Connected;

                connection.State = wasConnected
                    ? NetworkConnectionState.Disconnecting
                    : NetworkConnectionState.Disconnected;

                try
                {
                    _transport.Disconnect(connection.Id);
                }
                catch (Exception exception)
                {
                    (errors ??= new()).Add(exception);
                }
                finally
                {
                    connection.State = NetworkConnectionState.Disconnected;

                    if (wasConnected)
                    {
                        try
                        {
                            NotifyDisconnected(
                                connection,
                                NetworkPeerCloseReason.SessionStopped);
                        }
                        catch (Exception exception)
                        {
                            (errors ??= new()).Add(exception);
                        }
                    }
                }
            }

            try
            {
                _transport.Stop();
            }
            catch (Exception exception)
            {
                (errors ??= new()).Add(exception);
            }
        }
        finally
        {
            _connections.Clear();
            _listenEndpoint = null;
            _started = false;
            _stopping = false;
            Protocol?.Stop();
        }

        if (errors is { Count: 1 })
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo
                .Capture(errors[0]).Throw();
        }

        if (errors is { Count: > 1 })
        {
            throw new AggregateException("Network session cleanup failed.", errors);
        }
    }

    public bool TryGetConnection(
    ConnectionId id,
    out NetworkConnection? connection)
    {
        EnsureStarted();

        return _connections.TryGetValue(
            id,
            out connection);
    }

    public bool TryGetConnection(
        NetworkEndpoint endpoint,
        out NetworkConnection? connection)
    {
        EnsureStarted();

        foreach (var candidate in
                 _connections.Values)
        {
            if (candidate.Endpoint ==
                endpoint)
            {
                connection =
                    candidate;

                return true;
            }
        }

        connection =
            null;

        return false;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        if (_stopping)
        {
            throw new InvalidOperationException("Network session is already stopping.");
        }

        try
        {
            Stop();
        }
        finally
        {
            _disposed = true;
            _transport.Dispose();
        }
    }

    private void EnsureStarted()
    {
        EnsureNotDisposed();

        if (!_started)
        {
            throw new InvalidOperationException(
                "Network session has not been started.");
        }
    }

    private void EnsureNotDisposed()
    {
        ObjectDisposedException.ThrowIf(
            _disposed,
            this);
    }
}