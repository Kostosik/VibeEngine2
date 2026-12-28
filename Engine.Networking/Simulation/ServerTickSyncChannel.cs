using Engine.Core.Time;
using Engine.Networking.Packets;
using Engine.Networking.Protocol;
using Engine.Networking.Sessions;
using Engine.Networking.Transport;

namespace Engine.Networking.Simulation;

/// <summary>
/// Periodically publishes authoritative simulation timing.
/// All operations must run on the owning application thread.
/// Does not own the network session.
/// </summary>
public sealed class ServerTickSyncChannel
{
    private readonly NetworkSession _session;

    private readonly NetworkChannel _channel;

    private readonly TimeSpan _publishInterval;

    private readonly IClock _clock;

    private TimeSpan _lastPublicationAt;

    private ulong _sequence;

    private bool _hasPublished;

    public ServerTickSyncChannel(
        NetworkSession session,
        ServerTickSyncOptions? options = null,
        IClock? clock = null)
    {
        ArgumentNullException.ThrowIfNull(session);

        if (session.Protocol?.Role !=
            NetworkProtocolRole.Server)
        {
            throw new ArgumentException(
                "Server protocol role is required.",
                nameof(session));
        }

        options ??= new ServerTickSyncOptions();

        options.Validate();

        _session = session;

        _publishInterval = options.PublishInterval;

        _clock = clock ?? new StopwatchClock();

        _channel =
            (session.TransportCapabilities &
             NetworkTransportCapabilities.Unreliable) != 0
                ? NetworkChannel.Unreliable
                : NetworkChannel.Reliable;
    }

    public NetworkChannel Channel => _channel;

    public void Update(
        Tick nextTick,
        int simulationRate,
        int maxFutureTicks)
    {
        if (!_session.IsStarted)
        {
            throw new InvalidOperationException(
                "Network session is not started.");
        }

        if (!_clock.IsRunning)
        {
            _clock.Start();
        }

        var now = _clock.Elapsed;

        if (_hasPublished &&
            now - _lastPublicationAt < _publishInterval)
        {
            return;
        }

        var protocol = _session.Protocol!;

        if (protocol.Peers.Count == 0)
        {
            return;
        }

        byte[]? payload = null;

        foreach (var peer in protocol.Peers)
        {
            if (peer.State != NetworkPeerState.Admitted)
            {
                continue;
            }

            if (payload is null)
            {
                var sequence = checked(_sequence + 1);

                var sample = new SimulationTickSample(
                    sequence,
                    nextTick,
                    simulationRate,
                    maxFutureTicks);

                payload =
                    SimulationTickProtocol.Serialize(sample);

                _sequence = sequence;

                _lastPublicationAt = now;

                _hasPublished = true;
            }

            _session.Send(
                peer.ConnectionId,
                new NetworkPacket(
                    SimulationTickProtocol.SamplePacketId,
                    _channel,
                    payload));
        }
    }

    public void Reset()
    {
        _clock.Restart();

        _lastPublicationAt = default;

        _hasPublished = false;
    }
}