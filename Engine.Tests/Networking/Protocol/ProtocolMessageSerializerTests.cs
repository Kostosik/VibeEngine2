using System.Buffers.Binary;
using Engine.Networking.Packets;
using Engine.Networking.Protocol;

namespace Engine.Tests.Networking.Protocol;

public sealed class ProtocolMessageSerializerTests
{
    private static readonly NetworkProtocolIdentity Identity =
        new(1, new Guid("12345678-1234-5678-9abc-123456789abc"), 3);

    [Fact]
    public void ClientHello_PreservesIdentityAndBoundedAdmissionData()
    {
        var data = Enumerable.Range(
                0,
                NetworkProtocolOptions.MaximumAdmissionDataBytes)
            .Select(value => (byte)value)
            .ToArray();

        var packet = ProtocolMessageSerializer.CreatePacket(
            new ProtocolMessage.ClientHello(Identity, data));

        Assert.Equal(new PacketId(65533), packet.Id);
        Assert.Equal(NetworkChannel.Reliable, packet.Channel);
        Assert.InRange(
            packet.Payload.Length,
            1,
            NetworkProtocolOptions.MaximumControlPayloadBytes);

        var restored = Assert.IsType<ProtocolMessage.ClientHello>(
            ProtocolMessageSerializer.ReadPacket(packet));

        Assert.Equal(Identity, restored.Identity);
        Assert.Equal(data, restored.AdmissionData.ToArray());
    }

    [Fact]
    public void ControlMessages_RoundTrip()
    {
        var emptyHello = Assert.IsType<ProtocolMessage.ClientHello>(
            ProtocolMessageSerializer.Deserialize(
                ProtocolMessageSerializer.Serialize(
                    new ProtocolMessage.ClientHello(Identity, ReadOnlyMemory<byte>.Empty))));

        Assert.Equal(Identity, emptyHello.Identity);
        Assert.True(emptyHello.AdmissionData.IsEmpty);

        ProtocolMessage[] messages =
        [
            new ProtocolMessage.AdmissionAccepted(Identity, new NetworkClientId(12)),
            new ProtocolMessage.AdmissionAck(new NetworkClientId(12)),
            new ProtocolMessage.AdmissionRejected(NetworkAdmissionReason.ServerFull),
            new ProtocolMessage.Ping(7),
            new ProtocolMessage.Pong(7),
            new ProtocolMessage.Close(NetworkPeerCloseReason.SessionStopped),
            new ProtocolMessage.CloseAck()
        ];

        foreach (var message in messages)
        {
            var payload = ProtocolMessageSerializer.Serialize(message);
            var restored = ProtocolMessageSerializer.Deserialize(payload);

            Assert.Equal(message, restored);
        }
    }

    [Fact]
    public void AdmissionAck_UsesStableLittleEndianWireFormat()
    {
        var payload = ProtocolMessageSerializer.Serialize(
            new ProtocolMessage.AdmissionAck(
                new NetworkClientId(0x0102030405060708UL)));

        Assert.Equal(
            new byte[] { 3, 8, 7, 6, 5, 4, 3, 2, 1 },
            payload);
    }

    [Fact]
    public void Deserialize_RejectsTruncatedAndTrailingData()
    {
        var payload = ProtocolMessageSerializer.Serialize(
            new ProtocolMessage.AdmissionAccepted(
                Identity,
                new NetworkClientId(12)));

        Assert.Throws<InvalidDataException>(() =>
            ProtocolMessageSerializer.Deserialize(payload[..^1]));

        Assert.Throws<InvalidDataException>(() =>
            ProtocolMessageSerializer.Deserialize([.. payload, 0]));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(255)]
    public void Deserialize_RejectsUnknownMessageKind(byte kind)
    {
        Assert.Throws<InvalidDataException>(() =>
            ProtocolMessageSerializer.Deserialize([kind]));
    }

    [Fact]
    public void Deserialize_RejectsOversizedPayloadAndAdmissionLength()
    {
        var payload = new byte[NetworkProtocolOptions.MaximumControlPayloadBytes + 1];
        Assert.Throws<InvalidDataException>(() =>
            ProtocolMessageSerializer.Deserialize(payload));

        var hello = ProtocolMessageSerializer.Serialize(
            new ProtocolMessage.ClientHello(Identity, ReadOnlyMemory<byte>.Empty));

        // Kind + ProtocolVersion + ApplicationId + ApplicationProtocolVersion.
        const int lengthOffset = 1 + sizeof(uint) + 16 + sizeof(uint);

        BinaryPrimitives.WriteInt32LittleEndian(
            hello.AsSpan(lengthOffset),
            NetworkProtocolOptions.MaximumAdmissionDataBytes + 1);

        Assert.Throws<InvalidDataException>(() =>
            ProtocolMessageSerializer.Deserialize(hello));

        BinaryPrimitives.WriteInt32LittleEndian(
            hello.AsSpan(lengthOffset),
            -1);

        Assert.Throws<InvalidDataException>(() =>
            ProtocolMessageSerializer.Deserialize(hello));
    }

    [Fact]
    public void Serialize_RejectsOversizedAdmissionData()
    {
        Assert.Throws<InvalidDataException>(() =>
            ProtocolMessageSerializer.Serialize(
                new ProtocolMessage.ClientHello(
                    Identity,
                    new byte[NetworkProtocolOptions.MaximumAdmissionDataBytes + 1])));
    }

    [Fact]
    public void Deserialize_RejectsInvalidIdentityAndClientId()
    {
        var hello = ProtocolMessageSerializer.Serialize(
            new ProtocolMessage.ClientHello(Identity, ReadOnlyMemory<byte>.Empty));

        // Set the protocol version to zero.
        hello.AsSpan(1, sizeof(uint)).Clear();

        Assert.Throws<InvalidDataException>(() =>
            ProtocolMessageSerializer.Deserialize(hello));

        Assert.Throws<InvalidDataException>(() =>
            ProtocolMessageSerializer.Deserialize([3, 0, 0, 0, 0, 0, 0, 0, 0]));
    }

    [Theory]
    [InlineData(4, 0)]
    [InlineData(4, 255)]
    [InlineData(7, 0)]
    [InlineData(7, 255)]
    public void Deserialize_RejectsInvalidReason(byte kind, byte reason)
    {
        Assert.Throws<InvalidDataException>(() =>
            ProtocolMessageSerializer.Deserialize([kind, reason]));
    }

    [Fact]
    public void Deserialize_RejectsZeroHeartbeatSequence()
    {
        Assert.Throws<InvalidDataException>(() =>
            ProtocolMessageSerializer.Deserialize([5, 0, 0, 0, 0, 0, 0, 0, 0]));
    }

    [Fact]
    public void ReadPacket_RejectsWrongIdOrDeliveryChannel()
    {
        var payload = ProtocolMessageSerializer.Serialize(new ProtocolMessage.CloseAck());

        Assert.Throws<InvalidDataException>(() =>
            ProtocolMessageSerializer.ReadPacket(
                new NetworkPacket(new PacketId(1), NetworkChannel.Reliable, payload)));

        Assert.Throws<InvalidDataException>(() =>
            ProtocolMessageSerializer.ReadPacket(
                new NetworkPacket(
                    ProtocolMessageSerializer.ControlPacketId,
                    NetworkChannel.Unreliable,
                    payload)));
    }
}
