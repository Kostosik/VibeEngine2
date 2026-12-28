using Engine.Core.Time;
using Engine.Networking.Connections;

namespace Engine.Networking.Replication;

/// <summary>
/// Tracks replication state for a single admitted peer.
/// Used on the owning application thread.
/// </summary>
internal sealed class ReplicationPeerState
{
    private readonly HashSet<NetworkEntityId>
        _knownEntities = new();
    private int _expectedSnapshotEntityCount;
    public long InitialSyncStartedAt { get; set; }
    public ReplicationPeerSnapshot Snapshot { get; } =
        new();

    public ReplicationPeerPublication Publication { get; } =
    new();
    public ReplicationPeerState(
        ConnectionId connectionId,
        ulong bindingVersion,
        ulong epoch)
    {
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

        if (epoch == 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(epoch));
        }

        ConnectionId = connectionId;

        BindingVersion = bindingVersion;

        Epoch = epoch;
    }

    public ConnectionId ConnectionId { get; }

    public ulong BindingVersion { get; }

    public ulong Epoch { get; }

    public ulong LastSequence { get; private set; }

    public Tick LastServerTick { get; private set; }
    public Tick? LastPublicationTick { get; private set; }
    public ServerReplicationPeerState State
    {
        get;
        private set;
    }
    public ReplicationPeerFaultReason FaultReason
    {
        get;
        private set;
    }
    public int KnownEntityCount =>
        _knownEntities.Count;

    public bool KnowsEntity(
        NetworkEntityId networkId)
    {
        return _knownEntities.Contains(networkId);
    }

    public bool NeedsPublication(Tick serverTick)
    {
        if (State != ServerReplicationPeerState.Ready ||
            Publication.IsActive)
        {
            return false;
        }

        if (serverTick.Value <= LastServerTick.Value)
        {
            return false;
        }

        return LastPublicationTick is not { } lastTick ||
            serverTick.Value > lastTick.Value;
    }

    public void MarkPublicationScheduled(Tick serverTick)
    {
        LastPublicationTick = serverTick;
    }

    public void CopyKnownEntitiesTo(
        List<NetworkEntityId> destination)
    {
        ArgumentNullException.ThrowIfNull(destination);

        destination.Clear();

        destination.EnsureCapacity(
            _knownEntities.Count);

        foreach (var networkId in _knownEntities)
        {
            destination.Add(networkId);
        }
    }

    public ulong GetNextSequence()
    {
        if (State ==
            ServerReplicationPeerState.Faulted)
        {
            throw new InvalidOperationException(
                "Replication peer is faulted.");
        }

        return checked(LastSequence + 1);
    }

    public void CommitSent(
        ReplicationEnvelope envelope)
    {
        ValidateOutgoing(envelope);

        CommitValidatedSent(envelope);
    }

    /// <summary>
    /// Commits a previously validated envelope after
    /// successful transport acceptance.
    /// </summary>
    internal void CommitValidatedSent(
        ReplicationEnvelope envelope)
    {
        switch (envelope.Operation)
        {
            case ReplicationStreamOperation.SnapshotBegin:

                _expectedSnapshotEntityCount =
                    envelope.SnapshotEntityCount;

                State =
                    ServerReplicationPeerState.SendingSnapshot;

                break;

            case ReplicationStreamOperation.Spawn:

                _knownEntities.Add(
                    RequireState(envelope).Id);

                break;

            case ReplicationStreamOperation.Update:

                break;

            case ReplicationStreamOperation.Despawn:

                _knownEntities.Remove(
                    RequireState(envelope).Id);

                break;

            case ReplicationStreamOperation.SnapshotEnd:

                State =
                    ServerReplicationPeerState
                        .AwaitingConfirmation;

                break;
        }

        LastSequence = envelope.Sequence;

        LastServerTick = envelope.ServerTick;
    }

    public bool TryConfirmSnapshot(
        ReplicationEnvelope envelope)
    {
        if (State !=
            ServerReplicationPeerState.AwaitingConfirmation)
        {
            return false;
        }

        if (envelope.Operation !=
                ReplicationStreamOperation.SnapshotApplied ||
            envelope.Epoch != Epoch ||
            envelope.Sequence != LastSequence ||
            envelope.ServerTick != LastServerTick ||
            envelope.State is not null ||
            envelope.SnapshotEntityCount != 0)
        {
            return false;
        }

        State = ServerReplicationPeerState.Ready;

        return true;
    }

    public void MarkFaulted(
        ReplicationPeerFaultReason reason)
    {
        if (reason == ReplicationPeerFaultReason.None)
        {
            throw new ArgumentOutOfRangeException(
                nameof(reason));
        }

        if (State == ServerReplicationPeerState.Faulted)
        {
            return;
        }

        Publication.Clear();

        Snapshot.Clear();

        FaultReason = reason;

        State = ServerReplicationPeerState.Faulted;
    }

    public void ValidateOutgoing(
        ReplicationEnvelope envelope)
    {
        if (envelope.Epoch != Epoch ||
            envelope.Sequence != GetNextSequence())
        {
            throw new InvalidOperationException(
                "Invalid outgoing replication sequence.");
        }

        if (envelope.ServerTick.Value <
            LastServerTick.Value)
        {
            throw new InvalidOperationException(
                "Outgoing replication tick moved backwards.");
        }

        switch (State)
        {
            case ServerReplicationPeerState.AwaitingSnapshot:

                ValidateSnapshotBegin(envelope);

                break;

            case ServerReplicationPeerState.SendingSnapshot:

                ValidateSnapshotOperation(envelope);

                break;

            case ServerReplicationPeerState.Ready:

                ValidateLiveOperation(envelope);

                break;

            default:

                throw new InvalidOperationException(
                    "Replication peer cannot send packets " +
                    "in its current state.");
        }
    }

    private void ValidateSnapshotBegin(
        ReplicationEnvelope envelope)
    {
        if (envelope.Operation !=
                ReplicationStreamOperation.SnapshotBegin ||
            envelope.SnapshotEntityCount < 0 ||
            envelope.State is not null ||
            _knownEntities.Count != 0)
        {
            throw new InvalidOperationException(
                "Invalid outgoing SnapshotBegin.");
        }
    }

    private void ValidateSnapshotOperation(
    ReplicationEnvelope envelope)
    {
        if (envelope.ServerTick != LastServerTick)
        {
            throw new InvalidOperationException(
                "Snapshot tick cannot change.");
        }

        switch (envelope.Operation)
        {
            case ReplicationStreamOperation.Spawn:

                if (_knownEntities.Count >=
                    _expectedSnapshotEntityCount)
                {
                    throw new InvalidOperationException(
                        "Snapshot entity count exceeded.");
                }

                ValidateSpawn(envelope);

                break;

            case ReplicationStreamOperation.SnapshotEnd:

                if (envelope.State is not null ||
                    envelope.SnapshotEntityCount !=
                        _expectedSnapshotEntityCount ||
                    _knownEntities.Count !=
                        _expectedSnapshotEntityCount)
                {
                    throw new InvalidOperationException(
                        "Outgoing snapshot count mismatch.");
                }

                break;

            default:

                throw new InvalidOperationException(
                    "Invalid outgoing snapshot operation.");
        }
    }

    private void ValidateLiveOperation(
        ReplicationEnvelope envelope)
    {
        switch (envelope.Operation)
        {
            case ReplicationStreamOperation.Spawn:

                ValidateSpawn(envelope);

                break;

            case ReplicationStreamOperation.Update:
            case ReplicationStreamOperation.Despawn:

                if (!KnowsEntity(
                        RequireState(envelope).Id))
                {
                    throw new InvalidOperationException(
                        "Peer does not know this entity.");
                }

                break;

            default:

                throw new InvalidOperationException(
                    "Invalid outgoing live operation.");
        }
    }

    private void ValidateSpawn(
        ReplicationEnvelope envelope)
    {
        if (KnowsEntity(
                RequireState(envelope).Id))
        {
            throw new InvalidOperationException(
                "Peer already knows this entity.");
        }
    }

    private static ReplicatedEntityState RequireState(
        ReplicationEnvelope envelope)
    {
        return envelope.State ??
            throw new InvalidOperationException(
                "Replication entity state is missing.");
    }
}