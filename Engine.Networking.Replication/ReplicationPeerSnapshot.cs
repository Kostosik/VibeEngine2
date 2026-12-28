namespace Engine.Networking.Replication;

internal sealed class ReplicationPeerSnapshot
{
    private ReplicationSnapshot? _snapshot;

    private int _cursor;
    public ReplicationSnapshot? Snapshot => _snapshot;
    public bool IsActive =>
        _snapshot is not null;

    public bool IsCompleted =>
        _snapshot is not null &&
        _cursor == _snapshot.Count + 2;

    public void Begin(ReplicationSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        if (IsActive)
        {
            throw new InvalidOperationException(
                "Initial snapshot is already active.");
        }

        _snapshot = snapshot;

        _cursor = 0;
    }

    public bool TryPeek(
        ReplicationPeerState peer,
        out ReplicationEnvelope envelope)
    {
        if (_snapshot is not { } snapshot ||
            IsCompleted)
        {
            envelope = default;

            return false;
        }

        var sequence = peer.GetNextSequence();

        if (_cursor == 0)
        {
            envelope = new ReplicationEnvelope(
                peer.Epoch,
                sequence,
                snapshot.ServerTick,
                ReplicationStreamOperation.SnapshotBegin,
                SnapshotEntityCount: snapshot.Count);

            return true;
        }

        if (_cursor <= snapshot.Count)
        {
            envelope = new ReplicationEnvelope(
                peer.Epoch,
                sequence,
                snapshot.ServerTick,
                ReplicationStreamOperation.Spawn,
                snapshot.GetState(_cursor - 1));

            return true;
        }

        envelope = new ReplicationEnvelope(
            peer.Epoch,
            sequence,
            snapshot.ServerTick,
            ReplicationStreamOperation.SnapshotEnd,
            SnapshotEntityCount: snapshot.Count);

        return true;
    }

    public void Advance()
    {
        if (!IsActive || IsCompleted)
        {
            throw new InvalidOperationException(
                "No pending snapshot operation.");
        }

        _cursor++;
    }

    public void Clear()
    {
        _snapshot = null;

        _cursor = 0;
    }
}