namespace Engine.Networking.Replication;

internal enum ReplicationEnqueueResult : byte
{
    InvalidPacket = 0,

    Accepted = 1,

    PacketLimitExceeded = 2,

    ByteLimitExceeded = 3
}