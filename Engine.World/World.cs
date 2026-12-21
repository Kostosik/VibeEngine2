using Engine.Core.Determinism;
using Engine.ECS.Entities;
using Engine.Worlds.Chunks;
using Engine.Worlds.Persistence;
using Engine.Worlds.Spatial;
using Engine.Worlds.Tiles;

namespace Engine.Worlds;

public sealed class World :
    IDeterministicState, IDisposable
{
    private bool _disposed;
    private readonly ChunkRegistry _chunks =
        new();
    private readonly IChunkPersistence _chunkPersistence;
    public IChunkPersistence ChunkPersistence =>
    _chunkPersistence;

    private readonly Engine.ECS.World _ecsWorld;
    public Engine.ECS.World EcsWorld =>
    _ecsWorld;

    internal void RestoreChunk(
       Persistence.ChunkSaveState state)
    {
        EnsureNotDisposed();

        ArgumentNullException.ThrowIfNull(
            state);

        if (state.Residency ==
            ChunkResidencyState.Unloaded)
        {
            _chunks.RegisterUnloaded(
                state.Position);

            try
            {
                _chunkPersistence.Save(
                    state);
            }
            catch
            {
                _chunks.Remove(
                    state.Position);

                throw;
            }

            return;
        }

        var expectedTileCount =
            checked(
                ChunkSize.Width *
                ChunkSize.Height);

        if (state.Tiles.Length !=
            expectedTileCount)
        {
            throw new InvalidDataException(
                $"Chunk '{state.Position}' contains " +
                $"'{state.Tiles.Length}' tiles, expected " +
                $"'{expectedTileCount}'.");
        }

        var record =
    _chunks.RegisterUnloaded(
        state.Position);

        record.Lifecycle.BeginLoading();

        var chunk =
            new Chunk(
                state.Position,
                ChunkSize);

        state.Tiles
            .AsSpan()
            .CopyTo(
                chunk.Tiles.AsSpan());

        var attached =
            false;

        try
        {
            record.Attach(
                chunk);

            attached =
                true;

            record.Lifecycle.SetSimulation(
                state.Simulation);

            record.Lifecycle.SetPresentation(
                state.Presentation);
        }
        catch
        {
            if (attached)
            {
                record.Lifecycle.SetSimulation(
                    ChunkSimulationState.Suspended);

                record.Lifecycle.BeginUnloading();

                record.Detach();
            }
            else
            {
                chunk.Dispose();

                _chunks.Remove(
                    state.Position);
            }

            throw;
        }
    }
    public IEnumerable<Chunk> GetChunks() =>
        _chunks.LoadedChunks;
    public IEnumerable<ChunkRecord> GetChunkRecords()
    {
        return _chunks.Records;
    }
    internal SpatialIndex RawSpatialIndex { get; }

    public SpatialIndex SpatialIndex
    {
        get
        {
            EnsureNotDisposed();
            SpatialEntities.SynchronizeIndex();
            return RawSpatialIndex;
        }
    }

    public SpatialEntityManager SpatialEntities { get; }

    public ChunkRegistry Chunks =>
        _chunks;

    public World(
        ChunkSize chunkSize,
        Engine.ECS.World ecsWorld,
        IChunkPersistence? chunkPersistence = null)
    {
        ArgumentNullException.ThrowIfNull(
            ecsWorld);

        ChunkSize =
            chunkSize;

        _ecsWorld =
            ecsWorld;
        _chunkPersistence =
    chunkPersistence ??
    new MemoryChunkPersistence();

        RawSpatialIndex =
            new SpatialIndex();

        SpatialEntities =
            new SpatialEntityManager(
                this,
                _ecsWorld);
    }

    public ChunkSize ChunkSize { get; }

    public int ChunkCount =>
        _chunks.LoadedCount;

    public Chunk CreateChunk(
        ChunkPosition position)
    {
        EnsureNotDisposed();
        if (_chunks.TryGet(
                position,
                out _))
        {
            throw new InvalidOperationException(
                $"Chunk '{position}' already exists.");
        }

        var chunk =
            new Chunk(
                position,
                ChunkSize);

        _chunks.Register(
            position,
            chunk);

        return chunk;
    }

    public bool TryGetChunk(
        ChunkPosition position,
        out Chunk? chunk)
    {
        return _chunks.TryGetLoaded(
            position,
            out chunk);
    }

    public Chunk GetOrCreateChunk(
        ChunkPosition position)
    {
        if (_chunks.TryGetLoaded(
                position,
                out var existing))
        {
            return existing;
        }

        if (_chunks.TryGet(
                position,
                out _))
        {
            throw new InvalidOperationException(
                $"Chunk '{position}' is registered but is not loaded.");
        }

        return CreateChunk(
            position);
    }

    public bool RemoveChunk(ChunkPosition position) =>
        RemoveChunkCore(position, replacingWorld: false);

    internal bool RemoveChunkForRestore(ChunkPosition position) =>
        RemoveChunkCore(position, replacingWorld: true);

    private bool RemoveChunkCore(ChunkPosition position, bool replacingWorld)
    {
        EnsureNotDisposed();

        if (!_chunks.TryGet(position, out var record))
        {
            return false;
        }

        var chunk = record.Chunk;
        var residency = record.Lifecycle.Residency;

        if (chunk is not null)
        {
            if (residency != ChunkResidencyState.Loaded)
            {
                throw new InvalidOperationException(
                    $"Chunk '{position}' cannot be removed while its residency state is '{residency}'.");
            }

            if (record.Lifecycle.Simulation !=
                ChunkSimulationState.Suspended)
            {
                throw new InvalidOperationException(
                    $"Chunk '{position}' cannot be removed while simulation is active.");
            }

            if (!replacingWorld && !SpatialIndex.GetEntities(position).IsEmpty)
            {
                throw new InvalidOperationException(
                    $"Chunk '{position}' cannot be removed while it contains indexed entities.");
            }
        }
        else if (residency != ChunkResidencyState.Unloaded)
        {
            throw new InvalidOperationException(
                $"Chunk '{position}' cannot be removed while its residency state is '{residency}'.");
        }

        // Сначала удаляем сохранённые данные.
        // Если хранилище выбросит исключение,
        // запись и сам загруженный чанк останутся на месте.
        _chunkPersistence.Remove(position);

        if (chunk is not null)
        {
            record.Lifecycle.BeginUnloading();
            record.Detach();
        }

        return _chunks.Remove(position);
    }

    public bool UnloadChunk(
        ChunkPosition position)
    {
        EnsureNotDisposed();
        if (!_chunks.TryGet(
                position,
                out var record))
        {
            return false;
        }

        if (record.Chunk is null)
        {
            return false;
        }

        if (!SpatialIndex
                .GetEntities(position)
                .IsEmpty)
        {
            throw new InvalidOperationException(
                $"Chunk '{position}' cannot be unloaded while it contains indexed entities.");
        }

        var state =
            Persistence.WorldPersistence.CaptureChunk(
                this,
                record);

        var simulation =
            ChunkSimulationState.Suspended;

        var presentation =
            record.Lifecycle.Presentation;

        // Сначала сохраняем данные. При исключении
        // состояние загруженного чанка не меняется.
        _chunkPersistence.Save(
            new ChunkSaveState(
                state.Position,
                ChunkResidencyState.Unloaded,
                simulation,
                presentation,
                state.Tiles));

        // Только после успешного сохранения начинаем выгрузку.
        if (record.Lifecycle.Simulation !=
            ChunkSimulationState.Suspended)
        {
            record.Lifecycle.SetSimulation(
                ChunkSimulationState.Suspended);
        }

        record.Lifecycle.BeginUnloading();
        record.Detach();

        return true;
    }

    public ChunkPosition GetChunkPosition(
        WorldPosition position)
    {
        return new ChunkPosition(
            FloorDivide(
                position.X,
                ChunkSize.Width),
            FloorDivide(
                position.Y,
                ChunkSize.Height));
    }

    public LocalPosition GetLocalPosition(
        WorldPosition position)
    {
        return new LocalPosition(
            FloorModulo(
                position.X,
                ChunkSize.Width),
            FloorModulo(
                position.Y,
                ChunkSize.Height));
    }

    public WorldPosition ToWorldPosition(
        ChunkPosition chunkPosition,
        LocalPosition localPosition)
    {
        ValidateLocalPosition(
            localPosition);

        return new WorldPosition(
            checked((int)(
                (long)chunkPosition.X *
                ChunkSize.Width +
                localPosition.X)),

            checked((int)(
                (long)chunkPosition.Y *
                ChunkSize.Height +
                localPosition.Y)));
    }

    public SpatialQuery<T> Query<T>(
        ChunkPosition chunk)
        where T : struct
    {
        return new SpatialQuery<T>(
            _ecsWorld,
            SpatialIndex.GetEntities(
                chunk));
    }

    public SpatialReadOnlyQuery<T> QueryReadOnly<T>(ChunkPosition chunk)
        where T : struct
    {
        return new SpatialReadOnlyQuery<T>(_ecsWorld, SpatialIndex.GetEntities(chunk));
    }

    /// <summary>Returns a snapshot of entity IDs at positions inside inclusive bounds.</summary>
    public EntityId[] QueryArea(WorldPosition minimum, WorldPosition maximum)
    {
        if (minimum.X > maximum.X || minimum.Y > maximum.Y)
            throw new ArgumentException("Minimum must not exceed maximum.", nameof(minimum));

        return QueryPositions(minimum, maximum, null, 0);
    }

    /// <summary>Returns a snapshot of entity IDs within the inclusive integer radius.</summary>
    public EntityId[] QueryRadius(WorldPosition center, int radius)
    {
        if (radius < 0)
            throw new ArgumentOutOfRangeException(nameof(radius));

        var min = new WorldPosition(
            (int)Math.Max(int.MinValue, (long)center.X - radius),
            (int)Math.Max(int.MinValue, (long)center.Y - radius));
        var max = new WorldPosition(
            (int)Math.Min(int.MaxValue, (long)center.X + radius),
            (int)Math.Min(int.MaxValue, (long)center.Y + radius));
        return QueryPositions(min, max, center, radius);
    }

    private EntityId[] QueryPositions(
        WorldPosition min, WorldPosition max, WorldPosition? center, int radius)
    {
        var candidates = new List<EntityId>();
        SpatialIndex.CollectCandidates(GetChunkPosition(min), GetChunkPosition(max), candidates);
        var result = new HashSet<EntityId>();
        foreach (var entity in candidates)
        {
            if (!_ecsWorld.Has<WorldPositionComponent>(entity))
                continue;

            var position = _ecsWorld.GetReadOnly<WorldPositionComponent>(entity).Position;
            if (position.X < min.X || position.X > max.X ||
                position.Y < min.Y || position.Y > max.Y)
                continue;

            if (center is { } origin)
            {
                // After bounding-box filtering, both deltas fit in the radius.
                // Sum fits in Int64 even at int.MaxValue radius.
                long dx = (long)position.X - origin.X;
                long dy = (long)position.Y - origin.Y;
                if (dx * dx + dy * dy > (long)radius * radius)
                    continue;
            }

            result.Add(entity);
        }
        return result.ToArray();
    }

    public bool TryGetNeighbor(
        ChunkPosition position,
        int offsetX,
        int offsetY,
        out Chunk? neighbor)
    {
        var neighborPosition =
            new ChunkPosition(
                checked(position.X + offsetX),
                checked(position.Y + offsetY));

        return TryGetChunk(
            neighborPosition,
            out neighbor);
    }

    private void ValidateLocalPosition(
        LocalPosition position)
    {
        if (position.X < 0 ||
            position.X >= ChunkSize.Width)
        {
            throw new ArgumentOutOfRangeException(
                nameof(position));
        }

        if (position.Y < 0 ||
            position.Y >= ChunkSize.Height)
        {
            throw new ArgumentOutOfRangeException(
                nameof(position));
        }
    }

    private static int FloorDivide(
        int value,
        int divisor)
    {
        var quotient =
            value / divisor;

        var remainder =
            value % divisor;

        if (remainder != 0 &&
            value < 0)
        {
            quotient--;
        }

        return quotient;
    }

    private static int FloorModulo(
        int value,
        int divisor)
    {
        var remainder =
            value % divisor;

        if (remainder < 0)
        {
            remainder += divisor;
        }

        return remainder;
    }

    public void AddToHash(
    ref DeterministicStateHasher hasher)
    {
        EnsureNotDisposed();
        hasher.AddInt32(ChunkSize.Width);
        hasher.AddInt32(ChunkSize.Height);

        // Порядок словаря не должен влиять на hash.
        var records =
            _chunks.Records
                .OrderBy(
                    record =>
                        record.Lifecycle.Position.X)
                .ThenBy(
                    record =>
                        record.Lifecycle.Position.Y)
                .ToArray();

        hasher.AddInt32(
            records.Length);

        foreach (var record in records)
        {
            var lifecycle =
                record.Lifecycle;

            var position =
                lifecycle.Position;

            if (lifecycle.Residency !=
                    ChunkResidencyState.Loaded &&
                lifecycle.Residency !=
                    ChunkResidencyState.Unloaded)
            {
                throw new InvalidOperationException(
                    $"Chunk '{position}' cannot be hashed " +
                    $"while its residency is '{lifecycle.Residency}'.");
            }

            hasher.AddInt32(position.X);
            hasher.AddInt32(position.Y);

            // Симуляция влияет на детерминированное состояние.
            // Presentation и Residency намеренно не хешируем.
            hasher.AddInt32(
                (int)lifecycle.Simulation);

            if (lifecycle.Residency ==
                ChunkResidencyState.Loaded)
            {
                if (record.Chunk is null)
                {
                    throw new InvalidOperationException(
                        $"Loaded chunk '{position}' has no runtime data.");
                }

                AddTilesToHash(
                    ref hasher,
                    record.Chunk.Tiles.AsReadOnlySpan());
            }
            else
            {
                if (record.Chunk is not null)
                {
                    throw new InvalidOperationException(
                        $"Unloaded chunk '{position}' still has runtime data.");
                }

                if (!_chunkPersistence.TryLoad(
                        position,
                        out var persisted) ||
                    persisted is null)
                {
                    throw new InvalidOperationException(
                        $"Unloaded chunk '{position}' has no persisted state.");
                }

                if (persisted.Position != position)
                {
                    throw new InvalidOperationException(
                        $"Persisted chunk position does not match '{position}'.");
                }

                AddTilesToHash(
                    ref hasher,
                    persisted.Tiles);
            }
        }
    }

    private void AddTilesToHash(
        ref DeterministicStateHasher hasher,
        ReadOnlySpan<Tile> tiles)
    {
        var expectedTileCount =
            checked(
                ChunkSize.Width *
                ChunkSize.Height);

        if (tiles.Length != expectedTileCount)
        {
            throw new InvalidOperationException(
                $"Chunk contains '{tiles.Length}' tiles, " +
                $"expected '{expectedTileCount}'.");
        }

        hasher.AddInt32(
            tiles.Length);

        foreach (var tile in tiles)
        {
            hasher.AddUInt32(
                tile.Value);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        // Сначала удаляем пространственные ссылки,
        // иначе снятие чанков может быть запрещено.
        RawSpatialIndex.Clear();

        foreach (var record in
                 _chunks.Records.ToArray())
        {
            var lifecycle =
                record.Lifecycle;

            var position =
                lifecycle.Position;

            switch (lifecycle.Residency)
            {
                case ChunkResidencyState.Loaded:
                    if (record.Chunk is null)
                    {
                        throw new InvalidOperationException(
                            $"Loaded chunk '{position}' has no runtime data.");
                    }

                    if (lifecycle.Simulation !=
                        ChunkSimulationState.Suspended)
                    {
                        lifecycle.SetSimulation(
                            ChunkSimulationState.Suspended);
                    }

                    lifecycle.BeginUnloading();
                    record.Detach();
                    break;

                case ChunkResidencyState.Unloading:
                    if (record.Chunk is not null)
                    {
                        record.Detach();
                    }
                    else
                    {
                        lifecycle.CompleteUnloading();
                    }

                    break;

                case ChunkResidencyState.Loading:
                    if (record.Chunk is not null)
                    {
                        throw new InvalidOperationException(
                            $"Loading chunk '{position}' unexpectedly has runtime data.");
                    }

                    lifecycle.CancelLoading();
                    break;

                case ChunkResidencyState.Unloaded:
                    if (record.Chunk is not null)
                    {
                        throw new InvalidOperationException(
                            $"Unloaded chunk '{position}' unexpectedly has runtime data.");
                    }

                    break;

                default:
                    throw new InvalidOperationException(
                        $"Chunk '{position}' has unsupported residency state.");
            }

            // Удаляем запись из реестра напрямую.
            // Не вызываем World.RemoveChunk(): он удаляет данные
            // из IChunkPersistence, которые могут пережить World.
            _chunks.Remove(position);
        }
        SpatialEntities.Dispose();
        _disposed = true;
    }

    private void EnsureNotDisposed()
    {
        ObjectDisposedException.ThrowIf(
            _disposed,
            this);
    }
}