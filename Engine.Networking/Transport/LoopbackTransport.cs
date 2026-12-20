using Engine.Networking.Connections;
using Engine.Networking.Packets;

namespace Engine.Networking.Transport;

public sealed class LoopbackTransport :
    INetworkTransport
{
    private static readonly object Sync =
        new();

    public NetworkTransportCapabilities Capabilities =>
    NetworkTransportCapabilities.Reliable |
    NetworkTransportCapabilities.Unreliable;



    private static readonly Dictionary<
        NetworkListenEndpoint,
        LoopbackTransport> Transports =
        new();

    private readonly BoundedPacketQueue _incoming;
    private readonly LoopbackTransportOptions _options;

    private readonly Dictionary<
        ConnectionId,
        PeerConnection> _peers =
        new();

    private readonly Queue<NetworkTransportConnectResult> _connectResults = new();

    private readonly Queue<PendingAccept> _accepts =
        new();

    private readonly Queue<ConnectionId> _disconnects =
        new();

    private ulong _nextConnectionId = 1;

    private NetworkListenEndpoint? _listenEndpoint;

    private bool _running;
    private bool _disposed;

    public LoopbackTransport() : this(new LoopbackTransportOptions())
    {
    }

    public LoopbackTransport(LoopbackTransportOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        _options = options;
        _incoming = new BoundedPacketQueue(options.ReceiveQueueCapacity,
            options.MaximumReceiveQueueBytes, options.MaximumTotalReceiveQueueBytes);
    }

    private bool HasConnectionCapacity() =>
        (long)_peers.Count + _disconnects.Count < _options.MaximumConnections;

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
                "Loopback transport requires a local listen endpoint.",
                nameof(listenEndpoint));
        }

        lock (Sync)
        {
            if (Transports.ContainsKey(endpoint))
            {
                throw new InvalidOperationException(
                    $"A loopback transport is already listening on '{endpoint.Host}:{endpoint.Port}'.");
            }

            Transports.Add(
                endpoint,
                this);

            _listenEndpoint =
                endpoint;

            _running =
                true;
        }
    }

    public void Stop()
    {
        if (_disposed)
        {
            return;
        }

        lock (Sync)
        {
            if (!_running)
            {
                return;
            }

            foreach (var pair in
                     _peers.ToArray())
            {
                var peer =
                    pair.Value;

                peer.Transport._disconnects.Enqueue(
                    peer.Connection);

                peer.Transport._incoming.Remove(
                    peer.Connection);

                peer.Transport._peers.Remove(
                    peer.Connection);

                peer.Transport.RemovePendingAccept(
                    peer.Connection);
            }

            _incoming.Clear();
            _peers.Clear();
            _accepts.Clear();
            _disconnects.Clear();
            _connectResults.Clear();

            if (_listenEndpoint.HasValue &&
                Transports.TryGetValue(
                    _listenEndpoint.Value,
                    out var registered) &&
                ReferenceEquals(
                    registered,
                    this))
            {
                Transports.Remove(
                    _listenEndpoint.Value);
            }

            _listenEndpoint = null;
            _running = false;

        }
    }

    public bool TryReceiveConnectResult(
out NetworkTransportConnectResult result)
    {
        EnsureRunning();

        lock (Sync)
        {
            if (_connectResults.TryDequeue(
                    out result))
            {
                return true;
            }
        }

        result = default;
        return false;
    }

    public ConnectionId Connect(
        NetworkEndpoint endpoint)
    {
        EnsureRunning();

        lock (Sync)
        {
            if (endpoint.Uri is not null)
            {
                throw new NotSupportedException(
                    "Loopback transport supports host/port endpoints only.");
            }

            var remoteListenEndpoint =
                new NetworkListenEndpoint(
                    endpoint.Host,
                    endpoint.Port);

            if (!Transports.TryGetValue(
                    remoteListenEndpoint,
                    out var remoteTransport))
            {
                throw new InvalidOperationException(
                    $"No loopback transport is listening on '{endpoint.Host}:{endpoint.Port}'.");
            }

            if (ReferenceEquals(
                    remoteTransport,
                    this))
            {
                throw new InvalidOperationException(
                    "A loopback transport cannot connect to itself.");
            }

            if (!remoteTransport._running)
            {
                throw new InvalidOperationException(
                    "Remote loopback transport is not running.");
            }

            if (!HasConnectionCapacity() || !remoteTransport.HasConnectionCapacity() ||
                _connectResults.Count >= _options.MaximumConnections)
            {
                throw new InvalidOperationException("Loopback transport connection limit reached.");
            }

            var localConnection =
                new ConnectionId(
                    _nextConnectionId++);

            var remoteConnection =
                new ConnectionId(
                    remoteTransport._nextConnectionId++);

            _connectResults.Enqueue(
                new NetworkTransportConnectResult(
                    localConnection,
                    NetworkTransportConnectStatus.Connected));

            _peers.Add(
                localConnection,
                new PeerConnection(
                    remoteTransport,
                    remoteConnection));

            remoteTransport._peers.Add(
                remoteConnection,
                new PeerConnection(
                    this,
                    localConnection));

            var localListenEndpoint =
                _listenEndpoint!.Value;

            remoteTransport._accepts.Enqueue(
                new PendingAccept(
                    remoteConnection,
                    new NetworkEndpoint(
                        localListenEndpoint.Host,
                        localListenEndpoint.Port)));

            return localConnection;
        }
    }

    public bool TryAccept(
        out ConnectionId connection,
        out NetworkEndpoint remoteEndpoint)
    {
        EnsureRunning();

        lock (Sync)
        {
            if (_accepts.TryDequeue(
                    out var pending))
            {
                connection =
                    pending.Connection;

                remoteEndpoint =
                    pending.RemoteEndpoint;

                return true;
            }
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

        lock (Sync)
        {
            _incoming.Remove(
                connection);
            RemovePendingAccept(connection);

            if (!_peers.Remove(
                    connection,
                    out var peer))
            {
                return;
            }

            peer.Transport._disconnects.Enqueue(
                peer.Connection);

            peer.Transport._incoming.Remove(
                peer.Connection);

            peer.Transport._peers.Remove(
                peer.Connection);

            peer.Transport.RemovePendingAccept(
                peer.Connection);
        }
    }

    public bool TryReceiveDisconnect(
        out ConnectionId connection)
    {
        EnsureRunning();

        lock (Sync)
        {
            if (_disconnects.TryDequeue(
                    out connection))
            {
                return true;
            }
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

        lock (Sync)
        {
            if (!packet.Id.IsValid ||
                packet.Channel is not (NetworkChannel.Reliable or NetworkChannel.Unreliable) ||
                packet.Payload.Length > _options.MaximumPayloadSizeBytes ||
                !_peers.TryGetValue(connection, out var peer) ||
                packet.Payload.Length > peer.Transport._options.MaximumPayloadSizeBytes)
            {
                return false;
            }

            return peer.Transport._incoming.TryEnqueue(peer.Connection, packet.Id,
                packet.Channel, packet.Payload.Span);
        }
    }

    public bool TryReceive(
        out ConnectionId connection,
        out NetworkPacket packet)
    {
        EnsureRunning();

        lock (Sync)
        {
            return _incoming.TryDequeue(out connection, out packet);
        }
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

    private void RemovePendingAccept(
        ConnectionId connection)
    {
        if (_accepts.Count == 0)
        {
            return;
        }

        var remaining =
            new Queue<PendingAccept>(
                _accepts.Count);

        while (_accepts.TryDequeue(
                   out var pending))
        {
            if (pending.Connection != connection)
            {
                remaining.Enqueue(
                    pending);
            }
        }

        while (remaining.TryDequeue(
                   out var pending))
        {
            _accepts.Enqueue(
                pending);
        }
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

    private readonly record struct PeerConnection(
        LoopbackTransport Transport,
        ConnectionId Connection);

    private readonly record struct PendingAccept(
        ConnectionId Connection,
        NetworkEndpoint RemoteEndpoint);
}