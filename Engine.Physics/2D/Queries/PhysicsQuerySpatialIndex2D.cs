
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

    private readonly Dictionary<EntityId, Entry> _entries = new();
    private readonly List<Entry> _largeProxies = new();
    private readonly List<Entry> _staleEntries = new();
    private readonly List<Entry> _scanOrder = new();

    private readonly Dictionary<GridCell, List<Entry>> _cells = new();
    private readonly Stack<List<Entry>> _cellListPool = new();

    private readonly List<PhysicsColliderProxy>
        _candidates = new();

    private readonly HashSet<EntityId>
        _candidateEntities = new();

    private ulong _restoreVersion;
    private ulong _colliderVersion;
    private ulong _transformVersion;
    private bool _initialized;
    private ulong _refreshEpoch;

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
            foreach (var entry in _scanOrder)
            {
                if (entry.Proxy.Bounds.Intersects(bounds))
                    _candidates.Add(entry.Proxy);
            }
            return _candidates;
        }

        foreach (var entry in _largeProxies)
        {
            if (entry.Proxy.Bounds.Intersects(bounds))
                _candidates.Add(entry.Proxy);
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

                foreach (var entry in colliders)
                {
                    if (_candidateEntities.Add(entry.Proxy.Entity))
                        _candidates.Add(entry.Proxy);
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

        var rebuild = !_initialized || _restoreVersion != _world.StateRestoreVersion;
        // A failed refresh must never make a partially updated index current.
        _initialized = false;
        if (rebuild || _refreshEpoch == ulong.MaxValue)
        {
            ClearIndex();
            _refreshEpoch = 0;
        }

        Refresh(colliderVersion != _colliderVersion, transformVersion != _transformVersion);
        _colliderVersion = colliderVersion;
        _transformVersion = transformVersion;
        _restoreVersion = _world.StateRestoreVersion;
        _initialized = true;
    }

    private void Refresh(bool collidersChanged, bool transformsChanged)
    {
        var epoch = ++_refreshEpoch;
        var liveCount = 0;
        // A transform-only write is the common character-movement case.
        // In collider-dense worlds this avoids paired-storage lookups; use the
        // paired query in sparse worlds so unrelated transforms do not dominate.
        if (!collidersChanged && _entries.Count != 0 &&
            _world.EntityCount <= 2L * _entries.Count)
        {
            foreach (var item in _world.QueryReadOnly<WorldTransform2D>())
            {
                var entity = item.Entity;
                ref readonly var transform = ref item.Component;
                var entry = FindEntry(entity, liveCount);
                if (entry is not null)
                {
                    if (SameTransform(in entry.SourceTransform, in transform))
                    {
                        Record(entry, epoch, ref liveCount);
                        continue;
                    }
                    if (TryUpdateEntry(entity, in entry.SourceCollider, in transform, entry, out var updated))
                        Record(updated, epoch, ref liveCount);
                }
                else if (_world.Has<Collider2D>(entity))
                {
                    ref readonly var collider = ref _world.GetReadOnly<Collider2D>(entity);
                    if (collider.Enabled && TryUpdateEntry(entity, in collider, in transform, null, out var updated))
                        Record(updated, epoch, ref liveCount);
                }
            }
        }
        else
        {
            // ECS exposes global write-access versions but no independent change
            // cursor. Reconcile read-only; never consume shared dirty/removed lists.
            foreach (var item in _world.QueryReadOnly<Collider2D, WorldTransform2D>())
            {
                ref readonly var collider = ref item.First;
                if (!collider.Enabled)
                    continue;

                ref readonly var transform = ref item.Second;
                var entity = item.Entity;
                var entry = FindEntry(entity, liveCount);
                if (entry is not null &&
                    (!collidersChanged || SameCollider(in entry.SourceCollider, in collider)) &&
                    (!transformsChanged || SameTransform(in entry.SourceTransform, in transform)))
                {
                    Record(entry, epoch, ref liveCount);
                    continue;
                }
                if (TryUpdateEntry(entity, in collider, in transform, entry, out var updated))
                    Record(updated, epoch, ref liveCount);
            }
        }

        if (liveCount < _scanOrder.Count)
            _scanOrder.RemoveRange(liveCount, _scanOrder.Count - liveCount);

        if (liveCount == _entries.Count)
            return;

        _staleEntries.Clear();
        foreach (var entry in _entries.Values)
        {
            if (entry.SeenEpoch != epoch)
                _staleEntries.Add(entry);
        }
        foreach (var entry in _staleEntries)
        {
            RemoveCells(entry);
            _entries.Remove(entry.Proxy.Entity);
        }
        _staleEntries.Clear();
    }

    private Entry? FindEntry(EntityId entity, int scanIndex)
    {
        // Dense ECS iteration order is stable until structural edits. Validate
        // identity on every hit and fall back to the generation-aware dictionary.
        if (scanIndex < _scanOrder.Count)
        {
            var cached = _scanOrder[scanIndex];
            if (cached.Proxy.Entity == entity)
                return cached;
        }
        return _entries.GetValueOrDefault(entity);
    }

    private void Record(Entry entry, ulong epoch, ref int liveCount)
    {
        entry.SeenEpoch = epoch;
        if (liveCount == _scanOrder.Count)
            _scanOrder.Add(entry);
        else if (!ReferenceEquals(_scanOrder[liveCount], entry))
            _scanOrder[liveCount] = entry;
        liveCount++;
    }

    private bool TryUpdateEntry(EntityId entity, in Collider2D collider,
        in WorldTransform2D transform, Entry? entry, out Entry updated)
    {
        updated = null!;
        if (!PhysicsColliderProxy.TryCreate(entity, collider, transform, out var proxy))
            return false;

        var minimum = ToCell(proxy.Bounds.Min);
        var maximum = ToCell(proxy.Bounds.Max);
        if (entry is null)
        {
            entry = new Entry(proxy, collider, transform, minimum, maximum, 0);
            _entries.Add(entity, entry);
            InsertCells(entry);
        }
        else
        {
            // Cell lists refer to entries, not copies of a proxy. Changes to
            // shape/filter/geometry within the same cells do not reinsert it.
            var membershipChanged = entry.Minimum != minimum || entry.Maximum != maximum;
            if (membershipChanged)
                RemoveCells(entry);
            entry.Proxy = proxy;
            entry.SourceCollider = collider;
            entry.SourceTransform = transform;
            entry.Minimum = minimum;
            entry.Maximum = maximum;
            if (membershipChanged)
                InsertCells(entry);
        }
        updated = entry;
        return true;
    }

    private void ClearIndex()
    {
        foreach (var colliders in _cells.Values)
        {
            colliders.Clear();
            _cellListPool.Push(colliders);
        }
        _cells.Clear();
        _entries.Clear();
        _largeProxies.Clear();
        _staleEntries.Clear();
        _scanOrder.Clear();
        _candidates.Clear();
        _candidateEntities.Clear();
    }

    private void InsertCells(Entry entry)
    {
        var minimum = entry.Minimum;
        var maximum = entry.Maximum;
        if (CellCount(minimum, maximum) > MaxCells)
        {
            _largeProxies.Add(entry);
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
                        : new List<Entry>();
                    _cells.Add(cell, colliders);
                }
                colliders.Add(entry);
            }
        }
    }

    private void RemoveCells(Entry entry)
    {
        var minimum = entry.Minimum;
        var maximum = entry.Maximum;
        if (CellCount(minimum, maximum) > MaxCells)
        {
            _largeProxies.Remove(entry);
            return;
        }

        for (var x = minimum.X; x <= maximum.X; x++)
        {
            for (var y = minimum.Y; y <= maximum.Y; y++)
            {
                var cell = new GridCell(x, y);
                var colliders = _cells[cell];
                colliders.Remove(entry);
                if (colliders.Count == 0)
                {
                    _cells.Remove(cell);
                    _cellListPool.Push(colliders);
                }
            }
        }
    }

    private static bool SameCollider(in Collider2D first, in Collider2D second) =>
        first.Enabled == second.Enabled &&
        first.IsTrigger == second.IsTrigger &&
        first.CollisionLayer == second.CollisionLayer &&
        first.CollisionMask == second.CollisionMask &&
        first.Offset == second.Offset &&
        first.Material == second.Material &&
        first.Shape == second.Shape;

    private static bool SameTransform(in WorldTransform2D first, in WorldTransform2D second) =>
        first.Position == second.Position && first.Rotation == second.Rotation && first.Scale == second.Scale;

    private sealed class Entry
    {
        public PhysicsColliderProxy Proxy;
        public Collider2D SourceCollider;
        public WorldTransform2D SourceTransform;
        public GridCell Minimum;
        public GridCell Maximum;
        public ulong SeenEpoch;

        public Entry(PhysicsColliderProxy proxy, Collider2D collider, WorldTransform2D transform,
            GridCell minimum, GridCell maximum, ulong seenEpoch)
        {
            Proxy = proxy;
            SourceCollider = collider;
            SourceTransform = transform;
            Minimum = minimum;
            Maximum = maximum;
            SeenEpoch = seenEpoch;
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
