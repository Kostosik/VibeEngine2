
using Engine.Core.Math;
using Engine.ECS;
using Engine.ECS.Components;
using Engine.ECS.Entities;
using Engine.Physics.BroadPhase;
using Engine.Physics.Components;

namespace Engine.Physics.Queries;

internal sealed class PhysicsQuerySpatialIndex2D
{
    private readonly World _world;
    private const int CellSizeRaw = 2 * 65536;
    private const int MaxCells = 4096;

    private readonly List<PhysicsColliderProxy> _allProxies = new();
    private readonly List<PhysicsColliderProxy> _largeProxies = new();

    private readonly Dictionary<GridCell, List<PhysicsColliderProxy>>
        _cells = new();

    private readonly Stack<List<PhysicsColliderProxy>>
        _cellListPool = new();

    private readonly List<PhysicsColliderProxy>
        _candidates = new();

    private readonly HashSet<EntityId>
        _candidateEntities = new();

    private ulong _restoreVersion;
    private ulong _colliderVersion;
    private ulong _transformVersion;
    private bool _initialized;

    public PhysicsQuerySpatialIndex2D(World world)
    {
        ArgumentNullException.ThrowIfNull(world);
        _world = world;
    }

    public List<PhysicsColliderProxy> QueryBounds(
        FixedBounds2 bounds)
    {
        EnsureUpToDate();

        _candidates.Clear();
        _candidateEntities.Clear();

        var minimum = ToCell(bounds.Min);
        var maximum = ToCell(bounds.Max);

        if (CellCount(minimum, maximum) > MaxCells)
        {
            foreach (var proxy in _allProxies)
            {
                if (proxy.Bounds.Intersects(bounds))
                    _candidates.Add(proxy);
            }
            return _candidates;
        }

        foreach (var proxy in _largeProxies)
        {
            if (proxy.Bounds.Intersects(bounds))
                _candidates.Add(proxy);
        }

        for (var x = minimum.X; x <= maximum.X; x++)
        {
            for (var y = minimum.Y; y <= maximum.Y; y++)
            {
                var cell = new GridCell(x, y);

                if (!_cells.TryGetValue(cell, out var colliders))
                {
                    continue;
                }

                foreach (var collider in colliders)
                {
                    if (_candidateEntities.Add(collider.Entity))
                    {
                        _candidates.Add(collider);
                    }
                }
            }
        }

        return _candidates;
    }

    private void EnsureUpToDate()
    {
        var colliderVersion =
            _world.GetWriteAccessVersion<Collider2D>();

        var transformVersion =
            _world.GetWriteAccessVersion<WorldTransform2D>();

        if (_initialized &&
            _restoreVersion == _world.StateRestoreVersion &&
            colliderVersion == _colliderVersion &&
            transformVersion == _transformVersion)
        {
            return;
        }

        Rebuild();

        _colliderVersion =
            _world.GetWriteAccessVersion<Collider2D>();

        _transformVersion =
            _world.GetWriteAccessVersion<WorldTransform2D>();

        _restoreVersion = _world.StateRestoreVersion;
        _initialized = true;
    }

    private void Rebuild()
    {
        foreach (var colliders in _cells.Values)
        {
            colliders.Clear();
            _cellListPool.Push(colliders);
        }

        _cells.Clear();
        _allProxies.Clear();
        _largeProxies.Clear();

        foreach (var item in _world.QueryReadOnly<Collider2D>())
        {
            var collider = item.Component;

            if (!collider.Enabled)
            {
                continue;
            }

            var entity = item.Entity;

            if (!_world.Has<WorldTransform2D>(entity))
            {
                continue;
            }

            ref readonly var transform =
                ref _world.GetReadOnly<WorldTransform2D>(entity);

            if (PhysicsColliderProxy.TryCreate(
                    entity,
                    collider,
                    transform,
                    out var proxy))
            {
                Insert(proxy);
            }
        }
    }

    private void Insert(PhysicsColliderProxy collider)
    {
        var minimum = ToCell(collider.Bounds.Min);
        var maximum = ToCell(collider.Bounds.Max);
        _allProxies.Add(collider);
        if (CellCount(minimum, maximum) > MaxCells)
        {
            _largeProxies.Add(collider);
            return;
        }

        for (var x = minimum.X; x <= maximum.X; x++)
        {
            for (var y = minimum.Y; y <= maximum.Y; y++)
            {
                var cell = new GridCell(x, y);

                if (!_cells.TryGetValue(cell, out var colliders))
                {
                    colliders = _cellListPool.Count > 0
                        ? _cellListPool.Pop()
                        : new List<PhysicsColliderProxy>();

                    colliders.Clear();
                    _cells.Add(cell, colliders);
                }

                colliders.Add(collider);
            }
        }
    }

    private static long CellCount(GridCell minimum, GridCell maximum) =>
        ((long)maximum.X - minimum.X + 1) * ((long)maximum.Y - minimum.Y + 1);

    private static GridCell ToCell(FixedVector2 position) =>
        new(ToCellCoordinate(position.X), ToCellCoordinate(position.Y));

    private static int ToCellCoordinate(Fixed32 coordinate)
    {
        // Preserve the centered grid without overflowing at Fixed32 limits.
        var shifted = (long)coordinate.RawValue + CellSizeRaw / 2;
        var quotient = shifted / CellSizeRaw;
        if (shifted % CellSizeRaw < 0)
            quotient--;
        return (int)quotient;
    }

    private readonly record struct GridCell(int X, int Y);
}
