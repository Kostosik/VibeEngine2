using Engine.ECS;
using Engine.Networking.Authority;
using Engine.Networking.Replication;
using Engine.Networking.Topology;

namespace Engine.Tests.Networking.Replication;

public sealed class NetworkIdentityMapSynchronizerTests
{
    [Fact]
    public void WorldRestore_InvalidatesMappingsBeforeReconcile()
    {
        using var world = new World();

        var entity = world.CreateEntity();

        var identity = NetworkIdentity.Create();

        world.Add(entity, identity);

        var map = new NetworkEntityMap(world);

        using var synchronizer =
            new NetworkIdentityMapSynchronizer(
                world,
                map,
                CreateAuthority(isAuthority: true));

        synchronizer.Reconcile();

        var snapshot = world.CreateSnapshot();

        world.RestoreSnapshot(snapshot);

        Assert.False(
            map.TryGetNetworkId(entity, out _));

        Assert.False(
            map.TryGetEntity(identity.Id, out _));

        Assert.Equal(0, map.Count);

        Assert.Equal(1, synchronizer.Reconcile());

        Assert.True(
            map.TryGetEntity(identity.Id, out var restored));

        Assert.Equal(entity, restored);
    }

    [Fact]
    public void WorldRestore_RebuildsOnlyRestoredMappings()
    {
        using var world = new World();

        var first = world.CreateEntity();

        var firstIdentity = NetworkIdentity.Create();

        world.Add(first, firstIdentity);

        var map = new NetworkEntityMap(world);

        using var synchronizer =
            new NetworkIdentityMapSynchronizer(
                world,
                map,
                CreateAuthority(isAuthority: true));

        synchronizer.Reconcile();

        var snapshot = world.CreateSnapshot();

        world.DestroyEntity(first);

        var second = world.CreateEntity();

        var secondIdentity = NetworkIdentity.Create();

        world.Add(second, secondIdentity);

        synchronizer.Reconcile();

        Assert.True(
            map.TryGetEntity(secondIdentity.Id, out _));

        world.RestoreSnapshot(snapshot);

        synchronizer.Reconcile();

        Assert.Equal(1, map.Count);

        Assert.True(
            map.TryGetEntity(firstIdentity.Id, out var restored));

        Assert.Equal(first, restored);

        Assert.False(
            map.TryGetEntity(secondIdentity.Id, out _));
    }

    [Fact]
    public void Reconcile_RejectsAssignedIdentityReplacement()
    {
        using var world = new World();

        var entity = world.CreateEntity();

        var original = new NetworkIdentity(
            new NetworkEntityId(100));

        world.Add(entity, original);

        var map = new NetworkEntityMap(world);

        using var synchronizer =
            new NetworkIdentityMapSynchronizer(
                world,
                map,
                CreateAuthority(isAuthority: true));

        synchronizer.Reconcile();

        world.Get<NetworkIdentity>(entity) =
            new NetworkIdentity(new NetworkEntityId(200));

        Assert.Throws<InvalidOperationException>(
            () => synchronizer.Reconcile());

        Assert.True(
            map.TryGetNetworkId(entity, out var networkId));

        Assert.Equal(original.Id, networkId);
    }

    [Fact]
    public void Reconcile_AssignsAllPendingIdentities()
    {
        using var world = new World();

        var first = world.CreateEntity();
        var second = world.CreateEntity();
        var third = world.CreateEntity();

        world.Add(first, NetworkIdentity.Pending);
        world.Add(second, NetworkIdentity.Pending);
        world.Add(third, NetworkIdentity.Pending);

        var map = new NetworkEntityMap(world);

        using var synchronizer =
            new NetworkIdentityMapSynchronizer(
                world,
                map,
                CreateAuthority(isAuthority: true));

        Assert.Equal(6, synchronizer.Reconcile());

        Assert.Equal(3, map.Count);

        var ids = new HashSet<NetworkEntityId>();

        foreach (var item in
                 world.QueryReadOnly<NetworkIdentity>())
        {
            Assert.True(item.Component.HasAssignedId);

            Assert.True(ids.Add(item.Component.Id));

            Assert.True(
                map.TryGetNetworkId(
                    item.Entity,
                    out var networkId));

            Assert.Equal(item.Component.Id, networkId);
        }

        Assert.Equal(3, ids.Count);

        Assert.Equal(0, synchronizer.Reconcile());
    }

    [Fact]
    public void CopyMappingsTo_ReplacesContentsAndSupportsSorting()
    {
        using var world = new World();

        var first = world.CreateEntity();
        var second = world.CreateEntity();

        var map = new NetworkEntityMap(world);

        map.Register(first, new NetworkEntityId(200));

        map.Register(second, new NetworkEntityId(100));

        var mappings = new List<(
            Engine.ECS.Entities.EntityId Entity,
            NetworkEntityId NetworkId)>();

        map.CopyMappingsTo(mappings, sorted: true);

        Assert.Equal(2, mappings.Count);

        Assert.Equal(100UL, mappings[0].NetworkId.Value);

        Assert.Equal(200UL, mappings[1].NetworkId.Value);

        var capacity = mappings.Capacity;

        map.Unregister(first);

        map.CopyMappingsTo(mappings);

        Assert.Single(mappings);

        Assert.Equal(second, mappings[0].Entity);

        Assert.Equal(capacity, mappings.Capacity);
    }

    [Fact]
    public void Reconcile_RegistersExistingIdentity_AndIsIdempotent()
    {
        using var world = new World();

        var entity = world.CreateEntity();
        var identity = NetworkIdentity.Create();

        world.Add(entity, identity);

        var map = new NetworkEntityMap(world);
        using var synchronizer = new NetworkIdentityMapSynchronizer(
            world,
            map,
            CreateAuthority(isAuthority: true));

        Assert.Equal(1, synchronizer.Reconcile());
        Assert.Equal(0, synchronizer.Reconcile());

        Assert.True(map.TryGetNetworkId(entity, out var networkId));
        Assert.Equal(identity.Id, networkId);

        Assert.True(map.TryGetEntity(networkId, out var mappedEntity));
        Assert.Equal(entity, mappedEntity);
    }

    [Fact]
    public void Reconcile_AuthorityAssignsIdToPendingIdentity()
    {
        using var world = new World();

        var entity = world.CreateEntity();
        world.Add(entity, NetworkIdentity.Pending);

        var map = new NetworkEntityMap(world);
        using var synchronizer = new NetworkIdentityMapSynchronizer(
            world,
            map,
            CreateAuthority(isAuthority: true));

        synchronizer.Reconcile();

        var identity = world.Get<NetworkIdentity>(entity);

        Assert.True(identity.HasAssignedId);
        Assert.True(map.TryGetNetworkId(entity, out var networkId));
        Assert.Equal(identity.Id, networkId);
    }

    [Fact]
    public void Reconcile_NonAuthorityDoesNotAssignPendingId()
    {
        using var world = new World();

        var entity = world.CreateEntity();
        world.Add(entity, NetworkIdentity.Pending);

        var map = new NetworkEntityMap(world);
        using var synchronizer = new NetworkIdentityMapSynchronizer(
            world,
            map,
            CreateAuthority(isAuthority: false));

        synchronizer.Reconcile();

        Assert.False(
            world.Get<NetworkIdentity>(entity).HasAssignedId);

        Assert.False(map.TryGetNetworkId(entity, out _));
        Assert.Equal(0, map.Count);
    }

    [Fact]
    public void Reconcile_RemovingIdentityRemovesMapping()
    {
        using var world = new World();

        var entity = world.CreateEntity();
        world.Add(entity, NetworkIdentity.Create());

        var map = new NetworkEntityMap(world);
        using var synchronizer = new NetworkIdentityMapSynchronizer(
            world,
            map,
            CreateAuthority(isAuthority: true));

        synchronizer.Reconcile();
        Assert.Equal(1, map.Count);

        world.Remove<NetworkIdentity>(entity);

        synchronizer.Reconcile();

        Assert.Equal(0, map.Count);
        Assert.False(map.TryGetNetworkId(entity, out _));
    }

    [Fact]
    public void Reconcile_DestroyingEntityImmediatelyRemovesMapping()
    {
        using var world = new World();

        var entity = world.CreateEntity();
        world.Add(entity, NetworkIdentity.Create());

        var map = new NetworkEntityMap(world);
        using var synchronizer = new NetworkIdentityMapSynchronizer(
            world,
            map,
            CreateAuthority(isAuthority: true));

        synchronizer.Reconcile();

        Assert.Equal(1, map.Count);

        world.DestroyEntity(entity);

        Assert.Equal(0, map.Count);
    }

    [Fact]
    public void Reconcile_RejectsDuplicateIdentityIds()
    {
        using var world = new World();

        var first = world.CreateEntity();
        var second = world.CreateEntity();

        var identity = NetworkIdentity.Create();

        world.Add(first, identity);
        world.Add(second, identity);

        var map = new NetworkEntityMap(world);
        using var synchronizer = new NetworkIdentityMapSynchronizer(
            world,
            map,
            CreateAuthority(isAuthority: true));

        Assert.Throws<InvalidOperationException>(
            () => synchronizer.Reconcile());

        Assert.Equal(0, map.Count);
    }

    private static FixedNetworkAuthority CreateAuthority(
        bool isAuthority)
    {
        var authorityNode = new NetworkNodeId(1);
        var localNode = isAuthority
            ? authorityNode
            : new NetworkNodeId(2);

        return new FixedNetworkAuthority(
            localNode,
            authorityNode);
    }
}