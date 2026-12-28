namespace Engine.Networking.Replication;

public sealed class ServerReplicationOptions
{
    public int MaxConcurrentInitialSyncs { get; init; } =
    8;

    public TimeSpan InitialSyncTimeout { get; init; } =
        TimeSpan.FromSeconds(30);
    public TimeSpan PublicationTimeout { get; init; } =
    TimeSpan.FromSeconds(10);
    public int MaxReplicatedEntities { get; init; } =
        16384;

    public int MaxCapturedBytes { get; init; } =
        32 * 1024 * 1024;
    /// <summary>
    /// Maximum combined encoded size of distinct retained
    /// replication frames, including the latest frame.
    /// </summary>
    public long MaxRetainedFrameBytes { get; init; } =
        128L * 1024 * 1024;
    public int MaxPeers { get; init; } =
        256;

    public int MaxPacketsPerPeerPerUpdate { get; init; } =
        128;

    public int MaxBytesPerPeerPerUpdate { get; init; } =
        256 * 1024;

    public int MaxPacketsPerUpdate { get; init; } =
        4096;

    public int MaxBytesPerUpdate { get; init; } =
        4 * 1024 * 1024;

    internal void Validate(
        ReplicationProtocolLimits protocolLimits)
    {
        ArgumentNullException.ThrowIfNull(protocolLimits);

        protocolLimits.Validate();

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
            MaxReplicatedEntities);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
            MaxCapturedBytes);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
            MaxPeers);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
            MaxPacketsPerPeerPerUpdate);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
            MaxBytesPerPeerPerUpdate);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
            MaxPacketsPerUpdate);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
            MaxBytesPerUpdate);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
    MaxConcurrentInitialSyncs);

        if (InitialSyncTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(InitialSyncTimeout));
        }
        if (MaxReplicatedEntities >
            protocolLimits.MaxSnapshotEntities)
        {
            throw new ArgumentException(
                "Replicated entity limit cannot exceed " +
                "the protocol snapshot entity limit.");
        }

        if (MaxCapturedBytes <
            protocolLimits.MaxPacketBytes)
        {
            throw new ArgumentException(
                "Capture budget must allow at least " +
                "one maximum-sized packet.");
        }
        if (MaxRetainedFrameBytes < MaxCapturedBytes)
        {
            throw new ArgumentOutOfRangeException(
                nameof(MaxRetainedFrameBytes),
                "Retained frame budget must allow at least " +
                "one maximum-sized captured frame.");
        }
        if (MaxPacketsPerPeerPerUpdate >
            MaxPacketsPerUpdate)
        {
            throw new ArgumentException(
                "Peer packet budget cannot exceed " +
                "the global packet budget.");
        }

        if (MaxBytesPerPeerPerUpdate >
            MaxBytesPerUpdate)
        {
            throw new ArgumentException(
                "Peer byte budget cannot exceed " +
                "the global byte budget.");
        }

        if (MaxBytesPerPeerPerUpdate <
            protocolLimits.MaxPacketBytes)
        {
            throw new ArgumentException(
                "Peer byte budget must allow at least " +
                "one maximum-sized packet.");
        }
        if (PublicationTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(PublicationTimeout));
        }
    }
}