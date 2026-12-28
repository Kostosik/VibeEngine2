using Engine.Core.Time;
using Engine.ECS;
using Engine.Networking.Connections;
using Engine.Networking.Replication;
using Engine.Serialization.Binary;

namespace Engine.Tests.Networking.Replication;

public sealed class ServerReplicationServiceTests
{
    [Fact]
    public void InitialSnapshot_Backpressure_RetriesWithoutAdvancingSequence()
    {
        using var world = new World();
        using var service = CreateService(world);

        var connection = new ConnectionId(1);

        service.CaptureCompletedState(new Tick(10));

        Assert.True(service.TryAddPeer(connection, 1));

        var serializer = new ReplicationEnvelopeSerializer();

        var rejected = new List<ReplicationEnvelope>();
        var accepted = new List<ReplicationEnvelope>();

        // Transport temporarily rejects SnapshotBegin.
        Assert.Equal(
            0,
            service.Update(
                (_, payload) =>
                {
                    rejected.Add(
                        serializer.Deserialize(payload.Span));

                    return false;
                }));

        Assert.True(
            service.TryGetPeerState(connection, out var state));

        Assert.Equal(
            ServerReplicationPeerState.AwaitingSnapshot,
            state);

        Assert.True(service.HasActiveInitialSnapshot);

        var rejectedEnvelope = Assert.Single(rejected);

        // Transport becomes available again.
        Assert.Equal(
            2,
            service.Update(
                (_, payload) =>
                {
                    accepted.Add(
                        serializer.Deserialize(payload.Span));

                    return true;
                }));

        Assert.Equal(2, accepted.Count);

        Assert.Equal(
            ReplicationStreamOperation.SnapshotBegin,
            accepted[0].Operation);

        Assert.Equal(
            ReplicationStreamOperation.SnapshotEnd,
            accepted[1].Operation);

        Assert.Equal(
            rejectedEnvelope.Sequence,
            accepted[0].Sequence);

        Assert.Equal(
            rejectedEnvelope.Epoch,
            accepted[0].Epoch);

        Assert.Equal(
            rejectedEnvelope.ServerTick,
            accepted[0].ServerTick);

        Assert.Equal(
            accepted[0].Sequence + 1,
            accepted[1].Sequence);

        Assert.True(
            service.TryGetPeerState(connection, out state));

        Assert.Equal(
            ServerReplicationPeerState.AwaitingConfirmation,
            state);

        Assert.False(service.HasActiveInitialSnapshot);
    }

    [Fact]
    public void Capture_RejectsReentrancyAndRecovers()
    {
        using var world = new World();

        var map = new NetworkEntityMap(world);

        var registry =
            new ReplicatedComponentRegistry();

        var serializer =
            new ReentrantComponentSerializer();

        registry.Register(
            "test",
            serializer);

        var stateService =
            new ReplicationStateService(registry);

        using var service =
            new ServerReplicationService(
                world,
                map,
                stateService,
                SerializationContext.Default);

        var entity = world.CreateEntity();

        var networkId = new NetworkEntityId(100);

        world.Add(
            entity,
            new NetworkIdentity(networkId));

        world.Add(
            entity,
            new TestComponent(42));

        map.Register(entity, networkId);

        // Establish a valid captured frame.
        service.CaptureCompletedState(new Tick(10));

        Assert.Equal(
            new Tick(10),
            service.LastCapturedTick);

        // Attempt a nested capture from the serializer.
        serializer.OnSerialize = () =>
            service.CaptureCompletedState(new Tick(12));

        var exception =
            Assert.Throws<InvalidOperationException>(
                () => service.CaptureCompletedState(
                    new Tick(11)));

        Assert.Contains(
            "cannot be reentrant",
            exception.Message);

        Assert.Equal(
            new Tick(10),
            service.LastCapturedTick);

        Assert.False(service.HasPendingFrame);

        Assert.False(service.HasActivePublication);

        // Verify that the previous frame remains usable.
        serializer.OnSerialize = null;

        var connection = new ConnectionId(1);

        Assert.True(
            service.TryAddPeer(connection, 1));

        var envelopeSerializer =
            new ReplicationEnvelopeSerializer();

        ReplicationEnvelope? spawn = null;

        Assert.Equal(
            3,
            service.Update(
                (_, payload) =>
                {
                    var envelope =
                        envelopeSerializer.Deserialize(
                            payload.Span);

                    if (envelope.Operation ==
                        ReplicationStreamOperation.Spawn)
                    {
                        spawn = envelope;
                    }

                    return true;
                }));

        Assert.True(spawn.HasValue);

        var captured = spawn.Value;

        Assert.Equal(
            new Tick(10),
            captured.ServerTick);

        Assert.NotNull(captured.State);

        Assert.Equal(
            networkId,
            captured.State!.Id);

        var component =
            Assert.Single(captured.State.Components);

        Assert.Equal("test", component.Id);

        var value = BinarySerializer.Deserialize(
            component.Payload.Span,
            serializer,
            SerializationContext.Default);

        Assert.Equal(42, value.Value);

        // Verify that the capture guard was released.
        service.CaptureCompletedState(new Tick(11));

        Assert.Equal(
            new Tick(11),
            service.LastCapturedTick);
    }

    [Fact]
    public void PeerRegistration_RespectsLimitAndLifecycle()
    {
        using var world = new World();

        using var service = CreateService(
            world,
            new ServerReplicationOptions
            {
                MaxPeers = 1
            });

        var first = new ConnectionId(1);

        var second = new ConnectionId(2);

        Assert.True(service.TryAddPeer(first, 1));

        Assert.False(service.TryAddPeer(first, 1));

        Assert.False(service.TryAddPeer(second, 1));

        Assert.Equal(1, service.PeerCount);

        Assert.True(service.TryGetPeerState(
            first,
            out var state));

        Assert.Equal(
            ServerReplicationPeerState.AwaitingSnapshot,
            state);

        Assert.True(service.RemovePeer(first));

        Assert.False(service.RemovePeer(first));

        Assert.False(
            service.TryGetPeerState(first, out _));

        Assert.True(service.TryAddPeer(second, 2));

        Assert.Equal(1, service.PeerCount);
    }

    [Fact]
    public void Capture_ReplacesPendingFrame()
    {
        using var world = new World();

        using var service = CreateService(world);

        service.CaptureCompletedState(new Tick(10));

        service.CaptureCompletedState(new Tick(11));

        service.CaptureCompletedState(new Tick(12));

        Assert.Equal(
            new Tick(12),
            service.LastCapturedTick);

        Assert.False(service.HasPendingFrame);

        Assert.False(service.HasActivePublication);

        Assert.Throws<InvalidOperationException>(
            () => service.CaptureCompletedState(
                new Tick(12)));

        Assert.Throws<InvalidOperationException>(
            () => service.CaptureCompletedState(
                new Tick(11)));
    }

    private static ServerReplicationService CreateService(
        World world,
        ServerReplicationOptions? options = null)
    {
        var map = new NetworkEntityMap(world);

        var registry =
            new ReplicatedComponentRegistry();

        var stateService =
            new ReplicationStateService(registry);

        return new ServerReplicationService(
            world,
            map,
            stateService,
            SerializationContext.Default,
            options);
    }

    private readonly record struct TestComponent(
    int Value);

    private sealed class ReentrantComponentSerializer :
        IBinarySerializer<TestComponent>
    {
        public Action? OnSerialize { get; set; }

        public void Serialize(
            ref SerializationWriter writer,
            TestComponent value)
        {
            writer.WriteInt32(value.Value);

            OnSerialize?.Invoke();
        }

        public TestComponent Deserialize(
            ref SerializationReader reader)
        {
            return new TestComponent(
                reader.ReadInt32());
        }
    }
}