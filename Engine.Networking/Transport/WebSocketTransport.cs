using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Threading.Channels;
using Engine.Networking.Connections;
using Engine.Networking.Packets;

namespace Engine.Networking.Transport;

/// <summary>
/// Reliable, message-oriented transport implemented with WebSockets.
/// The HTTP listener and WebSocket upgrade are owned by a hosting adapter.
/// </summary>
public sealed class WebSocketTransport : INetworkTransport
{
    private readonly object _sync = new();
    private readonly ConcurrentDictionary<ConnectionId, ConnectionContext> _connections = new();
    private readonly Queue<NetworkTransportConnectResult> _connectResults = new();
    private readonly Queue<PendingAccept> _accepts = new();
    private readonly Queue<ConnectionId> _disconnects = new();
    // Counts notifications that have not been delivered to the owner. A closed
    // connection still occupies one slot until all its notifications are read.
    private readonly Dictionary<ConnectionId, int> _pendingEvents = new();
    private ulong _receiveCursor;
    private readonly WebSocketTransportOptions _options;

    private long _nextConnectionId;
    private int _running;
    private int _disposed;

    public WebSocketTransport(
        WebSocketTransportOptions? options = null)
    {
        _options = options ?? new WebSocketTransportOptions();
        _options.Validate();
    }

    public NetworkTransportCapabilities Capabilities =>
        NetworkTransportCapabilities.Reliable;

    public bool IsRunning =>
        Volatile.Read(ref _running) != 0;

    public void Start(
        NetworkListenEndpoint? listenEndpoint)
    {
        EnsureNotDisposed();

        if (listenEndpoint.HasValue)
        {
            throw new NotSupportedException(
                "WebSocketTransport does not bind a listener. Configure the HTTP/WebSocket listener in the hosting adapter and call Start() without a listen endpoint.");
        }

        lock (_sync)
        {
            if (_running != 0)
            {
                throw new InvalidOperationException(
                    "Transport is already running.");
            }

            ClearQueues();
            Volatile.Write(ref _running, 1);
        }
    }

    public void Stop()
    {
        ConnectionContext[] connections;

        lock (_sync)
        {
            if (_running == 0)
            {
                return;
            }

            Volatile.Write(ref _running, 0);

            connections = _connections.Values.ToArray();
            foreach (var context in connections)
            {
                context.SuppressDisconnect = true;
                context.CloseRequested = true;
            }

            // Keep closing contexts registered until their I/O tasks finish.
            ClearQueues();
        }

        foreach (var connection in connections)
        {
            connection.Outgoing.Writer.TryComplete();

            try
            {
                connection.Cancellation.Cancel();
            }
            catch (Exception)
            {
            }

            AbortSocket(connection.Socket);
        }
    }

    public ConnectionId Connect(
        NetworkEndpoint endpoint)
    {
        EnsureRunning();

        if (endpoint.Uri is not { } uri ||
            uri.Scheme is not ("ws" or "wss"))
        {
            throw new ArgumentException(
                "WebSocket connections require an absolute ws:// or wss:// URI endpoint.",
                nameof(endpoint));
        }

        var socket = new ClientWebSocket();
        var context = CreateConnection(socket);

        try
        {
            if (!TryRegister(context))
            {
                throw new InvalidOperationException(
                    "The WebSocket transport connection limit has been reached.");
            }
        }
        catch
        {
            context.Dispose();
            throw;
        }

        context.Cancellation.CancelAfter(_options.ConnectTimeout);
        context.RunTask = ConnectAndRunAsync(context, uri);

        return context.Id;
    }

    /// <summary>
    /// Transfers ownership of an already upgraded server WebSocket to this
    /// transport. The returned task completes when the peer disconnects or
    /// the hosting request is aborted.
    /// </summary>
    public async Task AcceptAsync(
        WebSocket socket,
        NetworkEndpoint remoteEndpoint,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(socket);
        EnsureRunning();
        cancellationToken.ThrowIfCancellationRequested();

        if (socket.State != WebSocketState.Open)
        {
            socket.Dispose();

            throw new ArgumentException(
                "The accepted WebSocket must be in the Open state.",
                nameof(socket));
        }

        var context = CreateConnection(socket);

        try
        {
            if (!TryRegister(context))
            {
                // Do not accumulate rejected HTTP upgrades awaiting a peer's
                // close handshake. Capacity refusal is an immediate abort.
                AbortSocket(socket);
                context.Dispose();
                return;
            }
        }
        catch
        {
            socket.Abort();
            context.Dispose();
            throw;
        }

        if (!TryPublishEstablished(context, remoteEndpoint))
        {
            AbortSocket(socket);
            CompleteConnection(context);
            return;
        }

        context.RunTask = RunConnectionAsync(
            context,
            cancellationToken);

        await context.RunTask.ConfigureAwait(false);
    }

    public bool TryReceiveConnectResult(
        out NetworkTransportConnectResult result)
    {
        EnsureRunning();

        lock (_sync)
        {
            if (_connectResults.TryDequeue(out result))
            {
                if (result.Status == NetworkTransportConnectStatus.Connected &&
                    _connections.TryGetValue(result.Connection, out var context))
                {
                    context.PublishedToOwner = true;
                }

                ReleaseEvent(result.Connection);
                return true;
            }
        }

        result = default;
        return false;
    }

    public bool TryAccept(
        out ConnectionId connection,
        out NetworkEndpoint remoteEndpoint)
    {
        EnsureRunning();

        lock (_sync)
        {
            if (_accepts.TryDequeue(out var pending))
            {
                connection = pending.Connection;
                remoteEndpoint = pending.RemoteEndpoint;
                if (_connections.TryGetValue(connection, out var context))
                {
                    context.PublishedToOwner = true;
                }

                ReleaseEvent(connection);
                return true;
            }
        }

        connection = ConnectionId.Invalid;
        remoteEndpoint = default;
        return false;
    }

    public void Disconnect(
        ConnectionId connection)
    {
        EnsureRunning();

        ConnectionContext context;
        lock (_sync)
        {
            if (!_connections.TryGetValue(connection, out var registered) ||
                registered.SuppressDisconnect)
            {
                return;
            }

            context = registered;
            context.SuppressDisconnect = true;
            context.CloseRequested = true;
        }

        context.Outgoing.Writer.TryComplete();

        if (Volatile.Read(ref context.IsActive) == 0)
        {
            try
            {
                context.Cancellation.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }

            AbortSocket(context.Socket);
            return;
        }

        // Give the send loop a short opportunity to drain and complete the
        // WebSocket close handshake. The supervisor aborts on timeout.
        try
        {
            context.Cancellation.CancelAfter(_options.CloseTimeout);
        }
        catch (ObjectDisposedException)
        {
        }
    }

    public bool TryReceiveDisconnect(
        out ConnectionId connection)
    {
        EnsureRunning();

        lock (_sync)
        {
            if (_disconnects.TryDequeue(out connection))
            {
                ReleaseEvent(connection);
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

        if (packet.Channel != NetworkChannel.Reliable ||
            !packet.Id.IsValid ||
            packet.Payload.Length > _options.MaximumMessageSizeBytes - sizeof(ushort))
        {
            return false;
        }

        if (!_connections.TryGetValue(connection, out var context) ||
            Volatile.Read(ref context.IsActive) == 0 ||
            context.CloseRequested)
        {
            return false;
        }

        lock (context.SendSync)
        {
            if (context.CloseRequested || context.SuppressDisconnect ||
                context.Outgoing.Reader.Count >= _options.SendQueueCapacity)
            {
                return false;
            }

            // Reject a full queue before allocating/copying caller memory.
            var message = new byte[sizeof(ushort) + packet.Payload.Length];
            BinaryPrimitives.WriteUInt16LittleEndian(message.AsSpan(0, sizeof(ushort)), packet.Id.Value);
            packet.Payload.Span.CopyTo(message.AsSpan(sizeof(ushort)));
            return context.Outgoing.Writer.TryWrite(message);
        }
    }

    public bool TryReceive(
        out ConnectionId connection,
        out NetworkPacket packet)
    {
        EnsureRunning();

        lock (_sync)
        {
            // Round-robin by monotonic connection ID. Per-peer FIFO remains
            // intact, while a continuously full peer cannot starve others.
            ConnectionContext? next = null;
            ConnectionContext? first = null;
            foreach (var pair in _connections)
            {
                var context = pair.Value;
                if (!context.PublishedToOwner || context.SuppressDisconnect ||
                    Volatile.Read(ref context.IsActive) == 0 ||
                    !context.Incoming.Reader.TryPeek(out _))
                {
                    continue;
                }

                var value = context.Id.Value;
                if (first is null || value < first.Id.Value)
                {
                    first = context;
                }

                if (value > _receiveCursor && (next is null || value < next.Id.Value))
                {
                    next = context;
                }
            }

            next ??= first;
            if (next is not null && next.Incoming.Reader.TryRead(out packet))
            {
                connection = next.Id;
                _receiveCursor = connection.Value;
                return true;
            }
        }

        connection = ConnectionId.Invalid;
        packet = default;
        return false;
    }

    public void Dispose()
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        Stop();
        Interlocked.Exchange(ref _disposed, 1);
    }

    private async Task ConnectAndRunAsync(
        ConnectionContext context,
        Uri endpoint)
    {
        try
        {
            await ((ClientWebSocket)context.Socket)
                .ConnectAsync(endpoint, context.Cancellation.Token)
                .ConfigureAwait(false);

            if (!TryPublishEstablished(context, null))
            {
                AbortSocket(context.Socket);
                CompleteConnection(context, NetworkConnectionFailureReason.TimedOut);
                return;
            }

            await RunConnectionAsync(
                context,
                CancellationToken.None).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            var timedOut =
                IsCurrent(context) &&
                IsRunning &&
                !context.SuppressDisconnect &&
                !context.CloseRequested;

            if (timedOut)
            {
                FailConnect(
                    context,
                    NetworkConnectionFailureReason.TimedOut);
            }
            else
            {
                CompleteConnection(context);
            }
        }
        catch
        {
            if (IsCurrent(context) &&
                IsRunning &&
                !context.SuppressDisconnect)
            {
                FailConnect(
                    context,
                    NetworkConnectionFailureReason.TransportError);
            }
            else
            {
                CompleteConnection(context);
            }
        }
    }

    private async Task RunConnectionAsync(
        ConnectionContext context,
        CancellationToken externalCancellation)
    {
        using var linkedCancellation =
            CancellationTokenSource.CreateLinkedTokenSource(
                context.Cancellation.Token,
                externalCancellation);

        var receiveTask = ReceiveLoopAsync(
            context,
            linkedCancellation.Token);

        var sendTask = SendLoopAsync(
            context,
            linkedCancellation.Token);

        var failed = false;

        try
        {
            var completed = await Task.WhenAny(
                receiveTask,
                sendTask).ConfigureAwait(false);

            await completed.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
            when (linkedCancellation.IsCancellationRequested)
        {
        }
        catch (WebSocketProtocolException exception)
        {
            context.CloseRequested = true;
            context.CloseStatus = exception.CloseStatus;
            context.CloseDescription = exception.Message;
        }
        catch
        {
            failed = true;
        }

        linkedCancellation.Cancel();
        context.Outgoing.Writer.TryComplete();

        try
        {
            await Task.WhenAll(
                receiveTask,
                sendTask).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
        catch (WebSocketProtocolException exception)
        {
            context.CloseRequested = true;
            context.CloseStatus = exception.CloseStatus;
            context.CloseDescription = exception.Message;
        }
        catch
        {
            failed = true;
        }

        var canCloseGracefully =
            !failed &&
            !externalCancellation.IsCancellationRequested &&
            (context.CloseRequested || context.RemoteCloseReceived);

        if (canCloseGracefully)
        {
            await CloseSocketAsync(context).ConfigureAwait(false);
        }
        else
        {
            context.Socket.Abort();
        }

        CompleteConnection(context);
    }

    private async Task ReceiveLoopAsync(
        ConnectionContext context,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[8192];

        while (!cancellationToken.IsCancellationRequested)
        {
            using var message = new MemoryStream();
            WebSocketMessageType? messageType = null;
            var segments = 0;

            while (true)
            {
                var result = await context.Socket.ReceiveAsync(
                    new ArraySegment<byte>(buffer),
                    cancellationToken).ConfigureAwait(false);

                if (result.MessageType == WebSocketMessageType.Close)
                {
                    context.RemoteCloseReceived = true;
                    return;
                }

                if (++segments > _options.MaximumReceiveSegmentsPerMessage)
                {
                    throw new WebSocketProtocolException(
                        WebSocketCloseStatus.PolicyViolation,
                        "The WebSocket message exceeds the receive segment limit.");
                }

                if (messageType.HasValue &&
                    messageType.Value != result.MessageType)
                {
                    throw new WebSocketProtocolException(
                        WebSocketCloseStatus.ProtocolError,
                        "WebSocket fragments changed message type.");
                }

                messageType ??= result.MessageType;

                if (messageType != WebSocketMessageType.Binary)
                {
                    throw new WebSocketProtocolException(
                        WebSocketCloseStatus.InvalidMessageType,
                        "Only binary WebSocket messages are accepted.");
                }

                if (message.Length + result.Count >
                    _options.MaximumMessageSizeBytes)
                {
                    throw new WebSocketProtocolException(
                        WebSocketCloseStatus.MessageTooBig,
                        "The WebSocket message exceeds the configured size limit.");
                }

                message.Write(
                    buffer,
                    0,
                    result.Count);

                if (result.EndOfMessage)
                {
                    break;
                }
            }

            var bytes = message.ToArray();

            if (bytes.Length < sizeof(ushort))
            {
                throw new WebSocketProtocolException(
                    WebSocketCloseStatus.ProtocolError,
                    "The WebSocket message does not contain a PacketId header.");
            }

            var packetId = BinaryPrimitives.ReadUInt16LittleEndian(
                bytes.AsSpan(0, sizeof(ushort)));

            if (packetId == 0)
            {
                throw new WebSocketProtocolException(
                    WebSocketCloseStatus.ProtocolError,
                    "The WebSocket message contains an invalid PacketId.");
            }

            var packet = new NetworkPacket(
                new PacketId(packetId),
                NetworkChannel.Reliable,
                bytes.AsMemory(sizeof(ushort)));

            // Wait instead of dropping reliable data. A full receive queue
            // stops reading from the socket and applies TCP backpressure.
            await context.Incoming.Writer.WriteAsync(
                packet,
                cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task SendLoopAsync(
        ConnectionContext context,
        CancellationToken cancellationToken)
    {
        await foreach (var message in context.Outgoing.Reader.ReadAllAsync(
                           cancellationToken).ConfigureAwait(false))
        {
            await context.Socket.SendAsync(
                new ArraySegment<byte>(message),
                WebSocketMessageType.Binary,
                true,
                cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task CloseSocketAsync(
        ConnectionContext context)
    {
        using var closeCancellation =
            new CancellationTokenSource(_options.CloseTimeout);

        var closeStatus =
            context.CloseStatus ??
            context.Socket.CloseStatus ??
            WebSocketCloseStatus.NormalClosure;

        var description =
            context.CloseDescription ??
            "Connection closed.";

        try
        {
            if (context.Socket.State == WebSocketState.CloseReceived)
            {
                await context.Socket.CloseOutputAsync(
                    closeStatus,
                    description,
                    closeCancellation.Token).ConfigureAwait(false);
            }
            else if (context.Socket.State == WebSocketState.Open ||
                     context.Socket.State == WebSocketState.CloseSent)
            {
                await context.Socket.CloseAsync(
                    closeStatus,
                    description,
                    closeCancellation.Token).ConfigureAwait(false);
            }
        }
        catch
        {
            context.Socket.Abort();
        }
    }

    private static void AbortSocket(WebSocket socket)
    {
        try
        {
            socket.Abort();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private ConnectionContext CreateConnection(
        WebSocket socket)
    {
        var value = Interlocked.Increment(ref _nextConnectionId);

        if (value <= 0)
        {
            throw new InvalidOperationException(
                "The WebSocket connection ID space has been exhausted.");
        }

        return new ConnectionContext(
            new ConnectionId((ulong)value),
            socket,
            _options);
    }

    private bool TryRegister(
        ConnectionContext context)
    {
        lock (_sync)
        {
            EnsureRunning();

            // The union is bounded: a closing socket and its events occupy
            // one slot, as do events left after physical disposal.
            var slots = _connections.Count;
            foreach (var id in _pendingEvents.Keys)
            {
                if (!_connections.ContainsKey(id))
                {
                    slots++;
                }
            }

            if (slots >= _options.MaximumConnections)
            {
                return false;
            }

            return _connections.TryAdd(
                context.Id,
                context);
        }
    }

    private bool IsCurrent(
        ConnectionContext context)
    {
        return _connections.TryGetValue(
                   context.Id,
                   out var registered) &&
               ReferenceEquals(
                   registered,
                   context);
    }

    private bool TryPublishEstablished(ConnectionContext context, NetworkEndpoint? remoteEndpoint)
    {
        lock (_sync)
        {
            if (!IsCurrent(context) || !IsRunning || context.SuppressDisconnect ||
                context.Cancellation.IsCancellationRequested)
            {
                return false;
            }

            if (!remoteEndpoint.HasValue)
            {
                context.Cancellation.CancelAfter(Timeout.InfiniteTimeSpan);
                _connectResults.Enqueue(new NetworkTransportConnectResult(
                    context.Id, NetworkTransportConnectStatus.Connected));
            }
            else
            {
                _accepts.Enqueue(new PendingAccept(context.Id, remoteEndpoint.Value));
            }

            RetainEvent(context.Id);
            Volatile.Write(ref context.IsActive, 1);
            return true;
        }
    }

    private void FailConnect(ConnectionContext context, NetworkConnectionFailureReason reason) =>
        CompleteConnection(context, reason);

    private void CompleteConnection(ConnectionContext context,
        NetworkConnectionFailureReason? failure = null)
    {
        lock (_sync)
        {
            if (!IsCurrent(context))
            {
                context.Dispose();
                return;
            }

            // I/O loops have ended. Finish disposal before releasing capacity,
            // and publish terminal events atomically with removal.
            var wasActive = Volatile.Read(ref context.IsActive) != 0;
            Volatile.Write(ref context.IsActive, 0);
            try
            {
                context.Dispose();
            }
            finally
            {
                if (IsRunning && !context.SuppressDisconnect)
                {
                    if (wasActive)
                    {
                        _disconnects.Enqueue(context.Id);
                        RetainEvent(context.Id);
                    }
                    else if (failure.HasValue)
                    {
                        _connectResults.Enqueue(new NetworkTransportConnectResult(
                            context.Id, NetworkTransportConnectStatus.Failed, failure));
                        RetainEvent(context.Id);
                    }
                }

                _connections.TryRemove(context.Id, out _);
            }
        }
    }

    private void RetainEvent(ConnectionId id)
    {
        _pendingEvents.TryGetValue(id, out var count);
        _pendingEvents[id] = count + 1;
    }

    private void ReleaseEvent(ConnectionId id)
    {
        var count = _pendingEvents[id];
        if (count == 1)
        {
            _pendingEvents.Remove(id);
        }
        else
        {
            _pendingEvents[id] = count - 1;
        }
    }

    private void ClearQueues()
    {
        _connectResults.Clear();
        _accepts.Clear();
        _disconnects.Clear();
        _pendingEvents.Clear();
        _receiveCursor = 0;
    }

    private void EnsureRunning()
    {
        EnsureNotDisposed();

        if (!IsRunning)
        {
            throw new InvalidOperationException(
                "Transport is not running.");
        }
    }

    private void EnsureNotDisposed()
    {
        ObjectDisposedException.ThrowIf(
            Volatile.Read(ref _disposed) != 0,
            this);
    }

    private sealed class ConnectionContext : IDisposable
    {
        private int _disposed;

        public ConnectionContext(
            ConnectionId id,
            WebSocket socket,
            WebSocketTransportOptions options)
        {
            Id = id;
            Socket = socket;

            Outgoing = Channel.CreateBounded<byte[]>(
                new BoundedChannelOptions(options.SendQueueCapacity)
                {
                    SingleReader = true,
                    SingleWriter = false,
                    FullMode = BoundedChannelFullMode.Wait,
                    AllowSynchronousContinuations = false
                });

            Incoming = Channel.CreateBounded<NetworkPacket>(
                new BoundedChannelOptions(options.ReceiveQueueCapacity)
                {
                    SingleReader = false,
                    SingleWriter = true,
                    FullMode = BoundedChannelFullMode.Wait,
                    AllowSynchronousContinuations = false
                });
        }

        public ConnectionId Id { get; }

        public WebSocket Socket { get; }

        public Channel<byte[]> Outgoing { get; }

        public Channel<NetworkPacket> Incoming { get; }

        public CancellationTokenSource Cancellation { get; } = new();

        public Task? RunTask { get; set; }

        public object SendSync { get; } = new();
        public int IsActive;
        public bool PublishedToOwner;

        public volatile bool SuppressDisconnect;

        public volatile bool CloseRequested;

        public bool RemoteCloseReceived { get; set; }

        public WebSocketCloseStatus? CloseStatus { get; set; }

        public string? CloseDescription { get; set; }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            Outgoing.Writer.TryComplete();
            Incoming.Writer.TryComplete();

            try
            {
                Cancellation.Cancel();
            }
            catch (Exception)
            {
            }

            Cancellation.Dispose();
            Socket.Dispose();
        }
    }

    private readonly record struct PendingAccept(
        ConnectionId Connection,
        NetworkEndpoint RemoteEndpoint);

    private sealed class WebSocketProtocolException : Exception
    {
        public WebSocketProtocolException(
            WebSocketCloseStatus closeStatus,
            string message)
            : base(message)
        {
            CloseStatus = closeStatus;
        }

        public WebSocketCloseStatus CloseStatus { get; }
    }
}
