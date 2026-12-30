using Engine.Navigation.Maps;

namespace Engine.Navigation.Pathfinding;

public interface INavigationPathfinder
{
    /// <summary>Search on the supplied read view. Implementations must honour
    /// cancellation and the work budget; when shared by Jobs they must allow
    /// concurrent independent requests.</summary>
    NavigationQueryResult FindPath(INavigationMap map, NavigationPathQuery query,
        NavigationQueryOptions options = default, CancellationToken cancellationToken = default);

    bool TryFindPath(INavigationMap map, NavigationCoordinate start,
        NavigationCoordinate goal, out NavigationPath? path)
    {
        var result = FindPath(map, new NavigationPathQuery(start, goal));
        path = result.Path;
        return result.Succeeded;
    }
}
