using Engine.Core.Time;
using Engine.Networking.Connections;
using Engine.Networking.Replication;

namespace Engine.Tests.Networking.Replication;

public sealed class ReplicationOperationPlannerTests
{
    [Fact]
    public void Build_ProducesDespawnSpawnAndUpdate()
    {
        var peer = CreateReadyPeer();

        var frame = CreateFrame(200, 300);

        var planner = new ReplicationOperationPlanner();

        var operations =
            new List<PlannedReplicationOperation>();

        planner.Build(frame, peer, operations);

        Assert.Collection(
            operations,

            operation => AssertOperation(
                operation,
                ReplicationStreamOperation.Despawn,
                100),

            operation => AssertOperation(
                operation,
                ReplicationStreamOperation.Spawn,
                300),

            operation => AssertOperation(
                operation,
                ReplicationStreamOperation.Update,
                200));

        // Planning must not modify peer state.
        Assert.Equal(2, peer.KnownEntityCount);

        Assert.True(
            peer.KnowsEntity(new NetworkEntityId(100)));

        Assert.False(
            peer.KnowsEntity(new NetworkEntityId(300)));

        Assert.Equal(4UL, peer.LastSequence);
    }

    [Fact]
    public void Publication_ContinuesFromLastCommittedOperation()
    {
        var peer = CreateReadyPeer();

        var frame = CreateFrame(200, 300);

        var publication = peer.Publication;

        publication.Begin(
            frame,
            peer,
            new ReplicationOperationPlanner(),
            startedAt: 0);
        Assert.Same(frame, publication.Frame);
        Assert.Equal(3, publication.RemainingCount);

        Assert.True(
            publication.TryPeek(out var first));

        Assert.True(
            publication.TryPeek(out var repeated));

        Assert.Equal(first, repeated);

        Commit(peer, frame, first);

        publication.Advance();

        Assert.Equal(2, publication.RemainingCount);

        Assert.False(publication.IsCompleted);

        Assert.True(
            publication.TryPeek(out var second));

        AssertOperation(
            second,
            ReplicationStreamOperation.Spawn,
            300);

        Commit(peer, frame, second);

        publication.Advance();

        Assert.True(
            publication.TryPeek(out var third));

        AssertOperation(
            third,
            ReplicationStreamOperation.Update,
            200);

        Commit(peer, frame, third);

        publication.Advance();

        Assert.True(publication.IsCompleted);

        Assert.False(publication.TryPeek(out _));

        Assert.Equal(7UL, peer.LastSequence);

        Assert.Equal(2, peer.KnownEntityCount);

        Assert.False(
            peer.KnowsEntity(new NetworkEntityId(100)));

        Assert.True(
            peer.KnowsEntity(new NetworkEntityId(200)));

        Assert.True(
            peer.KnowsEntity(new NetworkEntityId(300)));

        publication.Clear();
        Assert.Null(publication.Frame);
        Assert.False(publication.IsActive);

        Assert.Equal(0, publication.RemainingCount);
    }

    private static void Commit(
        ReplicationPeerState peer,
        CapturedReplicationFrame frame,
        PlannedReplicationOperation operation)
    {
        peer.CommitSent(new ReplicationEnvelope(
            peer.Epoch,
            peer.GetNextSequence(),
            frame.ServerTick,
            operation.Operation,
            operation.State));
    }

    private static void AssertOperation(
        PlannedReplicationOperation operation,
        ReplicationStreamOperation expectedOperation,
        ulong expectedId)
    {
        Assert.Equal(
            expectedOperation,
            operation.Operation);

        Assert.Equal(
            new NetworkEntityId(expectedId),
            operation.State.Id);
    }

    private static ReplicationPeerState CreateReadyPeer()
    {
        var peer = new ReplicationPeerState(
            new ConnectionId(1),
            bindingVersion: 1,
            epoch: 1);

        peer.CommitSent(new ReplicationEnvelope(
            peer.Epoch,
            1,
            new Tick(10),
            ReplicationStreamOperation.SnapshotBegin,
            SnapshotEntityCount: 2));

        peer.CommitSent(new ReplicationEnvelope(
            peer.Epoch,
            2,
            new Tick(10),
            ReplicationStreamOperation.Spawn,
            CreateState(100)));

        peer.CommitSent(new ReplicationEnvelope(
            peer.Epoch,
            3,
            new Tick(10),
            ReplicationStreamOperation.Spawn,
            CreateState(200)));

        peer.CommitSent(new ReplicationEnvelope(
            peer.Epoch,
            4,
            new Tick(10),
            ReplicationStreamOperation.SnapshotEnd,
            SnapshotEntityCount: 2));

        Assert.True(peer.TryConfirmSnapshot(
            new ReplicationEnvelope(
                peer.Epoch,
                4,
                new Tick(10),
                ReplicationStreamOperation.SnapshotApplied)));

        return peer;
    }

    private static CapturedReplicationFrame CreateFrame(
        params ulong[] ids)
    {
        var states =
            new Dictionary<
                NetworkEntityId,
                ReplicatedEntityState>();

        var serializer =
            new ReplicationEnvelopeSerializer();

        var tick = new Tick(11);

        var encodedBytes = 0;

        foreach (var id in ids)
        {
            var state = CreateState(id);

            states.Add(state.Id, state);

            encodedBytes += serializer.GetEncodedSize(
                new ReplicationEnvelope(
                    1,
                    1,
                    tick,
                    ReplicationStreamOperation.Spawn,
                    state));
        }

        return new CapturedReplicationFrame(
            tick,
            0,
            states,
            encodedBytes);
    }

    private static ReplicatedEntityState CreateState(
        ulong id)
    {
        return new ReplicatedEntityState(
            new NetworkEntityId(id),
            Array.Empty<ReplicatedComponentState>());
    }
}