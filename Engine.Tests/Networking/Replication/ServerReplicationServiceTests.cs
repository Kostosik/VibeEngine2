using Engine.Core.Time;
using Engine.ECS;
using Engine.Networking.Connections;
using Engine.Networking.Replication;
using Engine.Serialization.Binary;

namespace Engine.Tests.Networking.Replication;

public sealed class ServerReplicationServiceTests
{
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

        Assert.True(service.HasPendingFrame);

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
}