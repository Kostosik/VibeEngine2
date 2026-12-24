using System.Buffers.Binary;
using System.Text;
using Engine.Core.Time;

namespace Engine.Networking.Replication;

public sealed class ReplicationEnvelopeSerializer
{
    public const int HeaderSize = 26;

    private static readonly UTF8Encoding Utf8 =
        new(false, true);

    private readonly ReplicationProtocolLimits _limits;

    public ReplicationEnvelopeSerializer(
        ReplicationProtocolLimits? limits = null)
    {
        _limits = limits ?? new ReplicationProtocolLimits();

        _limits.Validate();
    }

    internal int GetEncodedSize(
    ReplicationEnvelope envelope)
    {
        ValidateEnvelope(envelope);

        return GetSerializedSize(envelope);
    }

    public byte[] Serialize(
        ReplicationEnvelope envelope)
    {
        var size = GetEncodedSize(envelope);

        var result = new byte[size];

        var writer = new PacketWriter(result);

        writer.WriteByte(
            ReplicationEnvelope.ProtocolVersion);

        writer.WriteByte((byte)envelope.Operation);

        writer.WriteUInt64(envelope.Epoch);

        writer.WriteUInt64(envelope.Sequence);

        writer.WriteUInt64(envelope.ServerTick.Value);

        if (envelope.HasEntityState)
        {
            var state = envelope.State!;

            writer.WriteUInt64(state.Id.Value);

            writer.WriteInt32(state.Components.Count);

            foreach (var component in state.Components)
            {
                writer.WriteString(component.Id);

                writer.WriteInt32(component.Payload.Length);

                writer.WriteBytes(component.Payload.Span);
            }
        }
        else if (envelope.Operation is
                 ReplicationStreamOperation.SnapshotBegin or
                 ReplicationStreamOperation.SnapshotEnd)
        {
            writer.WriteInt32(
                envelope.SnapshotEntityCount);
        }

        return result;
    }

    public ReplicationEnvelope Deserialize(
        ReadOnlySpan<byte> payload)
    {
        if (payload.Length < HeaderSize ||
            payload.Length > _limits.MaxPacketBytes)
        {
            throw new InvalidDataException(
                "Invalid replication packet size.");
        }

        var reader = new PacketReader(payload);

        if (reader.ReadByte() !=
            ReplicationEnvelope.ProtocolVersion)
        {
            throw new InvalidDataException(
                "Unsupported replication protocol version.");
        }

        var operation =
            (ReplicationStreamOperation)reader.ReadByte();

        if (!Enum.IsDefined(operation))
        {
            throw new InvalidDataException(
                "Unknown replication stream operation.");
        }

        var epoch = reader.ReadUInt64();

        var sequence = reader.ReadUInt64();

        var tick = new Tick(reader.ReadUInt64());

        if (epoch == 0 || sequence == 0)
        {
            throw new InvalidDataException(
                "Invalid replication stream identity.");
        }

        ReplicatedEntityState? state = null;

        var snapshotEntityCount = 0;

        if (operation is
            ReplicationStreamOperation.Spawn or
            ReplicationStreamOperation.Update or
            ReplicationStreamOperation.Despawn)
        {
            state = ReadEntityState(
                ref reader,
                operation);
        }
        else if (operation is
                 ReplicationStreamOperation.SnapshotBegin or
                 ReplicationStreamOperation.SnapshotEnd)
        {
            snapshotEntityCount = reader.ReadInt32();
        }

        if (reader.Remaining != 0)
        {
            throw new InvalidDataException(
                "Unexpected replication packet data.");
        }

        var envelope = new ReplicationEnvelope(
            epoch,
            sequence,
            tick,
            operation,
            state,
            snapshotEntityCount);

        ValidateEnvelope(envelope);

        return envelope;
    }

    private ReplicatedEntityState ReadEntityState(
        ref PacketReader reader,
        ReplicationStreamOperation operation)
    {
        var networkId =
            new NetworkEntityId(reader.ReadUInt64());

        if (!networkId.IsValid)
        {
            throw new InvalidDataException(
                "Invalid network entity ID.");
        }

        var count = reader.ReadInt32();

        // Each component requires at least:
        // ID length (4), ID (1), payload length (4).

        if (count < 0 ||
            count > _limits.MaxComponentsPerEntity ||
            count > reader.Remaining / 9)
        {
            throw new InvalidDataException(
                "Invalid replication component count.");
        }

        if (operation ==
                ReplicationStreamOperation.Despawn &&
            count != 0)
        {
            throw new InvalidDataException(
                "Despawn cannot contain components.");
        }

        var components =
            new ReplicatedComponentState[count];

        for (var i = 0; i < count; i++)
        {
            var idLength = reader.ReadInt32();

            if (idLength <= 0 ||
                idLength > _limits.MaxComponentIdBytes)
            {
                throw new InvalidDataException(
                    "Invalid component ID length.");
            }

            string id;

            try
            {
                id = Utf8.GetString(
                    reader.ReadBytes(idLength));
            }
            catch (DecoderFallbackException exception)
            {
                throw new InvalidDataException(
                    "Invalid component ID encoding.",
                    exception);
            }

            if (string.IsNullOrWhiteSpace(id))
            {
                throw new InvalidDataException(
                    "Invalid component ID.");
            }

            var payloadLength = reader.ReadInt32();

            if (payloadLength < 0 ||
                payloadLength >
                    _limits.MaxComponentPayloadBytes)
            {
                throw new InvalidDataException(
                    "Invalid component payload length.");
            }

            components[i] =
                ReplicatedComponentState.FromOwnedPayload(
                    id,
                    reader.ReadBytes(payloadLength)
                        .ToArray());
        }

        return ReplicatedEntityState.FromOwnedComponents(
            networkId,
            components);
    }

    private void ValidateEnvelope(
        ReplicationEnvelope envelope)
    {
        if (envelope.Epoch == 0 ||
            envelope.Sequence == 0 ||
            !Enum.IsDefined(envelope.Operation))
        {
            throw new InvalidDataException(
                "Invalid replication envelope.");
        }

        if (envelope.HasEntityState)
        {
            var state = envelope.State;

            if (state is null ||
                !state.Id.IsValid ||
                envelope.SnapshotEntityCount != 0 ||
                state.Components.Count >
                    _limits.MaxComponentsPerEntity)
            {
                throw new InvalidDataException(
                    "Invalid replication entity state.");
            }

            if (envelope.Operation ==
                    ReplicationStreamOperation.Despawn &&
                state.Components.Count != 0)
            {
                throw new InvalidDataException(
                    "Despawn cannot contain components.");
            }

            foreach (var component in state.Components)
            {
                if (component is null ||
                    string.IsNullOrWhiteSpace(component.Id) ||
                    component.Payload.Length >
                        _limits.MaxComponentPayloadBytes)
                {
                    throw new InvalidDataException(
                        "Invalid replication component.");
                }

                int idBytes;

                try
                {
                    idBytes = Utf8.GetByteCount(component.Id);
                }
                catch (EncoderFallbackException exception)
                {
                    throw new InvalidDataException(
                        "Invalid component ID encoding.",
                        exception);
                }

                if (idBytes > _limits.MaxComponentIdBytes)
                {
                    throw new InvalidDataException(
                        "Component ID exceeds size limit.");
                }
            }

            return;
        }

        if (envelope.State is not null)
        {
            throw new InvalidDataException(
                "Control message cannot contain entity state.");
        }

        if (envelope.Operation ==
            ReplicationStreamOperation.SnapshotApplied)
        {
            if (envelope.SnapshotEntityCount != 0)
            {
                throw new InvalidDataException(
                    "Invalid snapshot confirmation.");
            }

            return;
        }

        if (envelope.SnapshotEntityCount < 0 ||
            envelope.SnapshotEntityCount >
                _limits.MaxSnapshotEntities)
        {
            throw new InvalidDataException(
                "Invalid snapshot entity count.");
        }
    }

    private int GetSerializedSize(
        ReplicationEnvelope envelope)
    {
        long size = HeaderSize;

        if (envelope.HasEntityState)
        {
            size += sizeof(ulong) + sizeof(int);

            foreach (var component in
                     envelope.State!.Components)
            {
                size += sizeof(int);

                size += Utf8.GetByteCount(component.Id);

                size += sizeof(int);

                size += component.Payload.Length;
            }
        }
        else if (envelope.Operation is
                 ReplicationStreamOperation.SnapshotBegin or
                 ReplicationStreamOperation.SnapshotEnd)
        {
            size += sizeof(int);
        }

        if (size > _limits.MaxPacketBytes)
        {
            throw new InvalidDataException(
                "Replication packet exceeds size limit.");
        }

        return (int)size;
    }

    private ref struct PacketReader
    {
        private ReadOnlySpan<byte> _remaining;

        public PacketReader(ReadOnlySpan<byte> payload)
        {
            _remaining = payload;
        }

        public int Remaining => _remaining.Length;

        public byte ReadByte() =>
            ReadBytes(1)[0];

        public int ReadInt32() =>
            BinaryPrimitives.ReadInt32LittleEndian(
                ReadBytes(sizeof(int)));

        public ulong ReadUInt64() =>
            BinaryPrimitives.ReadUInt64LittleEndian(
                ReadBytes(sizeof(ulong)));

        public ReadOnlySpan<byte> ReadBytes(int length)
        {
            if (length < 0 ||
                length > _remaining.Length)
            {
                throw new InvalidDataException(
                    "Truncated replication packet.");
            }

            var result = _remaining[..length];

            _remaining = _remaining[length..];

            return result;
        }
    }

    private ref struct PacketWriter
    {
        private Span<byte> _remaining;

        public PacketWriter(Span<byte> destination)
        {
            _remaining = destination;
        }

        public void WriteByte(byte value)
        {
            _remaining[0] = value;

            _remaining = _remaining[1..];
        }

        public void WriteInt32(int value)
        {
            BinaryPrimitives.WriteInt32LittleEndian(
                _remaining, value);

            _remaining = _remaining[sizeof(int)..];
        }

        public void WriteUInt64(ulong value)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(
                _remaining, value);

            _remaining = _remaining[sizeof(ulong)..];
        }

        public void WriteString(string value)
        {
            var length = Utf8.GetByteCount(value);

            WriteInt32(length);

            Utf8.GetBytes(
                value.AsSpan(),
                _remaining[..length]);

            _remaining = _remaining[length..];
        }

        public void WriteBytes(ReadOnlySpan<byte> value)
        {
            value.CopyTo(_remaining);

            _remaining = _remaining[value.Length..];
        }
    }
}