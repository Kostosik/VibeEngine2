namespace Engine.Networking.Replication;

public enum ReplicationStreamOperation : byte
{
    Spawn = 1,
    Update = 2,
    Despawn = 3,

    SnapshotBegin = 4,
    SnapshotEnd = 5,
    SnapshotApplied = 6
}