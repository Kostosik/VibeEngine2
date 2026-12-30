using Engine.Navigation.Maps;

namespace Engine.Navigation.Pathfinding.Algorithms;

/// <summary>Four-neighbour minimum-cost search. Unit-cost maps use a direct-path fast path and BFS; weighted maps use Dijkstra.</summary>
public sealed class AStarPathfinder : INavigationPathfinder
{
    private static readonly (int X, int Y)[] Directions =
    {
        (1, 0), (-1, 0), (0, 1), (0, -1)
    };

    public bool TryFindPath(INavigationMap map, NavigationCoordinate start,
        NavigationCoordinate goal, out NavigationPath? path)
    {
        var result = FindPath(map, new NavigationPathQuery(start, goal));
        path = result.Path;
        return result.Succeeded;
    }

    public NavigationQueryResult FindPath(INavigationMap map, NavigationPathQuery query,
        NavigationQueryOptions options = default, CancellationToken cancellationToken = default) =>
        NavigationQueryExecution.Execute(map, cancellationToken,
            view => Search(view, query, options, cancellationToken));

    private readonly record struct Node(double Cost, NavigationCoordinate Parent);

    private static NavigationQueryResult Search(INavigationMap map, NavigationPathQuery query,
        NavigationQueryOptions options, CancellationToken token)
    {
        var start = query.Start;
        var goal = query.Goal;
        var work = 0;
        var expanded = 0;
        var peak = 0;

        NavigationQueryStatistics Statistics() => new(work, expanded, peak);
        NavigationQueryResult Failure(NavigationQueryStatus status) =>
            NavigationQueryResult.Failure(status, Statistics());
        NavigationQueryStatus CheckWork()
        {
            if (token.IsCancellationRequested)
                return NavigationQueryStatus.Cancelled;
            if (work == options.MaxWork)
                return NavigationQueryStatus.BudgetExceeded;
            work++;
            return NavigationQueryStatus.Success;
        }

        if (token.IsCancellationRequested)
            return Failure(NavigationQueryStatus.Cancelled);
        var validation = NavigationQueryExecution.ValidateEndpoints(map, query);
        if (token.IsCancellationRequested)
            return Failure(NavigationQueryStatus.Cancelled);
        if (validation != NavigationQueryStatus.Success)
            return Failure(validation);

        if (start == goal)
        {
            for (var i = 0; i < 2; i++)
            {
                var status = CheckWork();
                if (status != NavigationQueryStatus.Success)
                    return Failure(status);
            }
            peak = 1;
            return NavigationQueryResult.Success(new NavigationPath(new[] { start }, 0), Statistics());
        }

        var unitCosts = map is INavigationMapReadScope { UsesUnitTraversalCosts: true };

        // A clear Manhattan route on a unit-cost map is provably optimal.
        // Probe one L-shaped route; if obstructed, use BFS rather than
        // paying for speculative A* re-expansion on disconnected maps.
        if (unitCosts)
        {
            var direct = new List<NavigationCoordinate> { start };
            var cursor = start;
            while (cursor != goal)
            {
                var status = CheckWork();
                if (status != NavigationQueryStatus.Success)
                    return Failure(status);

                cursor = cursor.X != goal.X
                    ? new NavigationCoordinate(cursor.X + (cursor.X < goal.X ? 1 : -1), cursor.Y)
                    : new NavigationCoordinate(cursor.X, cursor.Y + (cursor.Y < goal.Y ? 1 : -1));
                if (!map.TryGetTraversalCost(cursor, out _))
                    break;
                direct.Add(cursor);
                if (cursor == goal)
                {
                    if (token.IsCancellationRequested)
                        return Failure(NavigationQueryStatus.Cancelled);
                    var path = new NavigationPath(direct, direct.Count - 1);
                    return token.IsCancellationRequested
                        ? Failure(NavigationQueryStatus.Cancelled)
                        : NavigationQueryResult.Success(path, Statistics());
                }
            }
        }

        // Unit-cost BFS visits each cell once. Weighted Dijkstra uses a
        // priority queue and discards stale queue entries defensively.
        var queue = unitCosts ? new Queue<NavigationCoordinate>() : null;
        var frontier = unitCosts ? null :
            new PriorityQueue<NavigationCoordinate, (double Cost, int Y, int X)>();
        var nodes = new Dictionary<NavigationCoordinate, Node>();
        nodes.Add(start, new Node(0, start));
        if (queue is not null)
            queue.Enqueue(start);
        else
            frontier!.Enqueue(start, (0, start.Y, start.X));
        peak = 1;

        int FrontierCount() => queue?.Count ?? frontier!.Count;

        while (FrontierCount() > 0)
        {
            var status = CheckWork();
            if (status != NavigationQueryStatus.Success)
                return Failure(status);

            NavigationCoordinate current;
            Node node;
            if (queue is not null)
            {
                current = queue.Dequeue();
                node = nodes[current];
            }
            else
            {
                frontier!.TryDequeue(out current, out var priority);
                node = nodes[current];
                if (priority.Cost != node.Cost)
                    continue;
            }

            if (current == goal)
            {
                var coordinates = new List<NavigationCoordinate>();
                while (true)
                {
                    status = CheckWork();
                    if (status != NavigationQueryStatus.Success)
                        return Failure(status);
                    coordinates.Add(current);
                    if (current == start)
                        break;
                    current = nodes[current].Parent;
                }

                coordinates.Reverse();
                if (token.IsCancellationRequested)
                    return Failure(NavigationQueryStatus.Cancelled);
                var path = new NavigationPath(coordinates, node.Cost);
                return token.IsCancellationRequested
                    ? Failure(NavigationQueryStatus.Cancelled)
                    : NavigationQueryResult.Success(path, Statistics());
            }

            expanded++;
            foreach (var direction in Directions)
            {
                var x = (long)current.X + direction.X;
                var y = (long)current.Y + direction.Y;
                if (x < int.MinValue || x > int.MaxValue || y < int.MinValue || y > int.MaxValue)
                    continue;

                var neighbor = new NavigationCoordinate((int)x, (int)y);
                // All incoming edges to a cell have the same entry cost.
                // With nondecreasing popped costs, first discovery is optimal.
                // This optimization is specific to the current cell model.
                if (nodes.ContainsKey(neighbor))
                    continue;
                if (!map.TryGetTraversalCost(neighbor, out var stepCost))
                    continue;
                if (!float.IsFinite(stepCost) || stepCost <= 0f)
                    throw new InvalidOperationException("Navigation traversal cost must be finite and greater than zero.");

                var newCost = node.Cost + stepCost;
                nodes.Add(neighbor, new Node(newCost, current));
                if (queue is not null)
                    queue.Enqueue(neighbor);
                else
                    frontier!.Enqueue(neighbor, (newCost, neighbor.Y, neighbor.X));
                peak = Math.Max(peak, FrontierCount());
            }
        }

        return Failure(token.IsCancellationRequested
            ? NavigationQueryStatus.Cancelled : NavigationQueryStatus.NoPath);
    }
}
