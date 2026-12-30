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
    private bool _prioritizeInitialSync = true;

    private int _nextSnapshotPeerIndex;
    private readonly ReplicationEnvelopeSerializer
    _serializer;
    private readonly HashSet<CapturedReplicationFrame>
    _retainedFrames = new();
    private readonly TimeProvider _timeProvider;

    private readonly List<ReplicationPeerState>
        _sendPeers = new();

    private int _nextPeerIndex;

    private bool _updating;

    private readonly World _world;

    private readonly ServerReplicationOptions _options;

    private readonly ReplicationFrameCapture _capture;

    private readonly ReplicationOperationPlanner _planner =
        new();

    private readonly Dictionary<
        ConnectionId,
        ReplicationPeerState> _peers = new();

    private readonly Dictionary<ReplicationPeerFaultReason, ulong>
        _faultCounts = new(6);

    private ulong _rejectedSendCount;

    private CapturedReplicationFrame? _latestFrame;

    private ulong _lastEpoch;

    private ulong _observedStateRestoreVersion;

    private Tick _lastCapturedTick;

    private bool _hasCapturedFrame;

    private bool _disposed;

    public bool IsWorldStateCurrent =>
    _observedStateRestoreVersion ==
    _world.StateRestoreVersion;
    public int InitialSyncPeerCount
    {
        get
        {
            var count = 0;

            foreach (var peer in _peers.Values)
            {
                if (peer.State is
                    ServerReplicationPeerState.SendingSnapshot or
                    ServerReplicationPeerState.AwaitingConfirmation ||
                    peer.Snapshot.IsActive)
                {
                    count++;
                }
            }

            return count;
        }
    }

    public ServerReplicationService(
        World world,
        NetworkEntityMap entityMap,
        ReplicationStateService stateService,
        SerializationContext context,
        ServerReplicationOptions? options = null,
        ReplicationProtocolLimits? protocolLimits = null,
        TimeProvider? timeProvider = null)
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
        _serializer =
    new ReplicationEnvelopeSerializer(limits);

        _timeProvider =
            timeProvider ?? TimeProvider.System;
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

    /// <summary>
    /// Combined encoded size of distinct retained frames.
    /// Does not represent actual managed memory usage.
    /// </summary>
    public long RetainedFrameBytes
    {
        get
        {
            EnsureAvailable();

            return IsWorldStateCurrent
                ? CalculateRetainedFrameBytes()
                : 0;
        }
    }

    /// <summary>
    /// Reads cumulative counters and current gauges on the owning thread.
    /// Gauges are zero while the authoritative World state is invalidated.
    /// No diagnostic collection is performed for successfully sent packets.
    /// </summary>
    public ServerReplicationMetrics GetMetrics()
    {
        EnsureAvailable();

        var activePublications = 0;
        var activeInitialSyncs = 0;
        long retainedFrameBytes = 0;

        if (IsWorldStateCurrent)
        {
            foreach (var peer in _peers.Values)
            {
                if (peer.Publication.IsActive &&
                    !peer.Publication.IsCompleted)
                {
                    activePublications++;
                }
            }

            activeInitialSyncs = InitialSyncPeerCount;
            retainedFrameBytes = CalculateRetainedFrameBytes();
        }

        return new ServerReplicationMetrics(
            _rejectedSendCount,
            _faultCounts.GetValueOrDefault(
                ReplicationPeerFaultReason.InitialSyncTimeout),
            _faultCounts.GetValueOrDefault(
                ReplicationPeerFaultReason.PublicationTimeout),
            _faultCounts.GetValueOrDefault(
                ReplicationPeerFaultReason.InvalidSnapshotConfirmation),
            _faultCounts.GetValueOrDefault(
                ReplicationPeerFaultReason.RetainedFrameBudgetExceeded),
            _faultCounts.GetValueOrDefault(
                ReplicationPeerFaultReason.WorldRestored),
            _faultCounts.GetValueOrDefault(
                ReplicationPeerFaultReason.SendFailure),
            activePublications,
            activeInitialSyncs,
            retainedFrameBytes);
    }

    public bool HasActivePublication
    {
        get
        {
            if (!IsWorldStateCurrent)
            {
                return false;
            }

            foreach (var peer in _peers.Values)
            {
                if (peer.Publication.IsActive &&
                    !peer.Publication.IsCompleted)
                {
                    return true;
                }
            }

            return false;
        }
    }

    public bool HasActiveInitialSnapshot
    {
        get
        {
            if (!IsWorldStateCurrent)
            {
                return false;
            }

            foreach (var peer in _peers.Values)
            {
                if (peer.Snapshot.IsActive)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>
    /// Indicates whether the latest captured frame
    /// is awaiting live publication for at least one peer.
    /// Returns false when no peer requires publication.
    /// </summary>
    public bool HasPendingFrame
    {
        get
        {
            if (!IsWorldStateCurrent ||
                _latestFrame is not { } frame)
            {
                return false;
            }

            foreach (var peer in _peers.Values)
            {
                if (peer.NeedsPublication(frame.ServerTick))
                {
                    return true;
                }

                if (peer.Publication.Frame is { } activeFrame &&
                    frame.ServerTick.Value >
                        activeFrame.ServerTick.Value)
                {
                    return true;
                }
            }

            return false;
        }
    }

    public Tick LastCapturedTick =>
        _lastCapturedTick;

    public bool TryAddPeer(
        ConnectionId connectionId,
        ulong bindingVersion)
    {
        EnsureWorldStateCurrent();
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
            epoch)
        {
            InitialSyncStartedAt =
                _timeProvider.GetTimestamp()
        };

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
        peer.Snapshot.Clear();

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

    public bool TryGetPeerFaultReason(
    ConnectionId connectionId,
    out ReplicationPeerFaultReason reason)
    {
        EnsureAvailable();

        if (_peers.TryGetValue(
                connectionId,
                out var peer) &&
            peer.State == ServerReplicationPeerState.Faulted)
        {
            reason = peer.FaultReason;

            return true;
        }

        reason = ReplicationPeerFaultReason.None;

        return false;
    }

    public bool IsPeerBindingCurrent(
    ConnectionId connectionId,
    ulong bindingVersion)
    {
        EnsureAvailable();

        return IsWorldStateCurrent &&
            bindingVersion != 0 &&
            _peers.TryGetValue(
                connectionId,
                out var peer) &&
            peer.BindingVersion == bindingVersion &&
            peer.State !=
                ServerReplicationPeerState.Faulted;
    }

    public bool TryGetPeerBindingVersion(
    ConnectionId connectionId,
    out ulong bindingVersion)
    {
        ObjectDisposedException.ThrowIf(
            _disposed,
            this);

        if (IsWorldStateCurrent &&
            _peers.TryGetValue(
                connectionId,
                out var peer) &&
            peer.State !=
                ServerReplicationPeerState.Faulted)
        {
            bindingVersion = peer.BindingVersion;

            return true;
        }

        bindingVersion = 0;

        return false;
    }
    /// <summary>
    /// Processes a snapshot confirmation from the
    /// currently admitted peer binding.
    /// Must be called on the owning application thread.
    /// </summary>
    public bool TryAcceptSnapshotConfirmation(
        ConnectionId connectionId,
        ulong bindingVersion,
        ReadOnlySpan<byte> payload)
    {
        EnsureWorldStateCurrent();
        EnsureAvailable();

        if (!_peers.TryGetValue(
                connectionId,
                out var peer))
        {
            return false;
        }

        if (bindingVersion == 0 ||
            peer.BindingVersion != bindingVersion)
        {
            return false;
        }

        if (peer.State !=
            ServerReplicationPeerState.AwaitingConfirmation)
        {
            return false;
        }

        var elapsed =
            _timeProvider.GetElapsedTime(
                peer.InitialSyncStartedAt);

        if (elapsed >= _options.InitialSyncTimeout)
        {
            MarkPeerFaulted(
                peer,
                ReplicationPeerFaultReason.InitialSyncTimeout);

            return false;
        }

        ReplicationEnvelope envelope;

        try
        {
            envelope =
                _serializer.Deserialize(payload);
        }
        catch (InvalidDataException)
        {
            MarkPeerFaulted(
                peer,
                ReplicationPeerFaultReason.InvalidSnapshotConfirmation);

            return false;
        }

        if (!peer.TryConfirmSnapshot(envelope))
        {
            MarkPeerFaulted(
                peer,
                ReplicationPeerFaultReason.InvalidSnapshotConfirmation);

            return false;
        }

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

        EnsureWorldStateCurrent();

        if (_hasCapturedFrame &&
            serverTick.Value <= _lastCapturedTick.Value)
        {
            throw new InvalidOperationException(
                "Replication capture tick must increase.");
        }

        _updating = true;

        try
        {
            var frame = _capture.Capture(serverTick);

            EnsureWorldStateCurrent();

            _latestFrame = frame;

            _lastCapturedTick = serverTick;

            _hasCapturedFrame = true;
            EnforceRetainedFrameBudget();
        }
        finally
        {
            _updating = false;
        }
    }

    private void BeginPeerPublications()
    {
        if (_latestFrame is not { } frame)
        {
            return;
        }

        var now = _timeProvider.GetTimestamp();

        foreach (var peer in _peers.Values)
        {
            if (!peer.NeedsPublication(frame.ServerTick))
            {
                continue;
            }

            peer.Publication.Begin(
                frame,
                peer,
                _planner,
                now);

            peer.MarkPublicationScheduled(
                frame.ServerTick);
        }
    }

    /// <summary>
    /// Continues live replication within the configured
    /// per-peer and global send budgets.
    /// </summary>
    public int Update(ReplicationPacketSender sender)
    {
        EnsureWorldStateCurrent();
        EnsureAvailable();

        ArgumentNullException.ThrowIfNull(sender);

        _updating = true;

        try
        {
            ExpireInitialSyncs();

            ExpirePublication();

            CompletePublicationIfFinished();

            TryBeginInitialSync();

            BeginPeerPublications();

            var globalBudget =
                new ReplicationSendBudget(
                    _options.MaxPacketsPerUpdate,
                    _options.MaxBytesPerUpdate);

            var sentPackets = 0;

            if (_prioritizeInitialSync)
            {
                sentPackets += SendInitialSnapshots(
                    sender,
                    ref globalBudget);

                sentPackets += SendLivePublications(
                    sender,
                    ref globalBudget);
            }
            else
            {
                sentPackets += SendLivePublications(
                    sender,
                    ref globalBudget);

                sentPackets += SendInitialSnapshots(
                    sender,
                    ref globalBudget);
            }

            _prioritizeInitialSync =
                !_prioritizeInitialSync;

            return sentPackets;
        }
        finally
        {
            _sendPeers.Clear();

            _updating = false;
        }
    }

    private void CollectSendPeers()
    {
        _sendPeers.Clear();

        foreach (var peer in _peers.Values)
        {
            if (peer.State !=
                ServerReplicationPeerState.Ready)
            {
                continue;
            }

            if (!peer.Publication.IsActive ||
                peer.Publication.IsCompleted)
            {
                continue;
            }

            _sendPeers.Add(peer);
        }
    }

    private int SendPeerOperations(
    ReplicationPeerState peer,
    ReplicationPacketSender sender,
    ref ReplicationSendBudget globalBudget)
    {
        var peerBudget =
            new ReplicationSendBudget(
                _options.MaxPacketsPerPeerPerUpdate,
                _options.MaxBytesPerPeerPerUpdate);

        var sentPackets = 0;
        var frame = peer.Publication.Frame
            ?? throw new InvalidOperationException(
                "Active publication has no captured frame.");

        var cache = _peers.Count > 1
            ? frame.GetEncodedStateCache()
            : null;
        while (peerBudget.RemainingPackets > 0 &&
               globalBudget.RemainingPackets > 0 &&
               peer.Publication.TryPeek(
                   out var operation))
        {
            var envelope = new ReplicationEnvelope(
                peer.Epoch,
                peer.GetNextSequence(),
                frame.ServerTick,
                operation.Operation,
                operation.State);

            if (!TrySendEnvelope(
                    peer,
                    envelope,
                    sender,
                    cache,
                    ref peerBudget,
                    ref globalBudget))
            {
                break;
            }

            peer.Publication.Advance();

            sentPackets++;
        }

        return sentPackets;
    }

    private int SendPeerSnapshot(
    ReplicationPeerState peer,
    ReplicationPacketSender sender,
    ref ReplicationSendBudget globalBudget)
    {
        var peerBudget =
            new ReplicationSendBudget(
                _options.MaxPacketsPerPeerPerUpdate,
                _options.MaxBytesPerPeerPerUpdate);

        var sentPackets = 0;
        var snapshot = peer.Snapshot.Snapshot
            ?? throw new InvalidOperationException(
                "Active peer has no initial snapshot.");

        var cache = _peers.Count > 1
            ? snapshot.GetEncodedStateCache()
            : null;
        while (peerBudget.RemainingPackets > 0 &&
               globalBudget.RemainingPackets > 0 &&
               peer.Snapshot.TryPeek(
                   peer,
                   out var envelope))
        {
            if (!TrySendEnvelope(
                    peer,
                    envelope,
                    sender,
                    cache,
                    ref peerBudget,
                    ref globalBudget))
            {
                break;
            }

            peer.Snapshot.Advance();

            sentPackets++;

            if (peer.Snapshot.IsCompleted)
            {
                peer.Snapshot.Clear();

                break;
            }
        }

        return sentPackets;
    }

    private void ExpireInitialSyncs()
    {
        foreach (var peer in _peers.Values)
        {
            if (peer.State is
                ServerReplicationPeerState.Ready or
                ServerReplicationPeerState.Faulted)
            {
                continue;
            }

            var elapsed =
                _timeProvider.GetElapsedTime(
                    peer.InitialSyncStartedAt);

            if (elapsed >= _options.InitialSyncTimeout)
            {
                MarkPeerFaulted(
                    peer,
                    ReplicationPeerFaultReason.InitialSyncTimeout);
            }
        }
    }

    private int SendInitialSnapshots(
    ReplicationPacketSender sender,
    ref ReplicationSendBudget globalBudget)
    {
        _sendPeers.Clear();

        foreach (var peer in _peers.Values)
        {
            if (peer.Snapshot.IsActive)
            {
                _sendPeers.Add(peer);
            }
        }

        if (_sendPeers.Count == 0)
        {
            return 0;
        }

        var sentPackets = 0;

        var startIndex =
            _nextSnapshotPeerIndex % _sendPeers.Count;

        for (var i = 0; i < _sendPeers.Count; i++)
        {
            var index =
                (startIndex + i) % _sendPeers.Count;

            var peer = _sendPeers[index];

            sentPackets += SendPeerSnapshot(
                peer,
                sender,
                ref globalBudget);

            _nextSnapshotPeerIndex =
                (index + 1) % _sendPeers.Count;

            if (globalBudget.RemainingPackets == 0 ||
                globalBudget.RemainingBytes <
                    ReplicationEnvelopeSerializer.HeaderSize)
            {
                break;
            }
        }

        if (_nextSnapshotPeerIndex == startIndex)
        {
            _nextSnapshotPeerIndex =
                (startIndex + 1) % _sendPeers.Count;
        }

        _sendPeers.Clear();

        return sentPackets;
    }

    private int SendLivePublications(
    ReplicationPacketSender sender,
    ref ReplicationSendBudget globalBudget)
    {
        CollectSendPeers();

        if (_sendPeers.Count == 0)
        {
            CompletePublicationIfFinished();

            return 0;
        }

        var sentPackets = 0;

        var startIndex =
            _nextPeerIndex % _sendPeers.Count;

        for (var i = 0; i < _sendPeers.Count; i++)
        {
            var index =
                (startIndex + i) % _sendPeers.Count;

            var peer = _sendPeers[index];

            sentPackets += SendPeerOperations(
                peer,
                sender,
                ref globalBudget);

            _nextPeerIndex =
                (index + 1) % _sendPeers.Count;

            if (globalBudget.RemainingPackets == 0 ||
                globalBudget.RemainingBytes <
                    ReplicationEnvelopeSerializer.HeaderSize)
            {
                break;
            }
        }

        if (_nextPeerIndex == startIndex)
        {
            _nextPeerIndex =
                (startIndex + 1) % _sendPeers.Count;
        }

        _sendPeers.Clear();

        CompletePublicationIfFinished();

        return sentPackets;
    }

    private void ExpirePublication()
    {
        foreach (var peer in _peers.Values)
        {
            var publication = peer.Publication;

            if (!publication.IsActive ||
                publication.IsCompleted)
            {
                continue;
            }

            var elapsed = _timeProvider.GetElapsedTime(
                publication.StartedAt);

            if (elapsed >= _options.PublicationTimeout)
            {
                MarkPeerFaulted(
                    peer,
                    ReplicationPeerFaultReason.PublicationTimeout);
            }
        }
    }

    private bool TrySendEnvelope(
    ReplicationPeerState peer,
    ReplicationEnvelope envelope,
    ReplicationPacketSender sender,
    ReplicationEncodedStateCache? cache,
    ref ReplicationSendBudget peerBudget,
    ref ReplicationSendBudget globalBudget)
    {
        EnsureWorldStateCurrent();

        peer.ValidateOutgoing(envelope);

        var state = envelope.State;

        var useCache =
            cache is not null &&
            state is not null &&
            envelope.Operation is
                ReplicationStreamOperation.Spawn or
                ReplicationStreamOperation.Update;

        byte[]? encodedState = null;

        int size;

        if (useCache &&
            cache!.TryGet(
                state!,
                out encodedState))
        {
            size =
                ReplicationEnvelopeSerializer.HeaderSize +
                encodedState!.Length;
        }
        else
        {
            size = _serializer.GetEncodedSize(envelope);
        }

        if (!peerBudget.CanSend(size) ||
            !globalBudget.CanSend(size))
        {
            return false;
        }

        byte[] payload;

        if (useCache)
        {
            encodedState ??=
                cache!.Encode(
                    state!,
                    size,
                    _serializer);

            payload =
                _serializer.SerializeEncodedEntityState(
                    envelope,
                    encodedState);
        }
        else
        {
            payload =
                _serializer.SerializeValidated(
                    envelope,
                    size);
        }

        peerBudget.Consume(size);

        globalBudget.Consume(size);

        bool accepted;

        try
        {
            accepted = sender(peer.ConnectionId, payload);
        }
        catch
        {
            MarkPeerFaulted(
                peer,
                ReplicationPeerFaultReason.SendFailure);

            throw;
        }

        // Count rejected attempts, not distinct packets.
        if (!accepted && _rejectedSendCount != ulong.MaxValue)
        {
            _rejectedSendCount++;
        }

        // A sender may have restored the World before returning.
        // In that case the stream is invalid regardless of acceptance.
        // Preserve the actual fault reason before the outer restore reset.
        if (!IsWorldStateCurrent)
        {
            MarkPeerFaulted(
                peer,
                ReplicationPeerFaultReason.WorldRestored);

            EnsureWorldStateCurrent();
        }

        if (!accepted)
        {
            // Ordinary backpressure leaves the replication stream unchanged.
            return false;
        }

        try
        {
            peer.CommitValidatedSent(envelope);

            return true;
        }
        catch
        {
            MarkPeerFaulted(
                peer,
                ReplicationPeerFaultReason.SendFailure);

            throw;
        }
    }

    private void MarkPeerFaulted(
        ReplicationPeerState peer,
        ReplicationPeerFaultReason reason)
    {
        if (peer.State == ServerReplicationPeerState.Faulted)
        {
            return;
        }

        peer.MarkFaulted(reason);

        var count = _faultCounts.GetValueOrDefault(reason);

        if (count != ulong.MaxValue)
        {
            _faultCounts[reason] = count + 1;
        }
    }

    private long CalculateRetainedFrameBytes()
    {
        _retainedFrames.Clear();

        long total = 0;

        try
        {
            void Include(CapturedReplicationFrame? frame)
            {
                if (frame is not null &&
                    _retainedFrames.Add(frame))
                {
                    total += frame.EncodedBytes;
                }
            }

            Include(_latestFrame);

            foreach (var peer in _peers.Values)
            {
                Include(peer.Publication.Frame);

                Include(peer.Snapshot.Snapshot?.Frame);
            }

            return total;
        }
        finally
        {
            _retainedFrames.Clear();
        }
    }

    private CapturedReplicationFrame? FindOldestRetainedFrame()
    {
        CapturedReplicationFrame? oldest = null;

        void Consider(CapturedReplicationFrame? frame)
        {
            if (frame is null ||
                ReferenceEquals(frame, _latestFrame))
            {
                return;
            }

            if (oldest is null ||
                frame.ServerTick.Value < oldest.ServerTick.Value)
            {
                oldest = frame;
            }
        }

        foreach (var peer in _peers.Values)
        {
            Consider(peer.Publication.Frame);

            Consider(peer.Snapshot.Snapshot?.Frame);
        }

        return oldest;
    }

    private void ReleaseRetainedFrame(
        CapturedReplicationFrame frame)
    {
        foreach (var peer in _peers.Values)
        {
            if (ReferenceEquals(
                    peer.Publication.Frame,
                    frame) ||
                ReferenceEquals(
                    peer.Snapshot.Snapshot?.Frame,
                    frame))
            {
                MarkPeerFaulted(
                    peer,
                    ReplicationPeerFaultReason.RetainedFrameBudgetExceeded);
            }
        }
    }

    private void EnforceRetainedFrameBudget()
    {
        while (CalculateRetainedFrameBytes() >
               _options.MaxRetainedFrameBytes)
        {
            var oldest = FindOldestRetainedFrame();

            if (oldest is null)
            {
                throw new InvalidOperationException(
                    "Retained frame budget cannot be satisfied.");
            }

            ReleaseRetainedFrame(oldest);
        }
    }

    private void CompletePublicationIfFinished()
    {
        foreach (var peer in _peers.Values)
        {
            if (peer.Publication.IsCompleted)
            {
                peer.Publication.Clear();
            }
        }
    }

    private void TryBeginInitialSync()
    {
        if (_latestFrame is not { } frame)
        {
            return;
        }

        var availableSlots =
            _options.MaxConcurrentInitialSyncs -
            InitialSyncPeerCount;

        if (availableSlots <= 0)
        {
            return;
        }

        ReplicationSnapshot? snapshot = null;

        // Reuse a snapshot of the same captured frame.
        foreach (var peer in _peers.Values)
        {
            if (peer.Snapshot.Snapshot is { } existing &&
                ReferenceEquals(existing.Frame, frame))
            {
                snapshot = existing;

                break;
            }
        }

        foreach (var peer in _peers.Values)
        {
            if (peer.State !=
                    ServerReplicationPeerState.AwaitingSnapshot ||
                peer.Snapshot.IsActive)
            {
                continue;
            }

            snapshot ??= new ReplicationSnapshot(frame);

            peer.Snapshot.Begin(snapshot);

            availableSlots--;

            if (availableSlots == 0)
            {
                break;
            }
        }
    }

    private void EnsureAvailable()
    {
        ObjectDisposedException.ThrowIf(
            _disposed,
            this);

        if (_updating)
        {
            throw new InvalidOperationException(
                "Server replication operations " +
                "cannot be reentrant.");
        }
    }
    private void EnsureWorldStateCurrent()
    {
        if (!IsWorldStateCurrent)
        {
            throw new InvalidOperationException(
                "World was restored during " +
                "server replication.");
        }
    }

    /// <summary>
    /// Invalidates replication streams and captured state
    /// after restoring the authoritative World.
    /// Existing peers must be removed before starting
    /// new replication streams.
    /// </summary>
    public bool ResetAfterWorldRestore()
    {
        EnsureAvailable();

        if (IsWorldStateCurrent)
        {
            return false;
        }

        foreach (var peer in _peers.Values)
        {
            MarkPeerFaulted(
                peer,
                ReplicationPeerFaultReason.WorldRestored);
        }


        _latestFrame = null;

        _lastCapturedTick = default;

        _hasCapturedFrame = false;

        _nextPeerIndex = 0;

        _nextSnapshotPeerIndex = 0;

        _prioritizeInitialSync = true;

        _sendPeers.Clear();
        _observedStateRestoreVersion =
            _world.StateRestoreVersion;

        return true;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        if (_updating)
        {
            throw new InvalidOperationException(
                "Cannot dispose replication " +
                "during an active operation.");
        }
        foreach (var peer in _peers.Values)
        {
            peer.Publication.Clear();

            peer.Snapshot.Clear();
        }

        _peers.Clear();
        _latestFrame = null;
        _disposed = true;
    }
}