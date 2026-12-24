using Engine.Core.Time;
using Engine.ECS;
using Engine.Networking.Connections;
using Engine.Serialization.Binary;

namespace Engine.Networking.Replication;

/// <summary>
/// Coordinates authoritative replication
/// on the owning application thread.
/// </summary>
public sealed class ServerReplicationService : IDisposable
{
    private readonly World _world;

    private readonly ServerReplicationOptions _options;

    private readonly ReplicationFrameCapture _capture;

    private readonly ReplicationOperationPlanner _planner =
        new();

    private readonly Dictionary<
        ConnectionId,
        ReplicationPeerState> _peers = new();

    private CapturedReplicationFrame? _activeFrame;

    private CapturedReplicationFrame? _latestFrame;

    private ulong _lastEpoch;

    private ulong _observedStateRestoreVersion;

    private Tick _lastCapturedTick;

    private bool _hasCapturedFrame;

    private bool _disposed;

    public ServerReplicationService(
        World world,
        NetworkEntityMap entityMap,
        ReplicationStateService stateService,
        SerializationContext context,
        ServerReplicationOptions? options = null,
        ReplicationProtocolLimits? protocolLimits = null)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(entityMap);
        ArgumentNullException.ThrowIfNull(stateService);

        _world = world;

        _options = options ??
            new ServerReplicationOptions();

        var limits = protocolLimits ??
            new ReplicationProtocolLimits();

        _options.Validate(limits);

        _capture = new ReplicationFrameCapture(
            world,
            entityMap,
            stateService,
            context,
            _options,
            limits);

        _observedStateRestoreVersion =
            world.StateRestoreVersion;
    }

    public int PeerCount => _peers.Count;

    public bool HasActivePublication =>
        _activeFrame is not null;

    public bool HasPendingFrame =>
        _latestFrame is not null;

    public Tick LastCapturedTick =>
        _lastCapturedTick;

    public bool TryAddPeer(
        ConnectionId connectionId,
        ulong bindingVersion)
    {
        EnsureAvailable();

        if (!connectionId.IsValid)
        {
            throw new ArgumentException(
                "Connection ID must be valid.",
                nameof(connectionId));
        }

        if (bindingVersion == 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(bindingVersion));
        }

        if (_peers.ContainsKey(connectionId) ||
            _peers.Count >= _options.MaxPeers)
        {
            return false;
        }

        var epoch = checked(_lastEpoch + 1);

        var peer = new ReplicationPeerState(
            connectionId,
            bindingVersion,
            epoch);

        _peers.Add(connectionId, peer);

        _lastEpoch = epoch;

        return true;
    }

    public bool RemovePeer(
        ConnectionId connectionId)
    {
        EnsureAvailable();

        if (!_peers.Remove(
                connectionId,
                out var peer))
        {
            return false;
        }

        peer.Publication.Clear();

        CompletePublicationIfFinished();

        return true;
    }

    public bool TryGetPeerState(
        ConnectionId connectionId,
        out ServerReplicationPeerState state)
    {
        EnsureAvailable();

        if (!_peers.TryGetValue(
                connectionId,
                out var peer))
        {
            state = default;

            return false;
        }

        state = peer.State;

        return true;
    }

    /// <summary>
    /// Captures World after a completed simulation tick.
    /// Replaces any frame waiting for publication.
    /// </summary>
    public void CaptureCompletedState(
        Tick serverTick)
    {
        EnsureAvailable();

        if (_hasCapturedFrame &&
            serverTick.Value <= _lastCapturedTick.Value)
        {
            throw new InvalidOperationException(
                "Replication capture tick must increase.");
        }

        var frame = _capture.Capture(serverTick);

        _latestFrame = frame;

        _lastCapturedTick = serverTick;

        _hasCapturedFrame = true;
    }

    private bool TryBeginPublication()
    {
        if (_activeFrame is not null ||
            _latestFrame is null)
        {
            return false;
        }

        var hasReadyPeers = false;

        foreach (var peer in _peers.Values)
        {
            if (peer.State ==
                ServerReplicationPeerState.Ready)
            {
                hasReadyPeers = true;

                break;
            }
        }

        if (!hasReadyPeers)
        {
            return false;
        }

        var frame = _latestFrame;

        try
        {
            foreach (var peer in _peers.Values)
            {
                if (peer.State !=
                    ServerReplicationPeerState.Ready)
                {
                    continue;
                }

                peer.Publication.Begin(
                    frame,
                    peer,
                    _planner);
            }
        }
        catch
        {
            foreach (var peer in _peers.Values)
            {
                peer.Publication.Clear();
            }

            throw;
        }

        _activeFrame = frame;

        _latestFrame = null;

        return true;
    }

    private void CompletePublicationIfFinished()
    {
        if (_activeFrame is null)
        {
            return;
        }

        foreach (var peer in _peers.Values)
        {
            if (peer.Publication.IsActive &&
                !peer.Publication.IsCompleted)
            {
                return;
            }
        }

        foreach (var peer in _peers.Values)
        {
            peer.Publication.Clear();
        }

        _activeFrame = null;
    }

    private void EnsureAvailable()
    {
        ObjectDisposedException.ThrowIf(
            _disposed,
            this);

        if (_world.StateRestoreVersion !=
            _observedStateRestoreVersion)
        {
            throw new InvalidOperationException(
                "World was restored during " +
                "server replication.");
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        foreach (var peer in _peers.Values)
        {
            peer.Publication.Clear();
        }

        _peers.Clear();

        _activeFrame = null;

        _latestFrame = null;

        _disposed = true;
    }
}