using System.Buffers.Binary;
using Engine.Core.Time;
using Engine.Networking.Packets;

namespace Engine.Networking.Simulation;

public static class SimulationTickProtocol
{
    public static PacketId SamplePacketId { get; } =
        new(6);

    public const int PayloadSize = 24;

    public static byte[] Serialize(
        SimulationTickSample sample)
    {
        if (!sample.IsValid)
        {
            throw new ArgumentException(
                "Invalid simulation tick sample.",
                nameof(sample));
        }

        var payload = new byte[PayloadSize];

        BinaryPrimitives.WriteUInt64LittleEndian(
            payload.AsSpan(0, 8),
            sample.Sequence);

        BinaryPrimitives.WriteUInt64LittleEndian(
            payload.AsSpan(8, 8),
            sample.NextTick.Value);

        BinaryPrimitives.WriteInt32LittleEndian(
            payload.AsSpan(16, 4),
            sample.SimulationRate);

        BinaryPrimitives.WriteInt32LittleEndian(
            payload.AsSpan(20, 4),
            sample.MaxFutureTicks);

        return payload;
    }

    public static bool TryDeserialize(
        ReadOnlySpan<byte> payload,
        out SimulationTickSample sample)
    {
        sample = default;

        if (payload.Length != PayloadSize)
        {
            return false;
        }

        var candidate = new SimulationTickSample(
            BinaryPrimitives.ReadUInt64LittleEndian(
                payload.Slice(0, 8)),

            new Tick(
                BinaryPrimitives.ReadUInt64LittleEndian(
                    payload.Slice(8, 8))),

            BinaryPrimitives.ReadInt32LittleEndian(
                payload.Slice(16, 4)),

            BinaryPrimitives.ReadInt32LittleEndian(
                payload.Slice(20, 4)));

        if (!candidate.IsValid)
        {
            return false;
        }

        sample = candidate;

        return true;
    }
}