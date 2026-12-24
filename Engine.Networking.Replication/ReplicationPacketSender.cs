using Engine.Networking.Connections;

namespace Engine.Networking.Replication;

/// <summary>
/// Sends a reliable replication packet to a peer.
/// Returns true when the packet has been accepted
/// by the transport.
/// </summary>
public delegate bool ReplicationPacketSender(
    ConnectionId connectionId,
    ReadOnlyMemory<byte> payload);