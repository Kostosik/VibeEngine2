using Engine.ECS.Entities;
using Engine.Worlds;
using Engine.Worlds.Chunks;
using Engine.Worlds.Persistence;
using Engine.Worlds.Spatial;

namespace Engine.Tests.WorldTests;

public sealed class SpatialConsistencyTests
{
    [Fact]
    public void DirectEcsWritesAndRemovalAreReconciled()
    {
        using var ecs = new Engine.ECS.World();
        using var world = new World(new ChunkSize(4, 4), ecs);
        var entity = ecs.CreateEntity();
        ecs.Add(entity, new WorldPositionComponent(new WorldPosition(-1, 0)));
        Assert.True(world.SpatialIndex.Contains(entity, new ChunkPosition(-1, 0)));

        ecs.Get<WorldPositionComponent>(entity).Position = new WorldPosition(4, 0);
        Assert.False(world.SpatialIndex.Contains(entity, new ChunkPosition(-1, 0)));
        Assert.True(world.SpatialIndex.Contains(entity, new ChunkPosition(1, 0)));
        ecs.Remove<WorldPositionComponent>(entity);
        Assert.Equal(0, world.SpatialIndex.EntityCount);

        ecs.DestroyEntity(entity);
        var replacement = world.SpatialEntities.CreateEntity(new WorldPosition(0, 0));
        Assert.False(world.SpatialIndex.Contains(entity, new ChunkPosition(0, 0)));
        Assert.True(world.SpatialIndex.Contains(replacement, new ChunkPosition(0, 0)));
    }

    [Fact]
    public void RestoreStateAndSnapshotRebuildDerivedIndex()
    {
        using var ecs = new Engine.ECS.World();
        using var world = new World(new ChunkSize(4, 4), ecs);
        var entity = world.SpatialEntities.CreateEntity(new WorldPosition(-1, 0));
        var snapshot = ecs.CreateSnapshot();
        var state = ecs.CaptureState();

        world.SpatialEntities.SetPosition(entity, new WorldPosition(9, 0));
        ecs.RestoreSnapshot(snapshot);
        Assert.True(world.SpatialIndex.Contains(entity, new ChunkPosition(-1, 0)));
        Assert.False(world.SpatialIndex.Contains(entity, new ChunkPosition(2, 0)));

        world.SpatialEntities.SetPosition(entity, new WorldPosition(17, 0));
        ecs.RestoreState(state);
        Assert.True(world.SpatialIndex.Contains(entity, new ChunkPosition(-1, 0)));
        Assert.False(world.SpatialIndex.Contains(entity, new ChunkPosition(4, 0)));
    }

    [Fact]
    public void ReadOnlyOperationsAndUnchangedPositionDoNotMarkDirty()
    {
        using var ecs = new Engine.ECS.World();
        using var world = new World(new ChunkSize(4, 4), ecs);
        var position = new WorldPosition(1, 2);
        var entity = world.SpatialEntities.CreateEntity(position);
        ecs.ClearDirty<WorldPositionComponent>();
        var version = ecs.GetWriteAccessVersion<WorldPositionComponent>();

        Assert.Equal(position, world.SpatialEntities.GetPosition(entity));
        world.SpatialEntities.SetPosition(entity, position);
        int count = 0;
        foreach (var item in world.QueryReadOnly<WorldPositionComponent>(new ChunkPosition(0, 0)))
        {
            count++;
            Assert.Equal(entity, item.Entity);
            Assert.Equal(position, item.Component.Position);
        }
        Assert.Equal(1, count);
        Assert.Single(world.QueryRadius(position, 0));
        Assert.Empty(ecs.GetDirtyEntities<WorldPositionComponent>().ToArray());
        Assert.Equal(version, ecs.GetWriteAccessVersion<WorldPositionComponent>());

        world.SpatialEntities.SetPosition(entity, new WorldPosition(2, 2));
        Assert.Single(ecs.GetDirtyEntities<WorldPositionComponent>().ToArray());
    }

    [Fact]
    public void ManagedPositionRepairsMultipleRawMemberships()
    {
        using var ecs = new Engine.ECS.World();
        using var world = new World(new ChunkSize(4, 4), ecs);
        var entity = world.SpatialEntities.CreateEntity(new WorldPosition(1, 1));
        world.SpatialIndex.Add(entity, new ChunkPosition(9, 9));
        world.SpatialEntities.SetPosition(entity, new WorldPosition(1, 1));
        Assert.Single(world.SpatialIndex.GetChunks(entity));
        Assert.False(world.SpatialIndex.Contains(entity, new ChunkPosition(9, 9)));
    }

    [Theory]
    [InlineData("Remove")]
    [InlineData("RemoveEntity")]
    [InlineData("Clear")]
    [InlineData("Move")]
    public void RawIndexMutationCannotBypassPopulatedChunkGuards(string operation)
    {
        using var ecs = new Engine.ECS.World();
        using var world = new World(new ChunkSize(4, 4), ecs);
        var chunk = new ChunkPosition(0, 0);
        world.CreateChunk(chunk);
        world.Chunks.Get(chunk).Lifecycle.SetSimulation(ChunkSimulationState.Suspended);
        var entity = world.SpatialEntities.CreateEntity(new WorldPosition(1, 1));
        ecs.ClearDirty<WorldPositionComponent>();
        var version = ecs.GetWriteAccessVersion<WorldPositionComponent>();

        RemoveRawMembership();
        Assert.Throws<InvalidOperationException>(() => world.UnloadChunk(chunk));

        RemoveRawMembership();
        Assert.Throws<InvalidOperationException>(() => world.RemoveChunk(chunk));

        RemoveRawMembership();
        world.SpatialEntities.SynchronizeIndex();
        Assert.Equal(entity, Assert.Single(world.QueryArea(default, new WorldPosition(3, 3))));
        Assert.True(world.TryGetChunk(chunk, out _));
        Assert.Empty(ecs.GetDirtyEntities<WorldPositionComponent>().ToArray());
        Assert.Equal(version, ecs.GetWriteAccessVersion<WorldPositionComponent>());

        void RemoveRawMembership()
        {
            var index = world.SpatialIndex;
            switch (operation)
            {
                case "Remove":
                    Assert.True(index.Remove(entity, chunk));
                    break;
                case "RemoveEntity":
                    Assert.True(index.RemoveEntity(entity));
                    break;
                case "Clear":
                    index.Clear();
                    break;
                case "Move":
                    Assert.True(index.Move(entity, chunk, new ChunkPosition(1, 0)));
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(operation));
            }
            Assert.False(index.Contains(entity, chunk));
        }
    }

    [Fact]
    public void SpatialAccessDiscardsRawMembershipsNotBackedByEcsPosition()
    {
        using var ecs = new Engine.ECS.World();
        using var world = new World(new ChunkSize(4, 4), ecs);
        var chunk = new ChunkPosition(0, 0);
        var otherChunk = new ChunkPosition(1, 0);
        var entity = world.SpatialEntities.CreateEntity(new WorldPosition(1, 1));
        var unpositioned = ecs.CreateEntity();

        var index = world.SpatialIndex;
        Assert.True(index.Add(entity, otherChunk));
        Assert.True(index.Add(unpositioned, chunk));

        var synchronized = world.SpatialIndex;
        Assert.True(synchronized.Contains(entity, chunk));
        Assert.False(synchronized.Contains(entity, otherChunk));
        Assert.False(synchronized.Contains(unpositioned, chunk));
        Assert.Equal(1, synchronized.EntityCount);
    }

    [Fact]
    public void AreaAndRadiusFilterAcrossChunksAndHandleExtremeCoordinates()
    {
        using var ecs = new Engine.ECS.World();
        using var world = new World(new ChunkSize(4, 4), ecs);
        var a = world.SpatialEntities.CreateEntity(new WorldPosition(-3, -4));
        var b = world.SpatialEntities.CreateEntity(new WorldPosition(3, 4));
        var outside = world.SpatialEntities.CreateEntity(new WorldPosition(4, 4));
        var far = world.SpatialEntities.CreateEntity(new WorldPosition(int.MaxValue, int.MaxValue));
        var min = world.SpatialEntities.CreateEntity(new WorldPosition(int.MinValue, int.MinValue));
        Assert.True(new HashSet<EntityId> { a, b }.SetEquals(world.QueryRadius(new WorldPosition(0, 0), 5)));
        Assert.True(new HashSet<EntityId> { a, b, outside }.SetEquals(world.QueryArea(new WorldPosition(-3, -4), new WorldPosition(4, 4))));
        Assert.Equal(5, world.QueryArea(new WorldPosition(int.MinValue, int.MinValue), new WorldPosition(int.MaxValue, int.MaxValue)).Length);
        Assert.Equal(far, Assert.Single(world.QueryRadius(new WorldPosition(int.MaxValue, int.MaxValue), int.MaxValue)));
        Assert.Equal(min, Assert.Single(world.QueryRadius(new WorldPosition(int.MinValue, int.MinValue), 0)));
        Assert.Throws<ArgumentOutOfRangeException>(() => world.QueryRadius(default, -1));
        Assert.Throws<ArgumentException>(() => world.QueryArea(new WorldPosition(1, 0), default));
    }

    [Fact]
    public void RestoreWithReusedComponentVersionInvalidatesIndex()
    {
        using var ecs = new Engine.ECS.World();
        using var world = new World(new ChunkSize(4, 4), ecs);
        var entity = world.SpatialEntities.CreateEntity(new WorldPosition(0, 0));
        using var other = new Engine.ECS.World();
        var source = other.CreateEntity();
        other.Add(source, new WorldPositionComponent(new WorldPosition(9, 0)));
        var version = ecs.GetWriteAccessVersion<WorldPositionComponent>();
        ecs.RestoreState(other.CaptureState());
        Assert.Equal(version, ecs.GetWriteAccessVersion<WorldPositionComponent>());
        Assert.False(world.SpatialIndex.Contains(entity, new ChunkPosition(0, 0)));
        Assert.True(world.SpatialIndex.Contains(source, new ChunkPosition(2, 0)));
    }

    [Fact]
    public void ExtremeCoordinatesRoundTripWithNonDividingChunkSize()
    {
        using var ecs = new Engine.ECS.World();
        using var world = new World(new ChunkSize(3, 7), ecs);
        var position = new WorldPosition(int.MinValue, int.MaxValue);
        Assert.Equal(position, world.ToWorldPosition(
            world.GetChunkPosition(position), world.GetLocalPosition(position)));
    }

    [Fact]
    public void WorldRestoreReplacesPopulatedChunksAndTheirIndex()
    {
        using var ecs = new Engine.ECS.World();
        using var world = new World(new ChunkSize(4, 4), ecs);
        var oldChunk = new ChunkPosition(0, 0);
        world.CreateChunk(oldChunk);
        var oldEntity = world.SpatialEntities.CreateEntity(new WorldPosition(1, 1));

        using var sourceEcs = new Engine.ECS.World();
        using var source = new World(new ChunkSize(4, 4), sourceEcs);
        var newChunk = new ChunkPosition(-2, 1);
        source.CreateChunk(newChunk);
        var newEntity = source.SpatialEntities.CreateEntity(new WorldPosition(-7, 5));

        WorldPersistence.Restore(world, WorldPersistence.Capture(source));

        Assert.False(world.TryGetChunk(oldChunk, out _));
        Assert.True(world.TryGetChunk(newChunk, out _));
        Assert.False(world.SpatialIndex.Contains(oldEntity, oldChunk));
        Assert.True(world.SpatialIndex.Contains(newEntity, newChunk));
        Assert.Equal(1, world.SpatialIndex.EntityCount);
    }

    [Fact]
    public void RestoreRemoveFailureDoesNotDiscardExistingSpatialMembership()
    {
        using var ecs = new Engine.ECS.World();
        using var world = new World(new ChunkSize(4, 4), ecs, new FailingRemovePersistence());
        var chunk = new ChunkPosition(0, 0);
        world.CreateChunk(chunk);
        var entity = world.SpatialEntities.CreateEntity(new WorldPosition(1, 1));

        using var sourceEcs = new Engine.ECS.World();
        using var source = new World(new ChunkSize(4, 4), sourceEcs);

        Assert.Throws<InvalidOperationException>(
            () => WorldPersistence.Restore(world, WorldPersistence.Capture(source)));

        Assert.True(world.TryGetChunk(chunk, out _));
        Assert.True(ecs.Exists(entity));
        Assert.True(world.SpatialIndex.Contains(entity, chunk));
    }

    private sealed class FailingRemovePersistence : IChunkPersistence
    {
        public void Save(ChunkSaveState state) { }
        public bool TryLoad(ChunkPosition position, out ChunkSaveState? state)
        {
            state = null;
            return false;
        }
        public void Remove(ChunkPosition position) =>
            throw new InvalidOperationException("Simulated persistence failure.");
    }

    [Fact]
    public void UnloadChecksCurrentEcsMembership()
    {
        using var ecs = new Engine.ECS.World();
        using var world = new World(new ChunkSize(4, 4), ecs);
        var chunk = new ChunkPosition(0, 0);
        world.CreateChunk(chunk);
        var entity = ecs.CreateEntity();
        ecs.Add(entity, new WorldPositionComponent(new WorldPosition(1, 1)));
        Assert.Throws<InvalidOperationException>(() => world.UnloadChunk(chunk));
        ecs.Remove<WorldPositionComponent>(entity);
        Assert.True(world.UnloadChunk(chunk));
    }
}
