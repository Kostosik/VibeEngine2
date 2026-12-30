namespace Engine.Networking.Replication;

/// <summary>
/// Point-in-time server replication metrics. Counters are cumulative for the
/// service lifetime; gauges describe the current replication state.
/// Rejected sends count attempts (including retries), not distinct packets.
/// RetainedFrameBytes measures unique encoded frames, not managed memory.
/// </summary>
public readonly record struct ServerReplicationMetrics(
    ulong RejectedSendCount,
    ulong InitialSyncTimeoutCount,
    ulong PublicationTimeoutCount,
    ulong InvalidSnapshotConfirmationCount,
    ulong RetainedFrameBudgetExceededCount,
    ulong WorldRestoredCount,
    ulong SendFailureCount,
    int ActivePublicationCount,
    int ActiveInitialSyncCount,
    long RetainedFrameBytes)
{
    /// <summary>
    /// Counts terminal transitions, once per replication peer lifecycle.
    /// </summary>
    public ulong GetFaultCount(ReplicationPeerFaultReason reason) =>
        reason switch
        {
            ReplicationPeerFaultReason.None => 0,
            ReplicationPeerFaultReason.InitialSyncTimeout => InitialSyncTimeoutCount,
            ReplicationPeerFaultReason.PublicationTimeout => PublicationTimeoutCount,
            ReplicationPeerFaultReason.InvalidSnapshotConfirmation => InvalidSnapshotConfirmationCount,
            ReplicationPeerFaultReason.RetainedFrameBudgetExceeded => RetainedFrameBudgetExceededCount,
            ReplicationPeerFaultReason.WorldRestored => WorldRestoredCount,
            ReplicationPeerFaultReason.SendFailure => SendFailureCount,
            _ => throw new ArgumentOutOfRangeException(nameof(reason))
        };
}
