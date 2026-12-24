namespace Engine.Networking.Replication;

/// <summary>
/// Builds live replication operations by comparing
/// a captured frame with the peer's known entities.
///
/// Used on the owning application thread.
/// </summary>
internal sealed class ReplicationOperationPlanner
{
    private readonly List<NetworkEntityId>
        _knownEntities = new();

    public void Build(
        CapturedReplicationFrame frame,
        ReplicationPeerState peer,
        List<PlannedReplicationOperation> destination)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(peer);
        ArgumentNullException.ThrowIfNull(destination);

        if (peer.State !=
            ServerReplicationPeerState.Ready)
        {
            throw new InvalidOperationException(
                "Peer is not ready for live replication.");
        }

        destination.Clear();

        peer.CopyKnownEntitiesTo(_knownEntities);

        try
        {
            AppendDespawns(
                frame,
                destination);

            AppendSpawns(
                frame,
                peer,
                destination);

            AppendUpdates(
                frame,
                peer,
                destination);
        }
        catch
        {
            destination.Clear();

            throw;
        }
        finally
        {
            _knownEntities.Clear();
        }
    }

    private void AppendDespawns(
        CapturedReplicationFrame frame,
        List<PlannedReplicationOperation> destination)
    {
        foreach (var networkId in _knownEntities)
        {
            if (frame.Contains(networkId))
            {
                continue;
            }

            var state = new ReplicatedEntityState(
                networkId,
                Array.Empty<ReplicatedComponentState>());

            destination.Add(
                new PlannedReplicationOperation(
                    ReplicationStreamOperation.Despawn,
                    state));
        }
    }

    private static void AppendSpawns(
        CapturedReplicationFrame frame,
        ReplicationPeerState peer,
        List<PlannedReplicationOperation> destination)
    {
        foreach (var state in frame.States)
        {
            if (peer.KnowsEntity(state.Id))
            {
                continue;
            }

            destination.Add(
                new PlannedReplicationOperation(
                    ReplicationStreamOperation.Spawn,
                    state));
        }
    }

    private static void AppendUpdates(
        CapturedReplicationFrame frame,
        ReplicationPeerState peer,
        List<PlannedReplicationOperation> destination)
    {
        foreach (var state in frame.States)
        {
            if (!peer.KnowsEntity(state.Id))
            {
                continue;
            }

            destination.Add(
                new PlannedReplicationOperation(
                    ReplicationStreamOperation.Update,
                    state));
        }
    }
}