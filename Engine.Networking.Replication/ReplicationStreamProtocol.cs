using Engine.Networking.Packets;

namespace Engine.Networking.Replication;

public static class ReplicationStreamProtocol
{
    public static readonly PacketId EnvelopePacketId =
        new(5);
}