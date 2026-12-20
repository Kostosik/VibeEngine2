using System.Buffers.Binary;
using System.Net.WebSockets;
using Engine.Networking.Connections;
using Engine.Networking.Packets;
using Engine.Networking.Transport;

namespace Engine.Tests.Networking;

public sealed class WebSocketTransportCapacityTests
{
    private static readonly NetworkEndpoint Endpoint = new("peer", 3100);
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(3);

    [Fact]
    public async Task ClosedPeerRetainsSlotUntilAcceptAndDisconnectAreObserved()
    {
        using var transport = new WebSocketTransport(new WebSocketTransportOptions
        {
            MaximumConnections = 1
        });
        transport.Start(null);

        using var first = new ControlledSocket();
        var run = transport.AcceptAsync(first, Endpoint);
        first.RemoteClose();
        await run.WaitAsync(TestTimeout);

        using var refusedBeforeAccept = new ControlledSocket();
        await transport.AcceptAsync(refusedBeforeAccept, Endpoint).WaitAsync(TestTimeout);
        Assert.True(refusedBeforeAccept.WasAborted);
        Assert.True(transport.TryAccept(out var id, out _));

        using var refusedBeforeDisconnect = new ControlledSocket();
        await transport.AcceptAsync(refusedBeforeDisconnect, Endpoint).WaitAsync(TestTimeout);
        Assert.True(refusedBeforeDisconnect.WasAborted);
        Assert.True(transport.TryReceiveDisconnect(out var closed));
        Assert.Equal(id, closed);
        Assert.False(transport.TryReceiveDisconnect(out _));

        using var second = new ControlledSocket();
        var secondRun = transport.AcceptAsync(second, Endpoint);
        Assert.True(transport.TryAccept(out var next, out _));
        Assert.NotEqual(id, next);
        second.RemoteClose();
        await secondRun.WaitAsync(TestTimeout);
    }

    [Fact]
    public async Task LocallyClosingSocket_RetainsCapacityUntilCloseCompletes()
    {
        using var transport = new WebSocketTransport(new WebSocketTransportOptions
        {
            MaximumConnections = 1,
            CloseTimeout = TestTimeout
        });
        transport.Start(null);
        using var first = new ControlledSocket(holdClose: true);
        var firstRun = transport.AcceptAsync(first, Endpoint);
        Assert.True(transport.TryAccept(out var id, out _));
        transport.Disconnect(id);
        await first.CloseStarted.Task.WaitAsync(TestTimeout);

        using var refused = new ControlledSocket();
        await transport.AcceptAsync(refused, Endpoint).WaitAsync(TestTimeout);
        Assert.True(refused.WasAborted);
        Assert.False(transport.Send(id,
            new NetworkPacket(new PacketId(42), NetworkChannel.Reliable, new byte[] { 1 })));

        first.ReleaseClose();
        await firstRun.WaitAsync(TestTimeout);
        Assert.False(transport.TryReceiveDisconnect(out _)); // Explicit local close.

        using var next = new ControlledSocket();
        var nextRun = transport.AcceptAsync(next, Endpoint);
        Assert.True(transport.TryAccept(out _, out _));
        // Old I/O completion must not publish events after a Stop/Start.
        transport.Stop();
        transport.Start(null);
        await nextRun.WaitAsync(TestTimeout);
        Assert.False(transport.TryReceiveDisconnect(out _));
        Assert.False(transport.TryAccept(out _, out _));
    }

    [Fact]
    public async Task ExcessiveEmptySegments_CloseBeforeDelivery()
    {
        using var transport = new WebSocketTransport(new WebSocketTransportOptions
        {
            MaximumReceiveSegmentsPerMessage = 2
        });
        transport.Start(null);
        using var socket = new ControlledSocket(1) { EmptySegments = 2 };
        await transport.AcceptAsync(socket, Endpoint).WaitAsync(TestTimeout);
        Assert.Equal(WebSocketCloseStatus.PolicyViolation, socket.SentCloseStatus);
        Assert.True(transport.TryAccept(out var id, out _));
        Assert.False(transport.TryReceive(out _, out _));
        Assert.True(transport.TryReceiveDisconnect(out var closed));
        Assert.Equal(id, closed);
    }

    [Fact]
    public async Task Receive_IsFairAcrossPublishedPeers_AndCannotConsumeBeforeAccept()
    {
        using var transport = new WebSocketTransport();
        transport.Start(null);
        using var first = new ControlledSocket(1, 2, 3);
        using var second = new ControlledSocket(4, 5);
        var a = transport.AcceptAsync(first, Endpoint);
        var b = transport.AcceptAsync(second, Endpoint);
        Assert.False(transport.TryReceive(out _, out _));
        Assert.True(transport.TryAccept(out var firstId, out _));
        Assert.True(transport.TryAccept(out var secondId, out _));

        var actual = new List<(ConnectionId, byte)>();
        while (transport.TryReceive(out var id, out var packet))
        {
            actual.Add((id, Assert.Single(packet.Payload.ToArray())));
        }

        Assert.Equal(new[]
        {
            (firstId, (byte)1), (secondId, (byte)4), (firstId, (byte)2),
            (secondId, (byte)5), (firstId, (byte)3)
        }, actual);

        first.RemoteClose();
        second.RemoteClose();
        await Task.WhenAll(a, b).WaitAsync(TestTimeout);
    }

    private sealed class ControlledSocket : WebSocket
    {
        private readonly Queue<byte> _messages;
        private readonly TaskCompletionSource<WebSocketReceiveResult> _remoteClose =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<bool> _closeGate =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private WebSocketState _state = WebSocketState.Open;

        public ControlledSocket(params byte[] messages) : this(false, messages) { }

        public ControlledSocket(bool holdClose, params byte[] messages)
        {
            _messages = new Queue<byte>(messages);
            if (!holdClose) ReleaseClose();
        }

        public bool WasAborted { get; private set; }
        public int EmptySegments { get; set; }
        public WebSocketCloseStatus? SentCloseStatus { get; private set; }
        public TaskCompletionSource<bool> CloseStarted { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override WebSocketCloseStatus? CloseStatus => WebSocketCloseStatus.NormalClosure;
        public override string? CloseStatusDescription => null;
        public override string? SubProtocol => null;
        public override WebSocketState State => _state;

        public void RemoteClose()
        {
            _state = WebSocketState.CloseReceived;
            _remoteClose.TrySetResult(new WebSocketReceiveResult(0, WebSocketMessageType.Close, true));
        }

        public void ReleaseClose() => _closeGate.TrySetResult(true);

        public override Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer,
            CancellationToken cancellationToken)
        {
            if (EmptySegments > 0)
            {
                EmptySegments--;
                return Task.FromResult(new WebSocketReceiveResult(0, WebSocketMessageType.Binary, false));
            }

            if (_messages.TryDequeue(out var value))
            {
                BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(), 42);
                buffer.AsSpan()[2] = value;
                return Task.FromResult(new WebSocketReceiveResult(3, WebSocketMessageType.Binary, true));
            }

            return _remoteClose.Task.WaitAsync(cancellationToken);
        }

        public override Task SendAsync(ArraySegment<byte> buffer, WebSocketMessageType messageType,
            bool endOfMessage, CancellationToken cancellationToken) => Task.CompletedTask;

        public override async Task CloseAsync(WebSocketCloseStatus closeStatus,
            string? statusDescription, CancellationToken cancellationToken)
        {
            SentCloseStatus = closeStatus;
            CloseStarted.TrySetResult(true);
            await _closeGate.Task.WaitAsync(cancellationToken);
            _state = WebSocketState.Closed;
        }

        public override Task CloseOutputAsync(WebSocketCloseStatus closeStatus,
            string? statusDescription, CancellationToken cancellationToken) =>
            CloseAsync(closeStatus, statusDescription, cancellationToken);

        public override void Abort()
        {
            WasAborted = true;
            _state = WebSocketState.Aborted;
            ReleaseClose();
            _remoteClose.TrySetCanceled();
        }

        public override void Dispose()
        {
            _state = WebSocketState.Closed;
        }
    }
}
