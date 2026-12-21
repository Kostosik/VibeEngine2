using Engine.Networking.Connections;
using Engine.Networking.Packets;
using Engine.Networking.Sessions;
using Engine.Networking.Transport;

namespace Engine.Tests.Networking;

public sealed class NetworkSessionTests
{
    [Fact]
    public void Update_BoundsLifecycleAndPacketWork_WithoutDroppingDeferredReliableData()
    {
        using var server = new NetworkSession(new LoopbackTransport())
        {
            PollOptions = new NetworkSessionPollOptions
            {
                MaximumLifecycleEventsPerKind = 1,
                MaximumPacketsPerUpdate = 2
            }
        };
        using var first = new NetworkSession(new LoopbackTransport());
        using var second = new NetworkSession(new LoopbackTransport());
        var endpoint = new NetworkEndpoint("poll-server", 1500);
        server.Start(new NetworkListenEndpoint(endpoint.Host, endpoint.Port));
        first.Start(new NetworkListenEndpoint("poll-first", 1501));
        second.Start(new NetworkListenEndpoint("poll-second", 1502));
        var a = first.Connect(endpoint);
        var b = second.Connect(endpoint);
        first.Update();
        second.Update();

        var delivered = new List<byte>();
        server.PacketReceived += (_, packet) => delivered.Add(packet.Payload.Span[0]);
        for (byte i = 1; i <= 3; i++)
        {
            Assert.True(first.Send(a.Id,
                new NetworkPacket(new PacketId(42), NetworkChannel.Reliable, new[] { i })));
        }

        Assert.True(second.Send(b.Id,
            new NetworkPacket(new PacketId(42), NetworkChannel.Reliable, new byte[] { 4 })));
        server.Update();
        Assert.Single(server.Connections);
        Assert.Empty(delivered);
        server.Update();
        Assert.Equal(2, server.Connections.Count);
        Assert.Empty(delivered);
        server.Update();
        Assert.Equal(new byte[] { 1, 2 }, delivered);
        server.Update();
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, delivered);
    }

    [Fact]
    public void Connect_SendAndUpdate_RaisesPacketReceived()
    {
        using var serverTransport = new LoopbackTransport();
        using var clientTransport = new LoopbackTransport();

        using var serverSession = new NetworkSession(serverTransport);
        using var clientSession = new NetworkSession(clientTransport);

        var serverEndpoint = new NetworkEndpoint("server", 1500);
        var clientEndpoint = new NetworkEndpoint("client", 1501);

        serverSession.Start(serverEndpoint);
        clientSession.Start(clientEndpoint);

        var clientConnection = clientSession.Connect(serverEndpoint);

        Assert.Equal(
            NetworkConnectionState.Connecting,
            clientConnection.State);

        var packet = new NetworkPacket(
            new PacketId(1),
            NetworkChannel.Reliable,
            new byte[] { 1, 2, 3 });

        // До подтверждения подключение не разрешает отправку.
        Assert.False(
            clientSession.Send(clientConnection.Id, packet));

        // Сервер принимает входящее соединение.
        serverSession.Update();

        Assert.Single(serverSession.Connections);

        NetworkPacket? received = null;

        serverSession.PacketReceived += (_, value) =>
        {
            received = value;
        };

        // Клиент обрабатывает результат подключения.
        clientSession.Update();

        Assert.Equal(
            NetworkConnectionState.Connected,
            clientConnection.State);

        // Теперь отправка разрешена.
        Assert.True(
            clientSession.Send(clientConnection.Id, packet));

        // Сервер получает пакет.
        serverSession.Update();

        Assert.True(received.HasValue);

        Assert.Equal(packet.Id, received.Value.Id);

        Assert.Equal(
            packet.Payload.ToArray(),
            received.Value.Payload.ToArray());
    }

    [Fact]
    public void Disconnect_WhileConnecting_CancelsAttempt()
    {
        using var serverTransport = new LoopbackTransport();
        using var clientTransport = new LoopbackTransport();

        using var serverSession = new NetworkSession(serverTransport);
        using var clientSession = new NetworkSession(clientTransport);

        serverSession.Start(new NetworkEndpoint("server", 1400));
        clientSession.Start(new NetworkEndpoint("client", 1401));

        var connectedEvents = 0;
        var disconnectedEvents = 0;

        clientSession.ConnectionConnected +=
            _ => connectedEvents++;

        clientSession.ConnectionDisconnected +=
            _ => disconnectedEvents++;

        var connection = clientSession.Connect(
            new NetworkEndpoint("server", 1400));

        Assert.Equal(NetworkConnectionState.Connecting, connection.State);

        Assert.True(clientSession.Disconnect(connection.Id));

        Assert.Equal(NetworkConnectionState.Disconnected, connection.State);

        // Обрабатываем оставшийся результат подключения.
        clientSession.Update();
        serverSession.Update();

        Assert.Equal(NetworkConnectionState.Disconnected, connection.State);
        Assert.Equal(0, connectedEvents);
        Assert.Equal(0, disconnectedEvents);
        Assert.Empty(serverSession.Connections);
    }

    [Fact]
    public void Connect_FailedResult_RemovesConnectionAndRaisesFailure()
    {
        using var transport = new ConnectResultTransport();
        using var session = new NetworkSession(transport);

        session.Start(new NetworkEndpoint("local", 1500));

        var connection = session.Connect(
            new NetworkEndpoint("remote", 1501));

        NetworkConnection? failedConnection = null;
        NetworkConnectionFailureReason? failureReason = null;
        var failureEvents = 0;

        session.ConnectionFailed += (failed, reason) =>
        {
            failedConnection = failed;
            failureReason = reason;
            failureEvents++;
        };

        transport.EnqueueConnectResult(
            new NetworkTransportConnectResult(
                connection.Id,
                NetworkTransportConnectStatus.Failed,
                NetworkConnectionFailureReason.Refused));

        session.Update();

        Assert.Equal(NetworkConnectionState.Failed, connection.State);
        Assert.Equal(NetworkConnectionFailureReason.Refused, connection.FailureReason);

        Assert.Same(connection, failedConnection);
        Assert.Equal(NetworkConnectionFailureReason.Refused, failureReason);
        Assert.Equal(1, failureEvents);

        Assert.Empty(session.Connections);
    }

    [Fact]
    public void Disconnect_Update_RemoteSessionRemovesConnection()
    {
        using var serverTransport =
            new LoopbackTransport();

        using var clientTransport =
            new LoopbackTransport();

        using var serverSession =
            new NetworkSession(
                serverTransport);

        using var clientSession =
            new NetworkSession(
                clientTransport);

        var serverEndpoint =
            new NetworkEndpoint(
                "disconnect-server",
                1300);

        var clientEndpoint =
            new NetworkEndpoint(
                "disconnect-client",
                1301);

        serverSession.Start(
            serverEndpoint);

        clientSession.Start(
            clientEndpoint);

        var clientConnection =
            clientSession.Connect(
                serverEndpoint);

        serverSession.Update();
        clientSession.Update();

        Assert.Equal(
            NetworkConnectionState.Connected,
            clientConnection.State);
        Assert.Single(
            serverSession.Connections);

        Assert.True(
            clientSession.Disconnect(
                clientConnection.Id));

        serverSession.Update();

        Assert.Empty(
            serverSession.Connections);
    }

    private sealed class ConnectResultTransport : INetworkTransport
    {
        private readonly Queue<NetworkTransportConnectResult> _connectResults = new();

        private ulong _nextConnectionId = 1;
        private bool _running;
        private bool _disposed;

        public NetworkTransportCapabilities Capabilities =>
            NetworkTransportCapabilities.Reliable |
            NetworkTransportCapabilities.Unreliable;

        public bool IsRunning => _running;

        public void Start(NetworkListenEndpoint? listenEndpoint)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (_running)
            {
                throw new InvalidOperationException(
                    "Transport is already running.");
            }

            _running = true;
        }

        public void Stop()
        {
            _connectResults.Clear();
            _running = false;
        }

        public ConnectionId Connect(NetworkEndpoint endpoint)
        {
            EnsureRunning();

            return new ConnectionId(_nextConnectionId++);
        }

        public void EnqueueConnectResult(
            NetworkTransportConnectResult result)
        {
            EnsureRunning();
            _connectResults.Enqueue(result);
        }

        public bool TryReceiveConnectResult(
            out NetworkTransportConnectResult result)
        {
            EnsureRunning();

            return _connectResults.TryDequeue(out result);
        }

        public bool TryAccept(
            out ConnectionId connection,
            out NetworkEndpoint remoteEndpoint)
        {
            EnsureRunning();

            connection = ConnectionId.Invalid;
            remoteEndpoint = default;

            return false;
        }

        public void Disconnect(ConnectionId connection)
        {
            EnsureRunning();
        }

        public bool TryReceiveDisconnect(
            out ConnectionId connection)
        {
            EnsureRunning();

            connection = ConnectionId.Invalid;

            return false;
        }

        public bool Send(
            ConnectionId connection,
            NetworkPacket packet)
        {
            EnsureRunning();

            return false;
        }

        public bool TryReceive(
            out ConnectionId connection,
            out NetworkPacket packet)
        {
            EnsureRunning();

            connection = ConnectionId.Invalid;
            packet = default;

            return false;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            Stop();
            _disposed = true;
        }

        private void EnsureRunning()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (!_running)
            {
                throw new InvalidOperationException(
                    "Transport is not running.");
            }
        }
    }
}