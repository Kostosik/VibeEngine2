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
    private readonly ConcurrentQueue<NetworkTransportConnectResult> _connectResults = new();
    private readonly ConcurrentQueue<PendingAccept> _accepts = new();
    private readonly ConcurrentQueue<ConnectionId> _disconnects = new();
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
            _connections.Clear();

            ClearQueues();
        }

        foreach (var connection in connections)
        {
            connection.SuppressDisconnect = true;
            connection.Outgoing.Writer.TryComplete();

            try
            {
                connection.Cancellation.Cancel();
            }
            catch (Exception)
            {
            }

            connection.Socket.Abort();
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
                await RejectSocketAsync(socket).ConfigureAwait(false);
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

        Volatile.Write(ref context.IsActive, 1);

        _accepts.Enqueue(
            new PendingAccept(
                context.Id,
                remoteEndpoint));

        context.RunTask = RunConnectionAsync(
            context,
            cancellationToken);

        await context.RunTask.ConfigureAwait(false);
    }

    public bool TryReceiveConnectResult(
        out NetworkTransportConnectResult result)
    {
        EnsureRunning();

        if (_connectResults.TryDequeue(out result))
        {
            return true;
        }

        result = default;
        return false;
    }

    public bool TryAccept(
        out ConnectionId connection,
        out NetworkEndpoint remoteEndpoint)
    {
        EnsureRunning();

        if (_accepts.TryDequeue(out var pending))
        {
            connection = pending.Connection;
            remoteEndpoint = pending.RemoteEndpoint;
            return true;
        }

        connection = ConnectionId.Invalid;
        remoteEndpoint = default;
        return false;
    }

    public void Disconnect(
        ConnectionId connection)
    {
        EnsureRunning();

        if (!_connections.TryRemove(
                connection,
                out var context))
        {
            return;
        }

        context.SuppressDisconnect = true;
        context.CloseRequested = true;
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

            context.Socket.Abort();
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

        if (_disconnects.TryDequeue(out connection))
        {
            return true;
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

        // The caller may reuse or mutate its source memory immediately after
        // Send returns. Each queued WebSocket message therefore owns a copy.
        var message = new byte[sizeof(ushort) + packet.Payload.Length];

        BinaryPrimitives.WriteUInt16LittleEndian(
            message.AsSpan(0, sizeof(ushort)),
            packet.Id.Value);

        packet.Payload.Span.CopyTo(
            message.AsSpan(sizeof(ushort)));

        return context.Outgoing.Writer.TryWrite(message);
    }

    public bool TryReceive(
        out ConnectionId connection,
        out NetworkPacket packet)
    {
        EnsureRunning();

        foreach (var pair in _connections)
        {
            if (Volatile.Read(ref pair.Value.IsActive) != 0 &&
                pair.Value.Incoming.Reader.TryRead(out packet))
            {
                connection = pair.Key;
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

            if (!IsCurrent(context) ||
                !IsRunning ||
                context.Cancellation.IsCancellationRequested)
            {
                context.Socket.Abort();
                CompleteConnection(context);
                return;
            }

            context.Cancellation.CancelAfter(Timeout.InfiniteTimeSpan);
            Volatile.Write(ref context.IsActive, 1);

            _connectResults.Enqueue(
                new NetworkTransportConnectResult(
                    context.Id,
                    NetworkTransportConnectStatus.Connected));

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

    private async Task RejectSocketAsync(
        WebSocket socket)
    {
        using var cancellation =
            new CancellationTokenSource(_options.CloseTimeout);

        try
        {
            await socket.CloseAsync(
                WebSocketCloseStatus.PolicyViolation,
                "The server connection limit has been reached.",
                cancellation.Token).ConfigureAwait(false);
        }
        catch
        {
            socket.Abort();
        }
        finally
        {
            socket.Dispose();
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

            if (_connections.Count >= _options.MaximumConnections)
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

    private void FailConnect(
        ConnectionContext context,
        NetworkConnectionFailureReason reason)
    {
        if (_connections.TryRemove(
                context.Id,
                out var registered) &&
            ReferenceEquals(registered, context))
        {
            _connectResults.Enqueue(
                new NetworkTransportConnectResult(
                    context.Id,
                    NetworkTransportConnectStatus.Failed,
                    reason));
        }

        context.Dispose();
    }

    private void CompleteConnection(
        ConnectionContext context)
    {
        if (_connections.TryRemove(
                context.Id,
                out var registered) &&
            ReferenceEquals(registered, context) &&
            Volatile.Read(ref context.IsActive) != 0 &&
            !context.SuppressDisconnect &&
            IsRunning)
        {
            _disconnects.Enqueue(context.Id);
        }

        context.Dispose();
    }

    private void ClearQueues()
    {
        while (_connectResults.TryDequeue(out _))
        {
        }

        while (_accepts.TryDequeue(out _))
        {
        }

        while (_disconnects.TryDequeue(out _))
        {
        }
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

        public int IsActive;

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
