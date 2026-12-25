namespace Engine.Networking.Replication;

public sealed class ClientReplicationOptions
{
    public int MaxPendingPackets { get; init; } =
        4096;
    public int MaxReplicaEntities { get; init; } = 16384;
    public int MaxPendingBytes { get; init; } =
        16 * 1024 * 1024;

    public int MaxPacketsPerUpdate { get; init; } =
        256;

    public int MaxBytesPerUpdate { get; init; } =
        512 * 1024;

    internal void Validate(
        ReplicationProtocolLimits protocolLimits)
    {
        ArgumentNullException.ThrowIfNull(protocolLimits);

        protocolLimits.Validate();

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
            MaxPendingPackets);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
            MaxPendingBytes);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
            MaxPacketsPerUpdate);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
            MaxBytesPerUpdate);

        if (MaxPacketsPerUpdate > MaxPendingPackets)
        {
            throw new ArgumentException(
                "Update packet budget cannot exceed " +
                "pending packet limit.");
        }

        if (MaxBytesPerUpdate > MaxPendingBytes)
        {
            throw new ArgumentException(
                "Update byte budget cannot exceed " +
                "pending byte limit.");
        }

        if (MaxPendingBytes < protocolLimits.MaxPacketBytes ||
            MaxBytesPerUpdate < protocolLimits.MaxPacketBytes)
        {
            throw new ArgumentException(
                "Byte limits must allow processing " +
                "at least one maximum-sized packet.");
        }
        if (MaxReplicaEntities <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(MaxReplicaEntities));
        }
    }
}