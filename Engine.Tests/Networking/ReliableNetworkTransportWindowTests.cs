using System.Buffers.Binary;
using Engine.Networking.Connections;
using Engine.Networking.Packets;
using Engine.Networking.Transport;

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
        public ReliableNetworkTransport Transport { get; }
        public ConnectionId Connection { get; private set; }

        public Peer(ReliableNetworkTransportOptions? options = null)
        {
            Transport = new ReliableNetworkTransport(Inner, options ?? new());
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
        public Queue<(ConnectionId Connection, NetworkPacket Packet)> Incoming { get; } = new();

        public void Start(NetworkListenEndpoint? listenEndpoint) => IsRunning = true;
        public void Stop() => IsRunning = false;
        public ConnectionId Connect(NetworkEndpoint endpoint) => new(++_nextConnection);

        public bool TryReceiveConnectResult(out NetworkTransportConnectResult result)
        {
            result = default;
            return false;
        }

        public bool TryAccept(out ConnectionId connection, out NetworkEndpoint remoteEndpoint)
        {
            connection = default;
            remoteEndpoint = default;
            return false;
        }

        public void Disconnect(ConnectionId connection) { }

        public bool TryReceiveDisconnect(out ConnectionId connection)
        {
            connection = default;
            return false;
        }

        public bool Send(ConnectionId connection, NetworkPacket packet)
        {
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
