using Engine.Networking.Connections;
using Engine.Networking.Packets;
using Engine.Networking.Transport;

namespace Engine.Networking.Sessions;

public sealed class NetworkSession :
    IDisposable
{
    private readonly INetworkTransport _transport;
    private NetworkListenEndpoint? _listenEndpoint;
    private readonly Dictionary<ConnectionId,NetworkConnection> _connections = new();

    public event Action<NetworkConnection,NetworkConnectionFailureReason>? ConnectionFailed;

    private bool _started;
    private bool _disposed;

    public NetworkSession(
        INetworkTransport transport)
    {
        ArgumentNullException.ThrowIfNull(
            transport);

        _transport =
            transport;
    }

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

    [Obsolete("Use ListenEndpoint instead.")]
    public NetworkEndpoint LocalEndpoint
    {
        get
        {
            EnsureStarted();

            if (_listenEndpoint is not { } endpoint)
            {
                throw new InvalidOperationException(
                    "Network session has no local listen endpoint.");
            }

            return new NetworkEndpoint(
                endpoint.Host,
                endpoint.Port);
        }
    }

    public IReadOnlyCollection<NetworkConnection> Connections =>
        _connections.Values;

    public void Start(
        NetworkListenEndpoint? listenEndpoint = null)
    {
        EnsureNotDisposed();

        if (_started)
        {
            throw new InvalidOperationException(
                "Network session is already started.");
        }

        _transport.Start(
            listenEndpoint);

        _listenEndpoint =
            listenEndpoint;

        _started =
            true;
    }

    [Obsolete("Use Start(NetworkListenEndpoint?) instead.")]
    public void Start(
        NetworkEndpoint endpoint)
    {
        if (endpoint.Uri is not null)
        {
            throw new ArgumentException(
                "A remote URI cannot be used as a local listen endpoint.",
                nameof(endpoint));
        }

        Start(
            new NetworkListenEndpoint(
                endpoint.Host,
                endpoint.Port));
    }

    public NetworkConnection Connect(
        NetworkEndpoint endpoint)
    {
        EnsureStarted();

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

    public bool Disconnect(
    ConnectionId connection)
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

        _transport.Disconnect(connection);

        networkConnection.State =
            NetworkConnectionState.Disconnected;

        if (wasConnected)
        {
            ConnectionDisconnected?.Invoke(
                networkConnection);
        }

        return true;
    }

    public bool Send(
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

        return _transport.TryReceive(
            out connection,
            out packet);
    }

    public void Update()
    {
        EnsureStarted();

        // 1. Outbound connection results.
        while (_transport.TryReceiveConnectResult(
                   out var result))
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

                ConnectionConnected?.Invoke(
                    connection);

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
        while (_transport.TryAccept(
                   out var connectionId,
                   out var remoteEndpoint))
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

            ConnectionAccepted?.Invoke(
                connection);
        }

        // 3. Remote disconnects.
        while (_transport.TryReceiveDisconnect(
                   out var disconnected))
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
                ConnectionDisconnected?.Invoke(
                    connection);
            }
        }

        // 4. Packets.
        while (_transport.TryReceive(
                   out var connectionId,
                   out var packet))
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

            PacketReceived?.Invoke(
                connectionId,
                packet);
        }
    }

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
        if (!_started)
        {
            return;
        }

        var connections =
            _connections.Values.ToArray();

        _connections.Clear();

        foreach (var connection in connections)
        {
            if (connection.State ==
                NetworkConnectionState.Failed)
            {
                continue;
            }

            var wasConnected =
                connection.State ==
                NetworkConnectionState.Connected;

            connection.State =
                wasConnected
                    ? NetworkConnectionState.Disconnecting
                    : NetworkConnectionState.Disconnected;

            _transport.Disconnect(
                connection.Id);

            connection.State =
                NetworkConnectionState.Disconnected;

            if (wasConnected)
            {
                ConnectionDisconnected?.Invoke(
                    connection);
            }
        }

        _connections.Clear();

        _transport.Stop();

        _listenEndpoint =
            null;

        _started =
            false;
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

        Stop();

        _transport.Dispose();

        _disposed =
            true;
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