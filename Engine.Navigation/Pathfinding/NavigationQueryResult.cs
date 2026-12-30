using Engine.Navigation.Maps;

namespace Engine.Navigation.Pathfinding;

public enum NavigationQueryStatus
{
    NotExecuted = 0,
    Success,
    StartOutsideMap,
    GoalOutsideMap,
    StartBlocked,
    GoalBlocked,
    NoPath,
    Cancelled,
    BudgetExceeded
}

public readonly record struct NavigationQueryResult
{
    private NavigationQueryResult(NavigationQueryStatus status, NavigationPath? path,
        NavigationMapRevision revision, NavigationQueryStatistics statistics)
    {
        Status = status;
        Path = path;
        Revision = revision;
        Statistics = statistics;
    }

    public NavigationQueryStatus Status { get; }
    public NavigationPath? Path { get; }
    public NavigationMapRevision Revision { get; }
    public NavigationQueryStatistics Statistics { get; }

    public bool Succeeded => Status == NavigationQueryStatus.Success;

    public bool IsCurrent(IVersionedNavigationMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        return Revision.IsKnown && Revision == map.Revision;
    }

    public static NavigationQueryResult Success(NavigationPath path,
        NavigationQueryStatistics statistics = default)
    {
        ArgumentNullException.ThrowIfNull(path);
        return new NavigationQueryResult(NavigationQueryStatus.Success, path, default, statistics);
    }

    public static NavigationQueryResult Failure(NavigationQueryStatus status,
        NavigationQueryStatistics statistics = default)
    {
        if (status == NavigationQueryStatus.Success || !Enum.IsDefined(status))
            throw new ArgumentOutOfRangeException(nameof(status));
        return new NavigationQueryResult(status, null, default, statistics);
    }

    internal NavigationQueryResult WithRevision(NavigationMapRevision revision) =>
        new(Status, Path, revision, Statistics);
}
