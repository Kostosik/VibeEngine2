namespace Engine.Networking.Replication;

public enum ReplicationPeerFaultReason
{
    None = 0,

    InitialSyncTimeout,

    PublicationTimeout,

    InvalidSnapshotConfirmation,

    RetainedFrameBudgetExceeded,

    WorldRestored,

    SendFailure
}