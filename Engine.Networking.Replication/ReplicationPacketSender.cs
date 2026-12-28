using Engine.Networking.Connections;

namespace Engine.Networking.Replication;

/// <summary>
/// Sends a reliable replication packet to a peer.
/// Returns true when the packet has been accepted
/// by the transport.
/// Returns false when the packet has not been accepted.
/// A rejected packet may be retried without advancing
/// the replication stream.
/// </summary>
public delegate bool ReplicationPacketSender(
    ConnectionId connectionId,
    ReadOnlyMemory<byte> payload);