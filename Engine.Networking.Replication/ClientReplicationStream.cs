using Engine.Core.Time;

namespace Engine.Networking.Replication;

internal sealed class ClientReplicationStream
{
    private readonly ClientReplicaRegistry _replicas;

    private readonly int _maxSnapshotEntities;
    private readonly int _maxReplicaEntities;
    private ulong _epoch;

    private ulong _lastSequence;

    private Tick _lastServerTick;

    private int _expectedSnapshotEntities;

    private int _receivedSnapshotEntities;

    public ClientReplicationStream(
    ClientReplicaRegistry replicas,
    ReplicationProtocolLimits protocolLimits,
    ClientReplicationOptions options)
    {
        ArgumentNullException.ThrowIfNull(replicas);
        ArgumentNullException.ThrowIfNull(protocolLimits);
        ArgumentNullException.ThrowIfNull(options);

        protocolLimits.Validate();
        options.Validate(protocolLimits);

        _replicas = replicas;

        _maxSnapshotEntities = Math.Min(
            protocolLimits.MaxSnapshotEntities,
            options.MaxReplicaEntities);

        _maxReplicaEntities =
            options.MaxReplicaEntities;
    }
    private void SpawnReplica(
    ReplicatedEntityState state)
    {
        if (_replicas.Count >= _maxReplicaEntities)
        {
            throw new InvalidDataException(
                "Client replica entity limit exceeded.");
        }

        _replicas.Spawn(state);
    }
    public ClientReplicationState State
    {
        get;
        private set;
    }

    public ulong Epoch => _epoch;

    public ulong LastSequence => _lastSequence;

    public Tick LastServerTick => _lastServerTick;

    public void Begin()
    {
        if (State != ClientReplicationState.Disconnected)
        {
            throw new InvalidOperationException(
                "Replication stream is already active.");
        }

        if (_replicas.Count != 0 ||
            !_replicas.IsWorldStateCurrent)
        {
            throw new InvalidOperationException(
                "Replica registry is not ready.");
        }

        State = ClientReplicationState.AwaitingSnapshot;
    }

    /// <summary>
    /// Returns true when the initial snapshot
    /// has been completely applied.
    /// </summary>
    public bool Apply(ReplicationEnvelope envelope)
    {
        if (State is
            ClientReplicationState.Disconnected or
            ClientReplicationState.Faulted)
        {
            throw new InvalidOperationException(
                "Replication stream is not active.");
        }

        try
        {
            if (!_replicas.IsWorldStateCurrent)
            {
                throw new InvalidOperationException(
                    "World state was restored.");
            }

            if (State ==
                ClientReplicationState.AwaitingSnapshot)
            {
                ApplySnapshotBegin(envelope);

                return false;
            }

            if (envelope.Epoch != _epoch)
            {
                throw new InvalidDataException(
                    "Unexpected replication epoch.");
            }

            if (envelope.Sequence <= _lastSequence)
            {
                // Already processed.
                return false;
            }

            if (_lastSequence == ulong.MaxValue ||
                envelope.Sequence != _lastSequence + 1)
            {
                throw new InvalidDataException(
                    "Replication sequence gap.");
            }

            if (envelope.ServerTick.Value <
                _lastServerTick.Value)
            {
                throw new InvalidDataException(
                    "Replication server tick moved backwards.");
            }

            var snapshotCompleted =
                State == ClientReplicationState.ReceivingSnapshot
                    ? ApplySnapshotOperation(envelope)
                    : ApplyLiveOperation(envelope);

            if (!_replicas.IsWorldStateCurrent)
            {
                throw new InvalidOperationException(
                    "World state was restored during " +
                    "replication operation.");
            }

            _lastSequence = envelope.Sequence;

            _lastServerTick = envelope.ServerTick;

            return snapshotCompleted;
        }
        catch
        {
            State = ClientReplicationState.Faulted;

            throw;
        }
    }

    public void Disconnect()
    {
        try
        {
            _replicas.Clear();
        }
        catch
        {
            State = ClientReplicationState.Faulted;

            throw;
        }

        _epoch = 0;

        _lastSequence = 0;

        _lastServerTick = default;

        _expectedSnapshotEntities = 0;

        _receivedSnapshotEntities = 0;

        State = ClientReplicationState.Disconnected;
    }

    private void ApplySnapshotBegin(
        ReplicationEnvelope envelope)
    {
        if (envelope.Operation !=
                ReplicationStreamOperation.SnapshotBegin ||
            envelope.Epoch == 0 ||
            envelope.Sequence != 1)
        {
            throw new InvalidDataException(
                "Expected initial SnapshotBegin.");
        }

        if (envelope.SnapshotEntityCount < 0 ||
            envelope.SnapshotEntityCount >
                _maxSnapshotEntities)
        {
            throw new InvalidDataException(
                "Invalid snapshot entity count.");
        }

        _epoch = envelope.Epoch;

        _lastSequence = envelope.Sequence;

        _lastServerTick = envelope.ServerTick;

        _expectedSnapshotEntities =
            envelope.SnapshotEntityCount;

        _receivedSnapshotEntities = 0;

        State =
            ClientReplicationState.ReceivingSnapshot;
    }

    private bool ApplySnapshotOperation(
        ReplicationEnvelope envelope)
    {
        if (envelope.ServerTick != _lastServerTick)
        {
            throw new InvalidDataException(
                "Snapshot tick changed during transfer.");
        }

        switch (envelope.Operation)
        {
            case ReplicationStreamOperation.Spawn:
                {
                    if (_receivedSnapshotEntities >=
                        _expectedSnapshotEntities)
                    {
                        throw new InvalidDataException(
                            "Snapshot entity count exceeded.");
                    }

                    SpawnReplica(RequireState(envelope));

                    _receivedSnapshotEntities++;

                    return false;
                }

            case ReplicationStreamOperation.SnapshotEnd:
                {
                    if (envelope.SnapshotEntityCount !=
                            _expectedSnapshotEntities ||
                        _receivedSnapshotEntities !=
                            _expectedSnapshotEntities)
                    {
                        throw new InvalidDataException(
                            "Incomplete replication snapshot.");
                    }

                    State = ClientReplicationState.Ready;

                    return true;
                }

            default:
                throw new InvalidDataException(
                    "Unexpected snapshot operation.");
        }
    }

    private bool ApplyLiveOperation(
        ReplicationEnvelope envelope)
    {
        switch (envelope.Operation)
        {
            case ReplicationStreamOperation.Spawn:

                SpawnReplica(RequireState(envelope));

                break;

            case ReplicationStreamOperation.Update:

                _replicas.Update(RequireState(envelope));

                break;

            case ReplicationStreamOperation.Despawn:

                _replicas.Despawn(
                    RequireState(envelope).Id);

                break;

            default:
                throw new InvalidDataException(
                    "Unexpected live replication operation.");
        }

        return false;
    }

    private static ReplicatedEntityState RequireState(
        ReplicationEnvelope envelope)
    {
        return envelope.State ??
            throw new InvalidDataException(
                "Replication entity state is missing.");
    }
}