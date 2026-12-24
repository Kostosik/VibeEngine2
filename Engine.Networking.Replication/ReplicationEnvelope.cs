using Engine.Core.Time;

namespace Engine.Networking.Replication;

public readonly record struct ReplicationEnvelope(
    ulong Epoch,
    ulong Sequence,
    Tick ServerTick,
    ReplicationStreamOperation Operation,
    ReplicatedEntityState? State = null,
    int SnapshotEntityCount = 0)
{
    public const byte ProtocolVersion = 1;

    public bool HasEntityState =>
        Operation is
            ReplicationStreamOperation.Spawn or
            ReplicationStreamOperation.Update or
            ReplicationStreamOperation.Despawn;
}