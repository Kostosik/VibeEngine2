using Engine.Networking.Packets;
using Engine.Serialization.Binary;

namespace Engine.Networking.Protocol;

internal sealed class ProtocolMessageSerializer :
    IBinarySerializer<ProtocolMessage>
{
    // 65534 and 65535 are used by ReliableNetworkTransport.
    // This ID is reserved only when the peer protocol is enabled.
    internal static readonly PacketId ControlPacketId =
        new(ushort.MaxValue - 2);

    private static readonly SerializationContext Context =
        new(
            maxStringBytes: 0,
            maxCollectionLength: NetworkProtocolOptions.MaximumAdmissionDataBytes,
            maxPayloadBytes: NetworkProtocolOptions.MaximumControlPayloadBytes);

    private static readonly ProtocolMessageSerializer Instance = new();

    // Keep the initial envelope stable so incompatible versions can be rejected.
    private enum Kind : byte
    {
        ClientHello = 1,
        AdmissionAccepted = 2,
        AdmissionAck = 3,
        AdmissionRejected = 4,
        Ping = 5,
        Pong = 6,
        Close = 7,
        CloseAck = 8
    }

    internal static byte[] Serialize(ProtocolMessage message) =>
        BinarySerializer.Serialize(message, Instance, Context);

    internal static ProtocolMessage Deserialize(ReadOnlySpan<byte> payload) =>
        BinarySerializer.Deserialize(payload, Instance, Context);

    internal static NetworkPacket CreatePacket(ProtocolMessage message) =>
        new(ControlPacketId, NetworkChannel.Reliable, Serialize(message));

    internal static ProtocolMessage ReadPacket(NetworkPacket packet)
    {
        if (packet.Id != ControlPacketId ||
            packet.Channel != NetworkChannel.Reliable)
        {
            throw new InvalidDataException(
                "Invalid protocol control packet ID or channel.");
        }

        return Deserialize(packet.Payload.Span);
    }

    void IBinarySerializer<ProtocolMessage>.Serialize(
        ref SerializationWriter writer,
        ProtocolMessage value)
    {
        switch (value)
        {
            case ProtocolMessage.ClientHello hello:
                writer.WriteByte((byte)Kind.ClientHello);
                WriteIdentity(ref writer, hello.Identity);
                writer.WriteBytes(hello.AdmissionData.Span);
                break;

            case ProtocolMessage.AdmissionAccepted accepted:
                writer.WriteByte((byte)Kind.AdmissionAccepted);
                WriteIdentity(ref writer, accepted.Identity);
                WriteClientId(ref writer, accepted.ClientId);
                break;

            case ProtocolMessage.AdmissionAck ack:
                writer.WriteByte((byte)Kind.AdmissionAck);
                WriteClientId(ref writer, ack.ClientId);
                break;

            case ProtocolMessage.AdmissionRejected rejected:
                writer.WriteByte((byte)Kind.AdmissionRejected);
                writer.WriteByte((byte)ValidateAdmissionReason(rejected.Reason));
                break;

            case ProtocolMessage.Ping ping:
                writer.WriteByte((byte)Kind.Ping);
                writer.WriteUInt64(ValidateSequence(ping.Sequence));
                break;

            case ProtocolMessage.Pong pong:
                writer.WriteByte((byte)Kind.Pong);
                writer.WriteUInt64(ValidateSequence(pong.Sequence));
                break;

            case ProtocolMessage.Close close:
                writer.WriteByte((byte)Kind.Close);
                writer.WriteByte((byte)ValidateCloseReason(close.Reason));
                break;

            case ProtocolMessage.CloseAck:
                writer.WriteByte((byte)Kind.CloseAck);
                break;

            default:
                throw new InvalidDataException("Unknown protocol message.");
        }
    }

    ProtocolMessage IBinarySerializer<ProtocolMessage>.Deserialize(
        ref SerializationReader reader)
    {
        return (Kind)reader.ReadByte() switch
        {
            Kind.ClientHello => new ProtocolMessage.ClientHello(
                ReadIdentity(ref reader),
                reader.ReadBytes()),

            Kind.AdmissionAccepted => new ProtocolMessage.AdmissionAccepted(
                ReadIdentity(ref reader),
                ReadClientId(ref reader)),

            Kind.AdmissionAck => new ProtocolMessage.AdmissionAck(
                ReadClientId(ref reader)),

            Kind.AdmissionRejected => new ProtocolMessage.AdmissionRejected(
                ValidateAdmissionReason((NetworkAdmissionReason)reader.ReadByte())),

            Kind.Ping => new ProtocolMessage.Ping(
                ValidateSequence(reader.ReadUInt64())),

            Kind.Pong => new ProtocolMessage.Pong(
                ValidateSequence(reader.ReadUInt64())),

            Kind.Close => new ProtocolMessage.Close(
                ValidateCloseReason((NetworkPeerCloseReason)reader.ReadByte())),

            Kind.CloseAck => new ProtocolMessage.CloseAck(),

            _ => throw new InvalidDataException("Unknown protocol message kind.")
        };
    }

    private static void WriteIdentity(
        ref SerializationWriter writer,
        NetworkProtocolIdentity identity)
    {
        ValidateIdentity(identity);

        writer.WriteUInt32(identity.ProtocolVersion);
        writer.WriteGuid(identity.ApplicationId);
        writer.WriteUInt32(identity.ApplicationProtocolVersion);

        if (identity.ProtocolVersion >= 2)
        {
            writer.WriteUInt32(identity.SimulationVersion);
        }
    }

    private static NetworkProtocolIdentity ReadIdentity(
        ref SerializationReader reader)
    {
        var protocolVersion = reader.ReadUInt32();
        var applicationId = reader.ReadGuid();
        var applicationProtocolVersion = reader.ReadUInt32();

        var simulationVersion = protocolVersion >= 2
            ? reader.ReadUInt32()
            : 0u;

        var identity = new NetworkProtocolIdentity(
            protocolVersion,
            applicationId,
            applicationProtocolVersion,
            simulationVersion);

        ValidateIdentity(identity);

        return identity;
    }

    private static void ValidateIdentity(
        NetworkProtocolIdentity identity)
    {
        if (!identity.IsValid ||
            (identity.ProtocolVersion < 2 &&
             identity.SimulationVersion != 0))
        {
            throw new InvalidDataException(
                "Invalid protocol or application identity.");
        }
    }

    private static void WriteClientId(
        ref SerializationWriter writer,
        NetworkClientId clientId)
    {
        writer.WriteUInt64(ValidateClientId(clientId).Value);
    }

    private static NetworkClientId ReadClientId(
        ref SerializationReader reader) =>
        ValidateClientId(new NetworkClientId(reader.ReadUInt64()));

    private static NetworkClientId ValidateClientId(
        NetworkClientId clientId)
    {
        if (!clientId.IsValid)
        {
            throw new InvalidDataException("Invalid network client ID.");
        }

        return clientId;
    }

    private static NetworkAdmissionReason ValidateAdmissionReason(
        NetworkAdmissionReason reason)
    {
        if (reason == NetworkAdmissionReason.None ||
            !Enum.IsDefined(reason))
        {
            throw new InvalidDataException("Invalid admission rejection reason.");
        }

        return reason;
    }

    private static NetworkPeerCloseReason ValidateCloseReason(
        NetworkPeerCloseReason reason)
    {
        if (!Enum.IsDefined(reason))
        {
            throw new InvalidDataException("Invalid protocol close reason.");
        }

        return reason;
    }

    private static ulong ValidateSequence(ulong sequence)
    {
        if (sequence == 0)
        {
            throw new InvalidDataException("Invalid heartbeat sequence.");
        }

        return sequence;
    }
}
