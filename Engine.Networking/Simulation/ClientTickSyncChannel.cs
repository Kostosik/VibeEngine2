using Engine.Core.Time;
using Engine.Networking.Connections;
using Engine.Networking.Packets;
using Engine.Networking.Protocol;
using Engine.Networking.Sessions;

namespace Engine.Networking.Simulation;

/// <summary>
/// Receives simulation timing from the selected authority.
/// All operations must run on the owning application thread.
/// Does not own the network session or clock.
/// </summary>
public sealed class ClientTickSyncChannel : IDisposable
{
    private readonly NetworkSession _session;

    private readonly IClock _clock;

    private ConnectionId _authorityConnection;

    private ReceivedSimulationTickSample? _latestSample;

    private bool _disposed;

    public ClientTickSyncChannel(
        NetworkSession session,
        IClock clock)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(clock);

        if (session.Protocol?.Role !=
            NetworkProtocolRole.Client)
        {
            throw new ArgumentException(
                "Client protocol role is required.",
                nameof(session));
        }

        _session = session;
        _clock = clock;

        _session.PacketReceived += OnPacketReceived;

        _session.ConnectionDisconnected +=
            OnConnectionDisconnected;
    }

    public ConnectionId AuthorityConnection =>
        _authorityConnection;

    public ReceivedSimulationTickSample? LatestSample =>
        _latestSample;

    public bool TryBindAuthority(
        ConnectionId connectionId)
    {
        ThrowIfDisposed();

        if (_authorityConnection.IsValid ||
            !IsAdmitted(connectionId))
        {
            return false;
        }

        _latestSample = null;

        _authorityConnection = connectionId;

        return true;
    }

    public void Update()
    {
        ThrowIfDisposed();

        if (_authorityConnection.IsValid &&
            !IsAdmitted(_authorityConnection))
        {
            ResetCore();
        }
    }

    public void Reset()
    {
        ThrowIfDisposed();

        ResetCore();
    }

    private void ResetCore()
    {
        _authorityConnection = default;

        _latestSample = null;
    }

    private bool IsAdmitted(
        ConnectionId connectionId)
    {
        return connectionId.IsValid &&
            _session.IsStarted &&
            _session.TryGetConnection(
                connectionId,
                out var connection) &&
            connection is not null &&
            _session.Protocol is { } protocol &&
            protocol.TryGetPeer(
                connectionId,
                out var peer) &&
            peer is not null &&
            peer.State == NetworkPeerState.Admitted &&
            peer.ClientId.IsValid;
    }

    private void OnPacketReceived(
        ConnectionId connectionId,
        NetworkPacket packet)
    {
        if (_disposed ||
            !_authorityConnection.IsValid ||
            connectionId != _authorityConnection ||
            packet.Id !=
                SimulationTickProtocol.SamplePacketId ||
            !IsAdmitted(connectionId))
        {
            return;
        }

        if (packet.Channel != NetworkChannel.Reliable &&
            packet.Channel != NetworkChannel.Unreliable)
        {
            return;
        }

        if (!SimulationTickProtocol.TryDeserialize(
                packet.Payload.Span,
                out var sample))
        {
            return;
        }

        if (_latestSample is { } previous &&
            sample.Sequence <= previous.Sample.Sequence)
        {
            return;
        }

        _latestSample =
            new ReceivedSimulationTickSample(
                sample,
                _clock.Elapsed);
    }

    private void OnConnectionDisconnected(
        NetworkConnection connection)
    {
        if (_disposed ||
            connection.Id != _authorityConnection)
        {
            return;
        }

        ResetCore();
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(
            _disposed,
            this);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        _session.PacketReceived -= OnPacketReceived;

        _session.ConnectionDisconnected -=
            OnConnectionDisconnected;

        ResetCore();
    }
}