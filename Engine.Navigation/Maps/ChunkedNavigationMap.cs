using Engine.Navigation.Chunks;

namespace Engine.Navigation.Maps;

public sealed class ChunkedNavigationMap : IVersionedNavigationMap
{
    private readonly Dictionary<NavigationChunkCoordinate, NavigationChunk> _chunks = new();

    private readonly ReaderWriterLockSlim _gate = new();
    private readonly object _identity = new();
    private ulong _version;
    private int _nonUnitChunks;

    public NavigationMapRevision Revision
    {
        get
        {
            if (_gate.IsReadLockHeld)
                return new NavigationMapRevision(_identity, _version);
            _gate.EnterReadLock();
            try { return new NavigationMapRevision(_identity, _version); }
            finally { _gate.ExitReadLock(); }
        }
    }

    public INavigationMapReadScope AcquireRead(CancellationToken cancellationToken = default)
    {
        NavigationMapReadScope.EnterRead(_gate, cancellationToken);
        try
        {
            return new NavigationMapReadScope(_gate,
                new NavigationMapRevision(_identity, _version),
                ContainsCore, IsTraversableCore, GetTraversalCostCore, TryGetTraversalCostCore, _nonUnitChunks == 0);
        }
        catch
        {
            _gate.ExitReadLock();
            throw;
        }
    }

    public int ChunkWidth { get; }

    public int ChunkHeight { get; }

    public ChunkedNavigationMap(
        int chunkWidth,
        int chunkHeight)
    {
        if (chunkWidth <= 0)
            throw new ArgumentOutOfRangeException(nameof(chunkWidth));

        if (chunkHeight <= 0)
            throw new ArgumentOutOfRangeException(nameof(chunkHeight));

        ChunkWidth = chunkWidth;
        ChunkHeight = chunkHeight;
    }

    public void AddChunk(NavigationChunk chunk)
    {
        ArgumentNullException.ThrowIfNull(chunk);

        if (chunk.Width != ChunkWidth || chunk.Height != ChunkHeight)
        {
            throw new ArgumentException(
                "Navigation chunk dimensions must match the map chunk dimensions.",
                nameof(chunk));
        }

        if (_gate.IsReadLockHeld)
            throw new InvalidOperationException("Cannot register a navigation chunk while holding a map read scope.");

        // A standalone grid can have an outstanding read scope. Reserve ownership
        // before taking the map lock, so that scope may still read the map while
        // we wait. Once attached, new standalone scopes are prohibited.
        chunk.Grid.Attach(_identity);
        var registered = false;
        try
        {
            _gate.EnterWriteLock();
            try
            {
                if (_chunks.ContainsKey(chunk.Coordinate))
                    throw new InvalidOperationException($"Navigation chunk {chunk.Coordinate} is already registered.");
                var version = checked(_version + 1);
                _chunks.Add(chunk.Coordinate, chunk);
                if (!chunk.Grid.UsesUnitTraversalCosts)
                    _nonUnitChunks++;
                _version = version;
                registered = true;
            }
            finally { _gate.ExitWriteLock(); }
        }
        finally
        {
            if (!registered)
                chunk.Grid.Detach(_identity);
        }
    }

    public bool RemoveChunk(NavigationChunkCoordinate coordinate)
    {
        _gate.EnterWriteLock();
        try
        {
            if (!_chunks.TryGetValue(coordinate, out var chunk))
                return false;
            var version = checked(_version + 1);
            // Capture before detaching: another owner may modify the grid afterwards.
            var nonUnit = !chunk.Grid.UsesUnitTraversalCosts;
            chunk.Grid.Detach(_identity);
            _chunks.Remove(coordinate);
            if (nonUnit)
                _nonUnitChunks--;
            _version = version;
            return true;
        }
        finally { _gate.ExitWriteLock(); }
    }

    public bool TryGetChunk(NavigationChunkCoordinate coordinate, out NavigationChunk? chunk)
    {
        if (_gate.IsReadLockHeld)
            return _chunks.TryGetValue(coordinate, out chunk);
        _gate.EnterReadLock();
        try { return _chunks.TryGetValue(coordinate, out chunk); }
        finally { _gate.ExitReadLock(); }
    }

    public bool Contains(NavigationCoordinate coordinate)
    {
        if (_gate.IsReadLockHeld)
            return ContainsCore(coordinate);
        _gate.EnterReadLock();
        try { return ContainsCore(coordinate); }
        finally { _gate.ExitReadLock(); }
    }

    private bool ContainsCore(NavigationCoordinate coordinate)
    {
        var chunkCoordinate = ToChunkCoordinate(coordinate);
        if (!_chunks.TryGetValue(chunkCoordinate, out var chunk))
            return false;
        return chunk.Grid.Contains(ToLocalCoordinate(coordinate, chunkCoordinate));
    }

    public bool IsTraversable(NavigationCoordinate coordinate)
    {
        if (_gate.IsReadLockHeld)
            return IsTraversableCore(coordinate);
        _gate.EnterReadLock();
        try { return IsTraversableCore(coordinate); }
        finally { _gate.ExitReadLock(); }
    }

    private bool IsTraversableCore(NavigationCoordinate coordinate)
    {
        var (chunk, localCoordinate) = Resolve(coordinate);
        return chunk.Grid.ReadTraversable(localCoordinate);
    }

    public float GetTraversalCost(NavigationCoordinate coordinate)
    {
        if (_gate.IsReadLockHeld)
            return GetTraversalCostCore(coordinate);
        _gate.EnterReadLock();
        try { return GetTraversalCostCore(coordinate); }
        finally { _gate.ExitReadLock(); }
    }

    private float GetTraversalCostCore(NavigationCoordinate coordinate)
    {
        var (chunk, localCoordinate) = Resolve(coordinate);
        return chunk.Grid.ReadCost(localCoordinate);
    }

    public bool TryGetTraversalCost(NavigationCoordinate coordinate, out float cost)
    {
        if (_gate.IsReadLockHeld)
            return TryGetTraversalCostCore(coordinate, out cost);
        _gate.EnterReadLock();
        try { return TryGetTraversalCostCore(coordinate, out cost); }
        finally { _gate.ExitReadLock(); }
    }

    private bool TryGetTraversalCostCore(NavigationCoordinate coordinate, out float cost)
    {
        var chunkCoordinate = ToChunkCoordinate(coordinate);
        if (_chunks.TryGetValue(chunkCoordinate, out var chunk))
            return chunk.Grid.ReadCell(ToLocalCoordinate(coordinate, chunkCoordinate), out cost);
        cost = default;
        return false;
    }

    public void SetTraversable(NavigationCoordinate coordinate, bool traversable)
    {
        _gate.EnterWriteLock();
        try
        {
            var (chunk, localCoordinate) = Resolve(coordinate);
            if (chunk.Grid.ReadTraversable(localCoordinate) == traversable)
                return;
            var version = checked(_version + 1);
            chunk.Grid.SetTraversableCore(_identity, localCoordinate, traversable);
            _version = version;
        }
        finally { _gate.ExitWriteLock(); }
    }

    public void SetTraversalCost(NavigationCoordinate coordinate, float cost)
    {
        if (!float.IsFinite(cost) || cost <= 0f)
            throw new ArgumentOutOfRangeException(nameof(cost));
        _gate.EnterWriteLock();
        try
        {
            var (chunk, localCoordinate) = Resolve(coordinate);
            if (chunk.Grid.ReadCost(localCoordinate) == cost)
                return;
            var version = checked(_version + 1);
            var wasUnit = chunk.Grid.UsesUnitTraversalCosts;
            chunk.Grid.SetTraversalCostCore(_identity, localCoordinate, cost);
            if (wasUnit != chunk.Grid.UsesUnitTraversalCosts)
                _nonUnitChunks += wasUnit ? 1 : -1;
            _version = version;
        }
        finally { _gate.ExitWriteLock(); }
    }

    public NavigationChunkCoordinate ToChunkCoordinate(
        NavigationCoordinate coordinate)
    {
        return new NavigationChunkCoordinate(
            FloorDivide(coordinate.X, ChunkWidth),
            FloorDivide(coordinate.Y, ChunkHeight));
    }

    public NavigationCoordinate ToLocalCoordinate(
        NavigationCoordinate coordinate,
        NavigationChunkCoordinate chunkCoordinate)
    {
        return new NavigationCoordinate(
            checked((int)((long)coordinate.X - (long)chunkCoordinate.X * ChunkWidth)),
            checked((int)((long)coordinate.Y - (long)chunkCoordinate.Y * ChunkHeight)));
    }

    private (NavigationChunk Chunk, NavigationCoordinate LocalCoordinate) Resolve(
        NavigationCoordinate coordinate)
    {
        var chunkCoordinate = ToChunkCoordinate(coordinate);

        if (!_chunks.TryGetValue(chunkCoordinate, out var chunk))
        {
            throw new InvalidOperationException(
                $"Navigation chunk {chunkCoordinate} is not registered.");
        }

        var localCoordinate = ToLocalCoordinate(
            coordinate,
            chunkCoordinate);

        if (!chunk.Grid.Contains(localCoordinate))
        {
            throw new ArgumentOutOfRangeException(nameof(coordinate));
        }

        return (chunk, localCoordinate);
    }

    private static int FloorDivide(int value, int divisor)
    {
        var quotient = value / divisor;
        var remainder = value % divisor;

        if (remainder != 0 && value < 0)
            quotient--;

        return quotient;
    }
}