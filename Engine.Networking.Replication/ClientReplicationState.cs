namespace Engine.Networking.Replication;

public enum ClientReplicationState : byte
{
    Disconnected = 0,

    AwaitingSnapshot = 1,

    ReceivingSnapshot = 2,

    Ready = 3,

    Faulted = 4
}