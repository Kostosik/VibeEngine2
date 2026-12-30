using Engine.Networking.Connections;

namespace Engine.Networking.Replication;

/// <summary>
/// Describes a terminal server replication fault for a connection.
/// The reason is captured before its replication state is removed.
/// </summary>
public readonly record struct ReplicationPeerFault(
    ConnectionId ConnectionId,
    ReplicationPeerFaultReason Reason);
