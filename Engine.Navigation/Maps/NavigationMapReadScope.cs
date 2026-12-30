namespace Engine.Navigation.Maps;

internal sealed class NavigationMapReadScope : INavigationMapReadScope
{
    internal delegate bool CellReader(NavigationCoordinate coordinate, out float cost);

    private readonly ReaderWriterLockSlim _gate;
    private readonly Func<NavigationCoordinate, bool> _contains;
    private readonly Func<NavigationCoordinate, bool> _traversable;
    private readonly Func<NavigationCoordinate, float> _cost;
    private readonly CellReader _cellReader;
    private readonly int _threadId = Environment.CurrentManagedThreadId;
    private bool _disposed;

    internal static void EnterRead(ReaderWriterLockSlim gate, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        // Normally uncontended, including on single-threaded Browser WASM.
        while (!gate.TryEnterReadLock(0))
        {
            token.ThrowIfCancellationRequested();
            if (gate.TryEnterReadLock(10))
                break;
        }

        if (token.IsCancellationRequested)
        {
            gate.ExitReadLock();
            token.ThrowIfCancellationRequested();
        }
    }

    internal NavigationMapReadScope(
        ReaderWriterLockSlim gate, NavigationMapRevision revision,
        Func<NavigationCoordinate, bool> contains,
        Func<NavigationCoordinate, bool> traversable,
        Func<NavigationCoordinate, float> cost, CellReader cellReader, bool usesUnitTraversalCosts)
    {
        _gate = gate;
        Revision = revision;
        UsesUnitTraversalCosts = usesUnitTraversalCosts;
        _contains = contains;
        _traversable = traversable;
        _cost = cost;
        _cellReader = cellReader;
    }

    public NavigationMapRevision Revision { get; }
    public bool UsesUnitTraversalCosts { get; }

    public bool Contains(NavigationCoordinate coordinate)
    {
        EnsureActive();
        return _contains(coordinate);
    }

    public bool IsTraversable(NavigationCoordinate coordinate)
    {
        EnsureActive();
        return _traversable(coordinate);
    }

    public float GetTraversalCost(NavigationCoordinate coordinate)
    {
        EnsureActive();
        return _cost(coordinate);
    }

    public bool TryGetTraversalCost(NavigationCoordinate coordinate, out float cost)
    {
        EnsureActive();
        return _cellReader(coordinate, out cost);
    }

    private void EnsureActive()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_threadId != Environment.CurrentManagedThreadId)
            throw new InvalidOperationException("Navigation read scope is thread-affine.");
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        EnsureActive();
        _gate.ExitReadLock();
        _disposed = true;
    }
}
