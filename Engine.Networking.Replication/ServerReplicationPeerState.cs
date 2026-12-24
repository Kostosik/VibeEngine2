namespace Engine.Networking.Replication;

public enum ServerReplicationPeerState : byte
{
    AwaitingSnapshot = 0,

    SendingSnapshot = 1,

    AwaitingConfirmation = 2,

    Ready = 3,

    Faulted = 4
}