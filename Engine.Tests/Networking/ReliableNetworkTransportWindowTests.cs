using System.Buffers.Binary;
using Engine.Networking.Connections;
using Engine.Networking.Packets;
using Engine.Networking.Sessions;
using Engine.Networking.Transport;
using Engine.Tests.Application;

namespace Engine.Tests.Networking;

public sealed class ReliableNetworkTransportWindowTests
{
    [Fact]
    public void ReorderWindow_OnlyAcknowledgesStoredPackets_AndDeliversInOrder()
    {
        using var sender = new Peer();
        using var receiver = new Peer(new ReliableNetworkTransportOptions
        {
            ReorderWindowSize = 2,
            ReceiveQueueCapacity = 1
        });
        var frames = SendFrames(sender, 4);

        var conflictingDuplicate = frames[1].Payload.ToArray();
        conflictingDuplicate[^1] = 99;
        receiver.Inject(frames[1], frames[2], frames[3], frames[1],
            new NetworkPacket(frames[1].Id, frames[1].Channel, conflictingDuplicate));
        Assert.False(receiver.Transport.TryReceive(out _, out _));
        Assert.Equal(new ulong[] { 2, 3, 2 }, receiver.Acknowledgements());

        receiver.Inject(frames[0]);
        Assert.Equal(1, receiver.Receive());
        Assert.Equal(2, receiver.Receive());
        Assert.Equal(3, receiver.Receive());
        Assert.False(receiver.Transport.TryReceive(out _, out _));

        receiver.Inject(frames[3], frames[0]);
        Assert.Equal(4, receiver.Receive());
        Assert.False(receiver.Transport.TryReceive(out _, out _));
        Assert.Equal(new ulong[] { 2, 3, 2, 1, 4, 1 }, receiver.Acknowledgements());
    }

    [Fact]
    public void FullReadyQueue_DoesNotAcknowledgeRejectedHead()
    {
        using var sender = new Peer();
        using var receiver = new Peer(new ReliableNetworkTransportOptions
        {
            ReceiveQueueCapacity = 1
        });
        var frames = SendFrames(sender, 2);

        receiver.Inject(frames);
        Assert.Equal(1, receiver.Receive());
        Assert.Equal(new ulong[] { 1 }, receiver.Acknowledgements());
        Assert.False(receiver.Transport.TryReceive(out _, out _));

        receiver.Inject(frames[1]);
        Assert.Equal(2, receiver.Receive());
        Assert.Equal(new ulong[] { 1, 2 }, receiver.Acknowledgements());
    }

    [Fact]
    public void SelectiveAcks_DoNotSlideSendWindowPastMissingHead()
    {
        using var sender = new Peer(new ReliableNetworkTransportOptions
        {
            SendWindowSize = 3
        });
        using var receiver = new Peer();
        var frames = SendFrames(sender, 3);
        Assert.False(sender.Send(4));

        receiver.Inject(frames[1], frames[2]);
        Assert.False(receiver.Transport.TryReceive(out _, out _));
        sender.Inject(receiver.Inner.Sent[0], receiver.Inner.Sent[1],
            receiver.Inner.Sent[0]);
        Assert.False(sender.Transport.TryReceive(out _, out _));
        Assert.False(sender.Send(4));

        receiver.Inject(frames[0]);
        Assert.Equal(1, receiver.Receive());
        var headAck = receiver.Inner.Sent[^1];
        sender.Inject(new NetworkPacket(headAck.Id, NetworkChannel.Reliable, headAck.Payload),
            new NetworkPacket(headAck.Id, headAck.Channel, headAck.Payload.ToArray().Append((byte)0).ToArray()));
        Assert.False(sender.Transport.TryReceive(out _, out _));
        Assert.False(sender.Send(4));

        sender.Inject(headAck);
        Assert.False(sender.Transport.TryReceive(out _, out _));
        Assert.True(sender.Send(4));
        Assert.Equal(4UL, Sequence(sender.Inner.Sent[^1]));
    }

    [Fact]
    public void MalformedControlFrames_AreNeitherDispatchedNorAcknowledged()
    {
        using var sender = new Peer();
        using var receiver = new Peer();
        var frame = SendFrames(sender, 1)[0];

        var invalidLength = frame.Payload.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(invalidLength.AsSpan(17, 4), int.MaxValue);
        var invalidSequence = frame.Payload.ToArray();
        BinaryPrimitives.WriteUInt64LittleEndian(invalidSequence.AsSpan(6, 8), 0);
        var invalidInnerId = frame.Payload.ToArray();
        BinaryPrimitives.WriteUInt16LittleEndian(invalidInnerId.AsSpan(14, 2), ushort.MaxValue);
        receiver.Inject(
            new NetworkPacket(frame.Id, frame.Channel, invalidLength),
            new NetworkPacket(frame.Id, frame.Channel, invalidSequence),
            new NetworkPacket(frame.Id, frame.Channel, invalidInnerId),
            new NetworkPacket(frame.Id, NetworkChannel.Reliable, frame.Payload),
            new NetworkPacket(frame.Id, frame.Channel, new byte[1]),
            new NetworkPacket(new PacketId(ushort.MaxValue - 1), frame.Channel, frame.Payload),
            new NetworkPacket(new PacketId(42), NetworkChannel.Reliable, new byte[] { 1 }));
        Assert.False(receiver.Transport.TryReceive(out _, out _));
        Assert.Empty(receiver.Inner.Sent);

        Assert.False(receiver.Transport.Send(receiver.Connection,
            new NetworkPacket(frame.Id, NetworkChannel.Unreliable, new byte[] { 1 })));
        Assert.False(receiver.Transport.Send(receiver.Connection,
            new NetworkPacket(new PacketId(ushort.MaxValue - 1), NetworkChannel.Reliable,
                new byte[] { 1 })));
        receiver.Inject(frame);
        Assert.Equal(1, receiver.Receive());
        Assert.Equal(new ulong[] { 1 }, receiver.Acknowledgements());
    }

    [Fact]
    public void Disconnect_DropsQueuedAndBufferedPackets()
    {
        using var sender = new Peer();
        using var receiver = new Peer();
        var frames = SendFrames(sender, 4);
        receiver.Inject(frames[0], frames[1], frames[3]);
        Assert.Equal(1, receiver.Receive());
        Assert.Equal(new ulong[] { 1, 2, 4 }, receiver.Acknowledgements());

        receiver.Transport.Disconnect(receiver.Connection);
        Assert.False(receiver.Transport.TryReceive(out _, out _));
        Assert.False(receiver.Send(1));
        receiver.Reconnect();
        receiver.Inject(frames[0]);
        Assert.Equal(1, receiver.Receive());
        Assert.False(receiver.Transport.TryReceive(out _, out _));
    }

    [Fact]
    public void InvalidWindowOptions_AreRejected()
    {
        using var inner = new ManualTransport();
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ReliableNetworkTransport(inner, new ReliableNetworkTransportOptions { SendWindowSize = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ReliableNetworkTransport(inner, new ReliableNetworkTransportOptions { ReorderWindowSize = -1 }));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ReliableNetworkTransport(inner, new ReliableNetworkTransportOptions { ReceiveQueueCapacity = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ReliableNetworkTransport(inner, new ReliableNetworkTransportOptions { RetransmitInterval = TimeSpan.Zero }));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ReliableNetworkTransport(inner, new ReliableNetworkTransportOptions { MaximumRetransmitInterval = TimeSpan.FromMilliseconds(1) }));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ReliableNetworkTransport(inner, new ReliableNetworkTransportOptions { MaximumRetransmitAttempts = -1 }));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ReliableNetworkTransport(inner, new ReliableNetworkTransportOptions { ReliableDeliveryTimeout = TimeSpan.Zero }));
    }

    [Fact]
    public void SendByteBudgets_ArePerPeerAndGlobal_AndReleasedByAckOrDisconnect()
    {
        using var sender = new Peer(new ReliableNetworkTransportOptions
        {
            MaximumConnections = 3,
            MaximumPendingSendBytes = 22,
            MaximumTotalPendingSendBytes = 44
        });
        using var receiver = new Peer();
        var endpoint = new NetworkEndpoint("peer", 3100);
        var second = sender.Transport.Connect(endpoint);
        var third = sender.Transport.Connect(endpoint);
        Assert.Throws<InvalidOperationException>(() => sender.Transport.Connect(endpoint));

        var packet = new NetworkPacket(new PacketId(42), NetworkChannel.Reliable, new byte[] { 1 });
        Assert.True(sender.Send(1));
        Assert.False(sender.Send(2));
        Assert.True(sender.Transport.Send(second, packet));
        Assert.False(sender.Transport.Send(third, packet));

        receiver.Inject(sender.Inner.Sent[0]);
        Assert.Equal(1, receiver.Receive());
        sender.Inject(receiver.Inner.Sent[0]);
        Assert.False(sender.Transport.TryReceive(out _, out _));
        Assert.True(sender.Transport.Send(third, packet));
        Assert.False(sender.Send(2));

        sender.Transport.Disconnect(second);
        Assert.True(sender.Send(2));
    }

    [Fact]
    public void ReceiveByteBudgets_RejectWithoutAck_AndPromotionReleasesReorderBudget()
    {
        using var sender = new Peer();
        using var receiver = new Peer(new ReliableNetworkTransportOptions
        {
            MaximumPayloadSizeBytes = 1,
            MaximumReceiveQueueBytes = 1,
            MaximumReorderBufferBytes = 1,
            MaximumTotalReorderBufferBytes = 1
        });
        var frames = SendFrames(sender, 4);
        var second = receiver.Transport.Connect(new NetworkEndpoint("peer", 3100));
        receiver.Inject(frames[1], frames[2]); // Second future packet exceeds per-peer bytes.
        receiver.Inner.Incoming.Enqueue((second, frames[1])); // Exceeds global bytes.
        Assert.False(receiver.Transport.TryReceive(out _, out _));
        Assert.Equal(new ulong[] { 2 }, receiver.Acknowledgements());

        receiver.Inject(frames[0], frames[2]);
        Assert.Equal(1, receiver.Receive());
        Assert.Equal(2, receiver.Receive());
        Assert.False(receiver.Transport.TryReceive(out _, out _));
        Assert.Equal(new ulong[] { 2, 1 }, receiver.Acknowledgements());

        receiver.Inner.Incoming.Enqueue((second, frames[1]));
        Assert.False(receiver.Transport.TryReceive(out _, out _));
        Assert.Equal(new ulong[] { 2, 1, 2 }, receiver.Acknowledgements());

        // Disconnect must release the acknowledged-but-not-yet-deliverable bytes.
        receiver.Transport.Disconnect(second);
        receiver.Inject(frames[3]);
        Assert.False(receiver.Transport.TryReceive(out _, out _));
        receiver.Inject(frames[2]);
        Assert.Equal(3, receiver.Receive());
        Assert.Equal(4, receiver.Receive());
        Assert.Equal(new ulong[] { 2, 1, 2, 4, 3 }, receiver.Acknowledgements());
    }

    [Fact]
    public void MaximumPayload_IsEnforcedOnBothChannelsAndBeforeAcknowledgement()
    {
        using var sender = new Peer();
        using var receiver = new Peer(new ReliableNetworkTransportOptions
        {
            MaximumPayloadSizeBytes = 1
        });
        var oversized = new NetworkPacket(new PacketId(42), NetworkChannel.Reliable, new byte[] { 1, 2 });
        var raw = new NetworkPacket(oversized.Id, NetworkChannel.Unreliable, oversized.Payload);
        Assert.False(receiver.Transport.Send(receiver.Connection, oversized));
        Assert.False(receiver.Transport.Send(receiver.Connection, raw));
        Assert.True(sender.Transport.Send(sender.Connection, oversized));
        receiver.Inject(sender.Inner.Sent[0], raw);
        Assert.False(receiver.Transport.TryReceive(out _, out _));
        Assert.Empty(receiver.Inner.Sent);
    }

    [Fact]
    public void LostDataAndAck_RetryWithBackoff_AndDoNotDeliverTwice()
    {
        using var sender = new Peer(new ReliableNetworkTransportOptions
        {
            RetransmitInterval = TimeSpan.FromMilliseconds(100),
            MaximumRetransmitInterval = TimeSpan.FromMilliseconds(200),
            MaximumRetransmitAttempts = 2
        });
        using var receiver = new Peer();
        Assert.True(sender.Send(1));

        sender.Clock.Advance(TimeSpan.FromMilliseconds(99));
        Assert.False(sender.Transport.TryReceive(out _, out _));
        Assert.Single(sender.Inner.Sent);

        sender.Clock.Advance(TimeSpan.FromMilliseconds(1));
        Assert.False(sender.Transport.TryReceive(out _, out _));
        Assert.Equal(2, sender.Inner.Sent.Count);
        Assert.Equal(sender.Inner.Sent[0].Payload.ToArray(), sender.Inner.Sent[1].Payload.ToArray());
        receiver.Inject(sender.Inner.Sent[1]); // First datagram was lost.
        Assert.Equal(1, receiver.Receive());

        sender.Clock.Advance(TimeSpan.FromMilliseconds(199));
        Assert.False(sender.Transport.TryReceive(out _, out _));
        Assert.Equal(2, sender.Inner.Sent.Count);
        sender.Clock.Advance(TimeSpan.FromMilliseconds(1));
        Assert.False(sender.Transport.TryReceive(out _, out _));
        Assert.Equal(3, sender.Inner.Sent.Count);

        receiver.Inject(sender.Inner.Sent[2]); // First ACK was lost.
        Assert.False(receiver.Transport.TryReceive(out _, out _));
        Assert.Equal(new ulong[] { 1, 1 }, receiver.Acknowledgements());

        // Give the final retry a full ACK interval. An ACK already queued at
        // the deadline wins over disconnect and releases the send window.
        sender.Clock.Advance(TimeSpan.FromMilliseconds(200));
        sender.Inject(receiver.Inner.Sent[^1]);
        Assert.False(sender.Transport.TryReceive(out _, out _));
        Assert.False(sender.Transport.TryReceiveDisconnect(out _));
        Assert.Equal(3, sender.Inner.Sent.Count);
        Assert.True(sender.Send(2));
        Assert.Equal(2UL, Sequence(sender.Inner.Sent[^1]));
    }

    [Fact]
    public void RejectedRetries_CountAndBackOff_ThenCloseExactlyOnceAndFreeBudget()
    {
        using var peer = new Peer(new ReliableNetworkTransportOptions
        {
            MaximumConnections = 2,
            MaximumTotalPendingSendBytes = 22,
            RetransmitInterval = TimeSpan.FromMilliseconds(10),
            MaximumRetransmitInterval = TimeSpan.FromMilliseconds(20),
            MaximumRetransmitAttempts = 2
        });
        var endpoint = new NetworkEndpoint("peer", 3100);
        var other = peer.Transport.Connect(endpoint);
        var packet = new NetworkPacket(new PacketId(42), NetworkChannel.Reliable, new byte[] { 1 });
        Assert.True(peer.Send(1));
        Assert.False(peer.Transport.Send(other, packet));
        peer.Inner.AcceptSends = false;

        peer.Clock.Advance(TimeSpan.FromMilliseconds(10));
        Assert.False(peer.Transport.TryReceive(out _, out _));
        Assert.False(peer.Transport.TryReceive(out _, out _));
        Assert.Equal(2, peer.Inner.SendAttempts);

        peer.Clock.Advance(TimeSpan.FromMilliseconds(20));
        Assert.False(peer.Transport.TryReceive(out _, out _));
        Assert.Equal(3, peer.Inner.SendAttempts);
        peer.Clock.Advance(TimeSpan.FromMilliseconds(19));
        Assert.False(peer.Transport.TryReceive(out _, out _));
        Assert.Empty(peer.Inner.Disconnected);
        peer.Clock.Advance(TimeSpan.FromMilliseconds(1));
        Assert.False(peer.Transport.TryReceive(out _, out _));
        Assert.Equal(new[] { peer.Connection }, peer.Inner.Disconnected);
        Assert.Equal(3, peer.Inner.SendAttempts);
        Assert.False(peer.Send(2));

        // A pending timeout notification owns its capacity slot. Duplicated
        // inner events and late connect results must not resurrect this peer.
        Assert.Throws<InvalidOperationException>(() => peer.Transport.Connect(endpoint));
        peer.Inner.ConnectResults.Enqueue(new NetworkTransportConnectResult(
            peer.Connection, NetworkTransportConnectStatus.Connected));
        Assert.False(peer.Transport.TryReceiveConnectResult(out _));
        peer.Inner.RemoteDisconnects.Enqueue(peer.Connection);
        Assert.True(peer.Transport.TryReceiveDisconnect(out var disconnected));
        Assert.Equal(peer.Connection, disconnected);
        Assert.False(peer.Transport.TryReceiveDisconnect(out _));

        peer.Inner.AcceptSends = true;
        Assert.True(peer.Transport.Send(other, packet)); // Global pending byte budget freed.
        peer.Reconnect();
        Assert.False(peer.Transport.TryReceive(out _, out _));
        Assert.False(peer.Transport.TryReceiveDisconnect(out _));
    }

    [Fact]
    public void AbsoluteDeadline_DropsReadyAndReorderedData_WithoutClosingOtherPeer()
    {
        using var sender = new Peer(new ReliableNetworkTransportOptions
        {
            ReliableDeliveryTimeout = TimeSpan.FromMilliseconds(50),
            MaximumRetransmitAttempts = 100,
            MaximumTotalReorderBufferBytes = 1
        });
        using var receiver = new Peer();
        var other = sender.Transport.Connect(new NetworkEndpoint("peer", 3100));
        var frames = SendFrames(receiver, 4);
        Assert.True(sender.Send(1));

        sender.Inject(frames[0], frames[1], frames[3]);
        Assert.Equal(1, sender.Receive()); // A ready packet and a future packet remain.

        sender.Clock.Advance(TimeSpan.FromMilliseconds(50));
        Assert.False(sender.Transport.TryReceive(out _, out _));
        Assert.True(sender.Transport.TryReceiveDisconnect(out var disconnected));
        Assert.Equal(sender.Connection, disconnected);
        Assert.False(sender.Send(2));

        // Timeout releases global reorder memory and preserves other peers.
        sender.Inner.Incoming.Enqueue((other, frames[1]));
        Assert.False(sender.Transport.TryReceive(out _, out _));
        sender.Inner.Incoming.Enqueue((other, frames[0]));
        Assert.True(sender.Transport.TryReceive(out var connection, out var packet));
        Assert.Equal(other, connection);
        Assert.Equal((byte)1, Assert.Single(packet.Payload.ToArray()));
        Assert.True(sender.Transport.TryReceive(out connection, out packet));
        Assert.Equal(other, connection);
        Assert.Equal((byte)2, Assert.Single(packet.Payload.ToArray()));
        Assert.False(sender.Transport.TryReceiveDisconnect(out _));
    }

    [Fact]
    public void StopAndStart_ClearsUnobservedTimeoutNotifications()
    {
        using var peer = new Peer(new ReliableNetworkTransportOptions
        {
            ReliableDeliveryTimeout = TimeSpan.FromMilliseconds(10),
            MaximumConnections = 1,
            MaximumTotalPendingSendBytes = 22
        });
        Assert.True(peer.Send(1));
        peer.Clock.Advance(TimeSpan.FromMilliseconds(10));
        Assert.False(peer.Transport.TryReceive(out _, out _));
        Assert.Single(peer.Inner.Disconnected);

        peer.Transport.Stop();
        Assert.False(peer.Clock.IsRunning);
        peer.Transport.Start(null);
        Assert.Equal(TimeSpan.Zero, peer.Clock.Elapsed);
        peer.Reconnect();
        Assert.True(peer.Send(1));
        Assert.False(peer.Transport.TryReceiveDisconnect(out _));
    }

    [Fact]
    public void SessionPoll_UsesOneFrameBudgetAcrossReceives_AndCountsMalformedFrames()
    {
        using var inner = new ManualTransport();
        using var session = new NetworkSession(new ReliableNetworkTransport(inner,
            new ReliableNetworkTransportOptions { MaximumFramesPerPoll = 2 }, new TestClock()));
        session.Start();
        var connection = session.Connect(new NetworkEndpoint("poll-peer", 3100));
        inner.ConnectResults.Enqueue(new NetworkTransportConnectResult(
            connection.Id, NetworkTransportConnectStatus.Connected));
        var received = new List<byte>();
        session.PacketReceived += (_, packet) => received.Add(packet.Payload.Span[0]);
        inner.Incoming.Enqueue((connection.Id, new NetworkPacket(
            new PacketId(ushort.MaxValue), NetworkChannel.Unreliable, new byte[] { 0 })));
        for (byte i = 1; i <= 5; i++)
        {
            inner.Incoming.Enqueue((connection.Id, new NetworkPacket(
                new PacketId(42), NetworkChannel.Unreliable, new[] { i })));
        }

        session.Update();
        Assert.Equal(new byte[] { 1 }, received);
        Assert.Equal(4, inner.Incoming.Count);
        session.Update();
        Assert.Equal(new byte[] { 1, 2, 3 }, received);
        session.Update();
        Assert.Equal(new byte[] { 1, 2, 3, 4, 5 }, received);
    }

    [Fact]
    public void DeferredConnectResults_DoNotConsumeApplicationFramesBeforeEstablishment()
    {
        using var inner = new ManualTransport();
        using var session = new NetworkSession(new ReliableNetworkTransport(inner,
            new ReliableNetworkTransportOptions { MaximumFramesPerPoll = 1 }, new TestClock()));
        session.Start();
        var a = session.Connect(new NetworkEndpoint("peer-a", 3100));
        var b = session.Connect(new NetworkEndpoint("peer-b", 3100));
        inner.ConnectResults.Enqueue(new NetworkTransportConnectResult(a.Id, NetworkTransportConnectStatus.Connected));
        inner.ConnectResults.Enqueue(new NetworkTransportConnectResult(b.Id, NetworkTransportConnectStatus.Connected));
        inner.Incoming.Enqueue((b.Id,
            new NetworkPacket(new PacketId(42), NetworkChannel.Unreliable, new byte[] { 1 })));
        var delivered = new List<ConnectionId>();
        session.PacketReceived += (id, _) => delivered.Add(id);

        session.Update();
        Assert.Equal(NetworkConnectionState.Connecting, b.State);
        Assert.Empty(delivered);
        Assert.Single(inner.Incoming);
        session.Update();
        Assert.Equal(NetworkConnectionState.Connected, b.State);
        Assert.Empty(delivered);
        session.Update();
        Assert.Equal(new[] { b.Id }, delivered);
    }

    [Fact]
    public void DeferredLifecycleEvents_DoNotPostponeReliableDeliveryDeadline()
    {
        using var inner = new ManualTransport();
        var clock = new TestClock();
        using var session = new NetworkSession(new ReliableNetworkTransport(inner,
            new ReliableNetworkTransportOptions
            {
                MaximumFramesPerPoll = 1,
                ReliableDeliveryTimeout = TimeSpan.FromMilliseconds(50)
            }, clock));
        session.Start();
        var a = session.Connect(new NetworkEndpoint("deadline-a", 3100));
        inner.ConnectResults.Enqueue(new NetworkTransportConnectResult(
            a.Id, NetworkTransportConnectStatus.Connected));
        session.Update();
        var packet = new NetworkPacket(new PacketId(42), NetworkChannel.Reliable, new byte[] { 1 });
        Assert.True(session.Send(a.Id, packet));

        var b = session.Connect(new NetworkEndpoint("deadline-b", 3100));
        inner.ConnectResults.Enqueue(new NetworkTransportConnectResult(
            b.Id, NetworkTransportConnectStatus.Connected));
        clock.Advance(TimeSpan.FromMilliseconds(50));
        session.Update(); // Establishment budget exhausted: no packet phase.
        Assert.Equal(a.Id, Assert.Single(inner.Disconnected));
        Assert.False(session.Send(a.Id, packet));

        session.Update();
        Assert.False(session.TryGetConnection(a.Id, out _));
        Assert.True(session.TryGetConnection(b.Id, out _));
    }

    [Fact]
    public void BoundedStandalonePoll_StillExpiresPendingDeliveryUnderInvalidTraffic()
    {
        using var peer = new Peer(new ReliableNetworkTransportOptions
        {
            MaximumFramesPerPoll = 2,
            ReliableDeliveryTimeout = TimeSpan.FromMilliseconds(50)
        });
        Assert.True(peer.Send(1));
        var malformed = new NetworkPacket(new PacketId(ushort.MaxValue),
            NetworkChannel.Unreliable, new byte[] { 0 });
        peer.Inject(malformed, malformed, malformed, malformed, malformed);
        peer.Clock.Advance(TimeSpan.FromMilliseconds(50));
        Assert.False(peer.Transport.TryReceive(out _, out _));
        Assert.Equal(3, peer.Inner.Incoming.Count);
        Assert.True(peer.Transport.TryReceiveDisconnect(out var disconnected));
        Assert.Equal(peer.Connection, disconnected);
    }

    private static NetworkPacket[] SendFrames(Peer sender, int count)
    {
        for (var i = 1; i <= count; i++)
        {
            Assert.True(sender.Send((byte)i));
        }
        return sender.Inner.Sent.ToArray();
    }

    private static ulong Sequence(NetworkPacket packet) =>
        BinaryPrimitives.ReadUInt64LittleEndian(packet.Payload.Span.Slice(6, 8));

    private sealed class Peer : IDisposable
    {
        public ManualTransport Inner { get; } = new();
        public TestClock Clock { get; } = new();
        public ReliableNetworkTransport Transport { get; }
        public ConnectionId Connection { get; private set; }

        public Peer(ReliableNetworkTransportOptions? options = null)
        {
            Transport = new ReliableNetworkTransport(Inner, options ?? new(), Clock);
            Transport.Start(null);
            Reconnect();
        }

        public void Reconnect() => Connection = Transport.Connect(new NetworkEndpoint("peer", 3100));

        public bool Send(byte value) => Transport.Send(Connection,
            new NetworkPacket(new PacketId(42), NetworkChannel.Reliable, new[] { value }));

        public void Inject(params NetworkPacket[] packets)
        {
            foreach (var packet in packets)
            {
                Inner.Incoming.Enqueue((Connection, packet));
            }
        }

        public int Receive()
        {
            Assert.True(Transport.TryReceive(out var connection, out var packet));
            Assert.Equal(Connection, connection);
            Assert.Equal(new PacketId(42), packet.Id);
            Assert.Equal(NetworkChannel.Reliable, packet.Channel);
            return Assert.Single(packet.Payload.ToArray());
        }

        public ulong[] Acknowledgements() => Inner.Sent.Select(Sequence).ToArray();

        public void Dispose() => Transport.Dispose();
    }

    private sealed class ManualTransport : INetworkTransport
    {
        private ulong _nextConnection;
        public NetworkTransportCapabilities Capabilities => NetworkTransportCapabilities.Unreliable;
        public bool IsRunning { get; private set; }
        public List<NetworkPacket> Sent { get; } = new();
        public int SendAttempts { get; private set; }
        public bool AcceptSends { get; set; } = true;
        public List<ConnectionId> Disconnected { get; } = new();
        public Queue<ConnectionId> RemoteDisconnects { get; } = new();
        public Queue<NetworkTransportConnectResult> ConnectResults { get; } = new();
        public Queue<(ConnectionId Connection, NetworkPacket Packet)> Incoming { get; } = new();

        public void Start(NetworkListenEndpoint? listenEndpoint) => IsRunning = true;
        public void Stop() => IsRunning = false;
        public ConnectionId Connect(NetworkEndpoint endpoint) => new(++_nextConnection);

        public bool TryReceiveConnectResult(out NetworkTransportConnectResult result)
        {
            return ConnectResults.TryDequeue(out result);
        }

        public bool TryAccept(out ConnectionId connection, out NetworkEndpoint remoteEndpoint)
        {
            connection = default;
            remoteEndpoint = default;
            return false;
        }

        public void Disconnect(ConnectionId connection) => Disconnected.Add(connection);

        public bool TryReceiveDisconnect(out ConnectionId connection)
        {
            return RemoteDisconnects.TryDequeue(out connection);
        }

        public bool Send(ConnectionId connection, NetworkPacket packet)
        {
            SendAttempts++;
            if (!AcceptSends)
            {
                return false;
            }

            Sent.Add(packet);
            return true;
        }

        public bool TryReceive(out ConnectionId connection, out NetworkPacket packet)
        {
            var received = Incoming.TryDequeue(out var item);
            connection = item.Connection;
            packet = item.Packet;
            return received;
        }

        public void Dispose() => Stop();
    }
}
