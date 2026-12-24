using Engine.Core.Replays;
using Engine.Networking.Connections;
using Engine.Networking.Packets;
using Engine.Networking.Sessions;

namespace Engine.Networking.Simulation;

public sealed class NetworkCommandSender
{
    public static PacketId EnvelopePacketId { get; } = new(4);

    private readonly NetworkSession _session;
    private readonly ReplayCommandRegistry _registry;
    private readonly NetworkCommandLimits _limits;

    public NetworkCommandSender(
        NetworkSession session,
        ReplayCommandRegistry registry,
        NetworkCommandLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(registry);

        _session = session;
        _registry = registry;
        _limits = limits ?? new NetworkCommandLimits();

        _limits.Validate();
    }

    public bool Send(
        ConnectionId connection,
        NetworkCommandEnvelope envelope)
    {
        var payload =
            NetworkCommandEnvelopeSerializer.Serialize(
                envelope,
                _registry,
                _limits);

        return _session.Send(
            connection,
            new NetworkPacket(
                EnvelopePacketId,
                NetworkChannel.Reliable,
                payload));
    }
}