namespace Engine.Navigation.Maps;

public sealed class NavigationGrid : IVersionedNavigationMap
{
    private readonly bool[] _traversable;
    private readonly float[] _traversalCosts;

    private readonly ReaderWriterLockSlim _gate = new();
    private readonly object _identity = new();
    private object? _owner;
    private ulong _version;
    private int _nonUnitCosts;

    internal bool UsesUnitTraversalCosts => _nonUnitCosts == 0;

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

    /// <summary>Acquire a standalone grid read scope. Registered chunks must be
    /// read consistently through their owning map instead.</summary>
    public INavigationMapReadScope AcquireRead(CancellationToken cancellationToken = default)
    {
        NavigationMapReadScope.EnterRead(_gate, cancellationToken);
        try
        {
            if (_owner is not null)
                throw new InvalidOperationException("Acquire a read scope from the owning navigation map for a registered chunk.");
            return new NavigationMapReadScope(_gate,
                new NavigationMapRevision(_identity, _version),
                Contains, ReadTraversable, ReadCost, ReadCell, UsesUnitTraversalCosts);
        }
        catch
        {
            _gate.ExitReadLock();
            throw;
        }
    }

    public int Width { get; }

    public int Height { get; }

    public NavigationGrid(
        int width,
        int height,
        float defaultTraversalCost = 1f)
    {
        if (width <= 0)
            throw new ArgumentOutOfRangeException(nameof(width));

        if (height <= 0)
            throw new ArgumentOutOfRangeException(nameof(height));

        if (!float.IsFinite(defaultTraversalCost) || defaultTraversalCost <= 0f)
            throw new ArgumentOutOfRangeException(nameof(defaultTraversalCost));

        Width = width;
        Height = height;

        var cellCount = checked(width * height);

        _traversable = new bool[cellCount];
        _traversalCosts = new float[cellCount];

        Array.Fill(_traversable, true);
        Array.Fill(_traversalCosts, defaultTraversalCost);
        _nonUnitCosts = defaultTraversalCost == 1f ? 0 : cellCount;
    }

    public bool Contains(NavigationCoordinate coordinate)
    {
        return coordinate.X >= 0
            && coordinate.X < Width
            && coordinate.Y >= 0
            && coordinate.Y < Height;
    }

    public bool IsTraversable(NavigationCoordinate coordinate)
    {
        if (_gate.IsReadLockHeld)
            return ReadTraversable(coordinate);
        _gate.EnterReadLock();
        try { return ReadTraversable(coordinate); }
        finally { _gate.ExitReadLock(); }
    }

    public float GetTraversalCost(NavigationCoordinate coordinate)
    {
        if (_gate.IsReadLockHeld)
            return ReadCost(coordinate);
        _gate.EnterReadLock();
        try { return ReadCost(coordinate); }
        finally { _gate.ExitReadLock(); }
    }

    public bool TryGetTraversalCost(NavigationCoordinate coordinate, out float cost)
    {
        if (_gate.IsReadLockHeld)
            return ReadCell(coordinate, out cost);
        _gate.EnterReadLock();
        try { return ReadCell(coordinate, out cost); }
        finally { _gate.ExitReadLock(); }
    }

    internal bool ReadCell(NavigationCoordinate coordinate, out float cost)
    {
        if (Contains(coordinate))
        {
            var index = coordinate.Y * Width + coordinate.X;
            if (_traversable[index])
            {
                cost = _traversalCosts[index];
                return true;
            }
        }

        cost = default;
        return false;
    }

    // Only the owning map may use these under its read/write gate.
    internal bool ReadTraversable(NavigationCoordinate coordinate) =>
        _traversable[GetIndex(coordinate)];

    internal float ReadCost(NavigationCoordinate coordinate) =>
        _traversalCosts[GetIndex(coordinate)];

    public void SetTraversable(NavigationCoordinate coordinate, bool traversable) =>
        SetTraversableCore(null, coordinate, traversable);

    public void SetTraversalCost(NavigationCoordinate coordinate, float cost) =>
        SetTraversalCostCore(null, coordinate, cost);

    internal bool SetTraversableCore(object? owner, NavigationCoordinate coordinate, bool value)
    {
        _gate.EnterWriteLock();
        try
        {
            EnsureOwner(owner);
            var index = GetIndex(coordinate);
            if (_traversable[index] == value)
                return false;
            var version = checked(_version + 1);
            _traversable[index] = value;
            _version = version;
            return true;
        }
        finally { _gate.ExitWriteLock(); }
    }

    internal bool SetTraversalCostCore(object? owner, NavigationCoordinate coordinate, float cost)
    {
        if (!float.IsFinite(cost) || cost <= 0f)
            throw new ArgumentOutOfRangeException(nameof(cost));

        _gate.EnterWriteLock();
        try
        {
            EnsureOwner(owner);
            var index = GetIndex(coordinate);
            if (_traversalCosts[index] == cost)
                return false;
            var version = checked(_version + 1);
            if (_traversalCosts[index] == 1f)
                _nonUnitCosts++;
            else if (cost == 1f)
                _nonUnitCosts--;
            _traversalCosts[index] = cost;
            _version = version;
            return true;
        }
        finally { _gate.ExitWriteLock(); }
    }

    internal void Attach(object owner)
    {
        _gate.EnterWriteLock();
        try
        {
            if (_owner is not null)
                throw new InvalidOperationException("Navigation chunk is already registered.");
            _owner = owner;
        }
        finally { _gate.ExitWriteLock(); }
    }

    internal void Detach(object owner)
    {
        _gate.EnterWriteLock();
        try
        {
            EnsureOwner(owner);
            _owner = null;
        }
        finally { _gate.ExitWriteLock(); }
    }

    private void EnsureOwner(object? owner)
    {
        if (!ReferenceEquals(_owner, owner))
            throw new InvalidOperationException("Registered navigation cells must be modified through their owning map.");
    }

    private int GetIndex(NavigationCoordinate coordinate)
    {
        if (!Contains(coordinate))
            throw new ArgumentOutOfRangeException(nameof(coordinate));

        return coordinate.Y * Width + coordinate.X;
    }
}