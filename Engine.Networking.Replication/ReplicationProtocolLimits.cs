namespace Engine.Networking.Replication;

public sealed class ReplicationProtocolLimits
{
    public int MaxPacketBytes { get; init; } =
        16 * 1024;

    public int MaxComponentsPerEntity { get; init; } =
        64;

    public int MaxComponentIdBytes { get; init; } =
        128;

    public int MaxComponentPayloadBytes { get; init; } =
        8 * 1024;

    public int MaxSnapshotEntities { get; init; } =
        16384;

    internal void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(
            MaxPacketBytes, 39);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
            MaxComponentsPerEntity);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
            MaxComponentIdBytes);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
            MaxComponentPayloadBytes);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
            MaxSnapshotEntities);

        if (MaxComponentIdBytes > MaxPacketBytes ||
            MaxComponentPayloadBytes > MaxPacketBytes)
        {
            throw new ArgumentException(
                "Component limits cannot exceed packet limit.");
        }
    }
}