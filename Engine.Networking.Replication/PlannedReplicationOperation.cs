namespace Engine.Networking.Replication;

internal readonly record struct PlannedReplicationOperation(
    ReplicationStreamOperation Operation,
    ReplicatedEntityState State);