using Engine.ECS.Entities;

namespace Engine.Worlds.Spatial;

public sealed class SpatialEntityManager : IDisposable
{
    private readonly World _world;
    private readonly Engine.ECS.World _ecsWorld;
    private readonly SpatialIndex _index;
    private bool _disposed;
    private bool _initialized;
    private ulong _positionVersion;
    private ulong _restoreVersion;
    private ulong _indexVersion;
    public SpatialEntityManager(
        World world,
        Engine.ECS.World ecsWorld)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(ecsWorld);

        _world = world;
        _ecsWorld = ecsWorld;
        _index = world.RawSpatialIndex;
        _ecsWorld.EntityDestroyed += OnEntityDestroyed;
    }

    public EntityId CreateEntity(
        WorldPosition position)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var entity =
            _ecsWorld.CreateEntity();

        try
        {
            SetPosition(
                entity,
                position);

            return entity;
        }
        catch
        {
            _ecsWorld.DestroyEntity(entity);
            throw;
        }
    }

    public bool DestroyEntity(
        EntityId entity)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!_ecsWorld.Exists(entity))
        {
            return false;
        }

        // The ECS destruction event removes the index entry; other writes
        // are reconciled on the next spatial access.
        return _ecsWorld.DestroyEntity(entity);
    }

    public bool Contains(
        EntityId entity)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _ecsWorld.Has<WorldPositionComponent>(
            entity);
    }

    public WorldPosition GetPosition(
        EntityId entity)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        EnsureEntityExists(entity);

        if (!_ecsWorld.Has<WorldPositionComponent>(
                entity))
        {
            throw new KeyNotFoundException(
                $"Entity {entity.Index} does not have a world position.");
        }

        return _ecsWorld
            .GetReadOnly<WorldPositionComponent>(entity)
            .Position;
    }

    public void SetPosition(EntityId entity, WorldPosition position)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        EnsureEntityExists(entity);
        SynchronizeIndex();

        if (_ecsWorld.Has<WorldPositionComponent>(entity))
        {
            if (_ecsWorld.GetReadOnly<WorldPositionComponent>(entity).Position != position)
            {
                _ecsWorld.Get<WorldPositionComponent>(entity).Position = position;
            }
        }
        else
        {
            _ecsWorld.Add(entity, new WorldPositionComponent(position));
        }

        _index.SetSingleChunk(entity, _world.GetChunkPosition(position));
        RecordVersions();
    }

    public bool RemovePosition(EntityId entity)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        EnsureEntityExists(entity);
        SynchronizeIndex();

        var removed = _ecsWorld.Remove<WorldPositionComponent>(entity);
        _index.RemoveEntity(entity);
        RecordVersions();
        return removed;
    }

    /// <summary>
    /// Reconciles direct ECS writes, restores and raw index edits at a safe access boundary.
    /// Does not clear ECS dirty tracking.
    /// </summary>
    public void SynchronizeIndex()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!_initialized ||
            _positionVersion != _ecsWorld.GetWriteAccessVersion<WorldPositionComponent>() ||
            _restoreVersion != _ecsWorld.StateRestoreVersion ||
            _indexVersion != _index.MutationVersion)
        {
            RebuildIndex();
        }
    }

    /// <summary>
    /// Forces a rebuild from authoritative ECS positions, including after
    /// deliberate low-level index mutations.
    /// </summary>
    public void RebuildIndex()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _initialized = false;
        // Validate ECS access before clearing the derived index.
        var positions = _ecsWorld.QueryReadOnly<WorldPositionComponent>();
        _index.Clear();
        foreach (var item in positions)
        {
            _index.Add(item.Entity, _world.GetChunkPosition(item.Component.Position));
        }
        RecordVersions();
    }

    private void RecordVersions()
    {
        _positionVersion = _ecsWorld.GetWriteAccessVersion<WorldPositionComponent>();
        _restoreVersion = _ecsWorld.StateRestoreVersion;
        _indexVersion = _index.MutationVersion;
        _initialized = true;
    }

    private void EnsureEntityExists(
        EntityId entity)
    {
        if (!_ecsWorld.Exists(entity))
        {
            throw new InvalidOperationException(
                $"Entity {entity.Index} does not exist.");
        }
    }

    private void OnEntityDestroyed(
    EntityId entity)
    {
        _index.RemoveEntity(entity);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _ecsWorld.EntityDestroyed -= OnEntityDestroyed;
        _disposed = true;
    }
}