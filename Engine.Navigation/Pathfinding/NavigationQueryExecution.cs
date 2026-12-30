using Engine.Navigation.Maps;

namespace Engine.Navigation.Pathfinding;

internal static class NavigationQueryExecution
{
    internal static NavigationQueryResult Execute(INavigationMap map, CancellationToken token,
        Func<INavigationMap, NavigationQueryResult> search)
    {
        ArgumentNullException.ThrowIfNull(map);
        if (token.IsCancellationRequested)
            return NavigationQueryResult.Failure(NavigationQueryStatus.Cancelled);

        if (map is INavigationMapReadScope existing)
            return SearchView(existing, existing.Revision);

        // A custom legacy map must remain stable for the entire query.
        if (map is not IVersionedNavigationMap versioned)
            return SearchView(map, default);

        INavigationMapReadScope scope;
        try { scope = versioned.AcquireRead(token); }
        catch (OperationCanceledException exception) when (
            token.IsCancellationRequested && exception.CancellationToken == token)
        {
            return NavigationQueryResult.Failure(NavigationQueryStatus.Cancelled);
        }

        using (scope)
        {
            return SearchView(scope, scope.Revision);
        }

        NavigationQueryResult SearchView(INavigationMap view, NavigationMapRevision revision)
        {
            try
            {
                return search(view).WithRevision(revision);
            }
            catch (OperationCanceledException exception) when (
                token.IsCancellationRequested && exception.CancellationToken == token)
            {
                return NavigationQueryResult.Failure(NavigationQueryStatus.Cancelled).WithRevision(revision);
            }
        }
    }

    internal static NavigationQueryStatus ValidateEndpoints(INavigationMap map, NavigationPathQuery query)
    {
        if (!map.Contains(query.Start))
            return NavigationQueryStatus.StartOutsideMap;
        if (!map.Contains(query.Goal))
            return NavigationQueryStatus.GoalOutsideMap;
        if (!map.IsTraversable(query.Start))
            return NavigationQueryStatus.StartBlocked;
        if (!map.IsTraversable(query.Goal))
            return NavigationQueryStatus.GoalBlocked;
        return NavigationQueryStatus.Success;
    }
}
