namespace Engine.Navigation.Pathfinding;

/// <summary>Maximum direct probes, queue pops and path reconstruction steps per request.
/// The default struct uses a finite limit; this is not a wall-clock deadline.</summary>
public readonly record struct NavigationQueryOptions
{
    public const int DefaultMaxWork = 1_000_000;
    private readonly int _maxWork;

    public NavigationQueryOptions(int maxWork)
    {
        if (maxWork <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxWork));
        _maxWork = maxWork;
    }

    public int MaxWork => _maxWork == 0 ? DefaultMaxWork : _maxWork;
}
