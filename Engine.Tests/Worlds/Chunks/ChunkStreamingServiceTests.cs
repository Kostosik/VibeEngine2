using Engine.Jobs.Scheduling;
using Engine.Worlds;
using Engine.Worlds.Chunks;
using Engine.Worlds.Spatial;
using Engine.Worlds.Tiles;

namespace Engine.Tests.Worlds.Chunks;

public sealed class ChunkStreamingServiceTests
{
    [Fact]
    public void FlushLoads_AppliesLatestInterest()
    {
        using var ecsWorld = new Engine.ECS.World();

        using var world = new World(
            new ChunkSize(4, 4),
            ecsWorld);

        using var scheduler = new JobScheduler(1);

        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();

        var service = new ChunkStreamingService(
            world,
            new ChunkStreamingPolicy(0, 0),
            new BlockingChunkLoader(started, release),
            scheduler);

        var position = new ChunkPosition(0, 0);

        service.Update(new[]
        {
        new ChunkStreamingInterest(position)
    });

        try
        {
            Assert.True(
                started.Wait(TimeSpan.FromSeconds(5)));

            var policy = new ChunkInterestPolicy(
                residency: new ChunkInterestRange(0),
                simulation: ChunkInterestRange.Disabled,
                presentation: ChunkInterestRange.Disabled);

            service.Update(new[]
            {
            new ChunkStreamingInterest(
                position,
                policy)
        });

            Assert.Equal(
                ChunkResidencyState.Loading,
                world.Chunks.Get(position).Lifecycle.Residency);
        }
        finally
        {
            release.Set();
        }

        service.FlushLoads();

        var lifecycle =
            world.Chunks.Get(position).Lifecycle;

        Assert.Equal(
            ChunkResidencyState.Loaded,
            lifecycle.Residency);

        Assert.Equal(
            ChunkSimulationState.Suspended,
            lifecycle.Simulation);

        Assert.Equal(
            ChunkPresentationState.Irrelevant,
            lifecycle.Presentation);

        Assert.Equal(0, service.PendingLoadCount);
    }

    [Fact]
    public void Update_MovingSource_PreservesOtherSourceChunks()
    {
        using var ecsWorld = new Engine.ECS.World();

        using var world = new World(
            new ChunkSize(4, 4),
            ecsWorld);

        using var scheduler = new JobScheduler(1);

        var service = new ChunkStreamingService(
            world,
            new ChunkStreamingPolicy(0, 0),
            new TestChunkLoader(),
            scheduler);

        var first = new ChunkPosition(0, 0);
        var second = new ChunkPosition(10, 0);
        var moved = new ChunkPosition(1, 0);

        service.Update(new[]
        {
        new ChunkStreamingInterest(first),
        new ChunkStreamingInterest(second)
    });

        service.FlushLoads();

        var secondChunk = world.Chunks.Get(second).Chunk;

        Assert.NotNull(secondChunk);

        service.Update(new[]
        {
        new ChunkStreamingInterest(moved),
        new ChunkStreamingInterest(second)
    });

        service.FlushLoads();

        Assert.Equal(
            ChunkResidencyState.Unloaded,
            world.Chunks.Get(first).Lifecycle.Residency);

        Assert.Equal(
            ChunkResidencyState.Loaded,
            world.Chunks.Get(moved).Lifecycle.Residency);

        Assert.Equal(
            ChunkResidencyState.Loaded,
            world.Chunks.Get(second).Lifecycle.Residency);

        Assert.Same(
            secondChunk,
            world.Chunks.Get(second).Chunk);
    }

    [Fact]
    public void Update_PinnedChunk_RemainsLoadedWithoutActivity()
    {
        using var ecsWorld = new Engine.ECS.World();

        using var world = new World(
            new ChunkSize(4, 4),
            ecsWorld);

        using var scheduler = new JobScheduler(1);

        var service = new ChunkStreamingService(
            world,
            new ChunkStreamingPolicy(0, 0),
            new TestChunkLoader(),
            scheduler);

        var position = new ChunkPosition(10, 20);

        service.Update(
            Array.Empty<ChunkStreamingInterest>(),
            new[] { position });

        service.FlushLoads();

        var lifecycle =
            world.Chunks.Get(position).Lifecycle;

        Assert.Equal(
            ChunkResidencyState.Loaded,
            lifecycle.Residency);

        Assert.Equal(
            ChunkSimulationState.Suspended,
            lifecycle.Simulation);

        Assert.Equal(
            ChunkPresentationState.Irrelevant,
            lifecycle.Presentation);

        service.Update(
            Array.Empty<ChunkStreamingInterest>());

        Assert.Equal(
            ChunkResidencyState.Unloaded,
            lifecycle.Residency);
    }

    [Fact]
    public void Update_Hysteresis_RetainsLoadedChunk()
    {
        using var ecsWorld = new Engine.ECS.World();

        using var world = new World(
            new ChunkSize(4, 4),
            ecsWorld);

        using var scheduler = new JobScheduler(1);

        var service = new ChunkStreamingService(
            world,
            new ChunkStreamingPolicy(0, 0),
            new TestChunkLoader(),
            scheduler);

        var policy = new ChunkInterestPolicy(
            residency: new ChunkInterestRange(0, 1),
            simulation: ChunkInterestRange.Disabled,
            presentation: ChunkInterestRange.Disabled);

        var position = new ChunkPosition(0, 0);

        service.Update(
            new ChunkStreamingInterest(
                position,
                policy));

        service.FlushLoads();

        var originalChunk =
            world.Chunks.Get(position).Chunk;

        Assert.NotNull(originalChunk);

        service.Update(
            new ChunkStreamingInterest(
                new ChunkPosition(1, 0),
                policy));

        service.FlushLoads();

        Assert.Equal(
            ChunkResidencyState.Loaded,
            world.Chunks.Get(position).Lifecycle.Residency);

        Assert.Same(
            originalChunk,
            world.Chunks.Get(position).Chunk);

        service.Update(
            new ChunkStreamingInterest(
                new ChunkPosition(2, 0),
                policy));

        service.FlushLoads();

        Assert.Equal(
            ChunkResidencyState.Unloaded,
            world.Chunks.Get(position).Lifecycle.Residency);
    }

    [Fact]
    public void FlushLoads_WhenWorldIsDisposedDuringLoad_DiscardsCompletedLoad()
    {
        using var ecsWorld = new Engine.ECS.World();

        var world = new World(
            new ChunkSize(4, 4),
            ecsWorld);

        using var scheduler = new JobScheduler(workerCount: 1);
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();

        var service = new ChunkStreamingService(
            world,
            new ChunkStreamingPolicy(0, 0),
            new BlockingChunkLoader(started, release),
            scheduler);

        var position = new ChunkPosition(1, 2);

        service.Update(new ChunkStreamingInterest(position));

        try
        {
            Assert.True(started.Wait(TimeSpan.FromSeconds(5)));
            world.Dispose();
        }
        finally
        {
            release.Set();
        }

        service.FlushLoads();

        Assert.Equal(0, service.PendingLoadCount);
        Assert.False(world.Chunks.TryGet(position, out _));
    }

    [Fact]
    public void FlushLoads_WhenLoaderThrows_CleansUpFailedLoad()
    {
        using var ecsWorld = new Engine.ECS.World();
        using var scheduler = new JobScheduler(workerCount: 1);

        var world = new World(new ChunkSize(4, 4), ecsWorld);

        var service = new ChunkStreamingService(
            world,
            new ChunkStreamingPolicy(0, 0),
            new ThrowingChunkLoader(),
            scheduler);

        var position = new ChunkPosition(1, 2);

        service.Update(new ChunkStreamingInterest(position));

        Assert.Throws<InvalidOperationException>(
            () => service.FlushLoads());

        Assert.Equal(0, service.PendingLoadCount);
        Assert.False(world.Chunks.TryGet(position, out _));
    }

    private sealed class ThrowingChunkLoader : IChunkLoader
    {
        public ChunkData Load(ChunkPosition position, ChunkSize size)
        {
            throw new InvalidOperationException("Simulated load failure.");
        }
    }

    private sealed class BlockingChunkLoader : IChunkLoader
    {
        private readonly ManualResetEventSlim _started;
        private readonly ManualResetEventSlim _release;

        public BlockingChunkLoader(
            ManualResetEventSlim started,
            ManualResetEventSlim release)
        {
            _started = started;
            _release = release;
        }

        public ChunkData Load(ChunkPosition position, ChunkSize size)
        {
            _started.Set();

            if (!_release.Wait(TimeSpan.FromSeconds(10)))
            {
                throw new TimeoutException("Chunk load was not released.");
            }

            return new ChunkData(new TileStorage(size));
        }
    }

    [Fact]
    public void MovingOutsidePreloadRadius_UnloadsAndRestoresChunkFromPersistence()
    {
        using var ecsWorld =
            new Engine.ECS.World();

        var world =
            new World(
                new ChunkSize(
                    4,
                    4),
                ecsWorld);

        using var scheduler =
            new JobScheduler(
                workerCount: 2);

        var service =
            new ChunkStreamingService(
                world,
                new ChunkStreamingPolicy(
                    preloadRadius: 0,
                    presentationRadius: 0),
                new TestChunkLoader(),
                scheduler);

        var first =
            new ChunkPosition(
                0,
                0);

        var second =
            new ChunkPosition(
                10,
                0);

        service.Update(
            new ChunkStreamingInterest(
                first));

        service.FlushLoads();

        service.Update(
            new ChunkStreamingInterest(
                first));

        var chunk =
            world.Chunks.Get(
                first)
            .Chunk;

        Assert.NotNull(
            chunk);

        chunk.Tiles.Set(
            new LocalPosition(
                1,
                1),
            new Tile(
                777));

        service.Update(
            new ChunkStreamingInterest(
                second));

        Assert.Equal(
            ChunkResidencyState.Unloaded,
            world.Chunks
                .Get(first)
                .Lifecycle
                .Residency);

        Assert.True(
            world.ChunkPersistence.TryLoad(
                first,
                out var persisted));

        Assert.NotNull(
            persisted);

        Assert.Equal(
            777u,
            persisted!
                .Tiles[
                    1 + 1 * 4]
                .Value);

        service.FlushLoads();

        service.Update(
            new ChunkStreamingInterest(
                first));

        service.FlushLoads();

        service.Update(
            new ChunkStreamingInterest(
                first));

        var restored =
            world.Chunks
                .Get(first)
                .Chunk;

        Assert.NotNull(
            restored);

        Assert.Equal(
            777u,
            restored!
                .Tiles
                .Get(
                    new LocalPosition(
                        1,
                        1))
                .Value);
    }

    [Fact]
    public void Update_LoadsRequiredChunksWithoutChangingSimulationPolicy()
    {
        using var ecsWorld =
            new Engine.ECS.World();

        var world =
            new World(
                new ChunkSize(
                    32,
                    32),
                ecsWorld);

        using var scheduler =
            new JobScheduler(
                workerCount: 2);

        var service =
            new ChunkStreamingService(
                world,
                new ChunkStreamingPolicy(
                    preloadRadius: 1,
                    presentationRadius: 0),
                new TestChunkLoader(),
                scheduler);

        var center =
            new ChunkPosition(
                10,
                20);

        var request =
            service.Update(
                new ChunkStreamingInterest(
                    center));

        Assert.Equal(
            9,
            request.ResidentChunks.Count);

        Assert.Equal(
            9,
            service.PendingLoadCount);

        service.FlushLoads();

        service.Update(
            new ChunkStreamingInterest(
                center));

        Assert.Equal(
            9,
            world.ChunkCount);

        Assert.Equal(
            9,
            world.Chunks.LoadedCount);

        var centerRecord =
            world.Chunks.Get(
                center);

        Assert.Equal(
            ChunkResidencyState.Loaded,
            centerRecord.Lifecycle.Residency);

        Assert.Equal(
            ChunkSimulationState.Simulating,
            centerRecord.Lifecycle.Simulation);

        Assert.Equal(
            ChunkPresentationState.Relevant,
            centerRecord.Lifecycle.Presentation);

        var remotePosition =
            new ChunkPosition(
                11,
                20);

        var remoteRecord =
            world.Chunks.Get(
                remotePosition);

        Assert.Equal(
            ChunkPresentationState.Irrelevant,
            remoteRecord.Lifecycle.Presentation);

        Assert.Equal(
            ChunkSimulationState.Simulating,
            remoteRecord.Lifecycle.Simulation);
    }
}