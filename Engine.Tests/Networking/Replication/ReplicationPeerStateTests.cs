using Engine.Core.Time;
using Engine.Networking.Connections;
using Engine.Networking.Replication;

namespace Engine.Tests.Networking.Replication;

public sealed class ReplicationPeerStateTests
{
    [Fact]
    public void Snapshot_RequiresMatchingConfirmation()
    {
        var peer = CreatePeer();

        peer.CommitSent(new ReplicationEnvelope(
            peer.Epoch,
            1,
            new Tick(10),
            ReplicationStreamOperation.SnapshotBegin,
            SnapshotEntityCount: 1));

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
            ReplicationStreamOperation.SnapshotEnd,
            SnapshotEntityCount: 1));

        Assert.Equal(
            ServerReplicationPeerState.AwaitingConfirmation,
            peer.State);

        var confirmation = new ReplicationEnvelope(
            peer.Epoch,
            3,
            new Tick(10),
            ReplicationStreamOperation.SnapshotApplied);

        Assert.False(peer.TryConfirmSnapshot(
            confirmation with { Epoch = 2 }));

        Assert.False(peer.TryConfirmSnapshot(
            confirmation with { Sequence = 2 }));

        Assert.False(peer.TryConfirmSnapshot(
            confirmation with { ServerTick = new Tick(11) }));

        Assert.True(
            peer.TryConfirmSnapshot(confirmation));

        Assert.Equal(
            ServerReplicationPeerState.Ready,
            peer.State);

        Assert.True(
            peer.KnowsEntity(new NetworkEntityId(100)));

        Assert.Equal(3UL, peer.LastSequence);
    }

    [Fact]
    public void ValidateOutgoing_DoesNotCommitState()
    {
        var peer = CreateReadyPeer();

        var envelope = new ReplicationEnvelope(
            peer.Epoch,
            3,
            new Tick(11),
            ReplicationStreamOperation.Spawn,
            CreateState(100));

        peer.ValidateOutgoing(envelope);

        Assert.Equal(2UL, peer.LastSequence);

        Assert.Equal(0, peer.KnownEntityCount);

        peer.CommitSent(envelope);

        Assert.Equal(3UL, peer.LastSequence);

        Assert.Equal(1, peer.KnownEntityCount);

        peer.CommitSent(new ReplicationEnvelope(
            peer.Epoch,
            4,
            new Tick(12),
            ReplicationStreamOperation.Despawn,
            CreateState(100)));

        Assert.Equal(4UL, peer.LastSequence);

        Assert.Equal(0, peer.KnownEntityCount);
    }

    [Fact]
    public void InvalidSequence_DoesNotChangeState()
    {
        var peer = CreateReadyPeer();

        var envelope = new ReplicationEnvelope(
            peer.Epoch,
            4,
            new Tick(11),
            ReplicationStreamOperation.Spawn,
            CreateState(100));

        Assert.Throws<InvalidOperationException>(
            () => peer.CommitSent(envelope));

        Assert.Equal(2UL, peer.LastSequence);

        Assert.Equal(0, peer.KnownEntityCount);
    }

    [Fact]
    public void FaultedPeer_RejectsFurtherOperations()
    {
        var peer = CreateReadyPeer();

        peer.MarkFaulted(
    ReplicationPeerFaultReason.PublicationTimeout);

        Assert.Equal(
            ReplicationPeerFaultReason.PublicationTimeout,
            peer.FaultReason);

        Assert.Equal(
            ServerReplicationPeerState.Faulted,
            peer.State);

        Assert.Throws<InvalidOperationException>(
            () => peer.GetNextSequence());
    }

    private static ReplicationPeerState CreatePeer()
    {
        return new ReplicationPeerState(
            new ConnectionId(1),
            bindingVersion: 1,
            epoch: 1);
    }

    private static ReplicationPeerState CreateReadyPeer()
    {
        var peer = CreatePeer();

        peer.CommitSent(new ReplicationEnvelope(
            peer.Epoch,
            1,
            new Tick(10),
            ReplicationStreamOperation.SnapshotBegin));

        peer.CommitSent(new ReplicationEnvelope(
            peer.Epoch,
            2,
            new Tick(10),
            ReplicationStreamOperation.SnapshotEnd));

        Assert.True(peer.TryConfirmSnapshot(
            new ReplicationEnvelope(
                peer.Epoch,
                2,
                new Tick(10),
                ReplicationStreamOperation.SnapshotApplied)));

        return peer;
    }

    private static ReplicatedEntityState CreateState(
        ulong id)
    {
        return new ReplicatedEntityState(
            new NetworkEntityId(id),
            Array.Empty<ReplicatedComponentState>());
    }
}