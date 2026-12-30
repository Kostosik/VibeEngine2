using System.Numerics;
using Engine.Navigation.Maps;

namespace Engine.Navigation.Pathfinding.Algorithms;

/// <summary>Four-neighbour minimum-cost search. Unit-cost maps use a direct-path fast path and BFS; weighted maps use Dijkstra with exact ordering of binary32 entry costs.</summary>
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

    private readonly record struct Node<TCost>(TCost Cost, NavigationCoordinate Parent);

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

        var result = SearchGraph(0d, AddDouble, static value => value);
        if (result.HasValue)
            return result.Value;

        // The normal double search is exact until the first rounded addition.
        // Only then restart with exact binary32 integer units. All work already
        // performed counts toward the same request budget and statistics.
        if (token.IsCancellationRequested)
            return Failure(NavigationQueryStatus.Cancelled);
        if (work == options.MaxWork)
            return Failure(NavigationQueryStatus.BudgetExceeded);
        return SearchGraph(BigInteger.Zero, AddExact,
            static value => Math.ScaleB((double)value, -149))!.Value;

        NavigationQueryResult? SearchGraph<TCost>(TCost zero,
            Func<TCost, float, (TCost Cost, bool Exact)> add, Func<TCost, double> toDouble)
            where TCost : IComparable<TCost>
        {
            // Each cell is discovered once because all incoming edges have one entry cost.
            var queue = unitCosts ? new Queue<NavigationCoordinate>() : null;
            var frontier = unitCosts ? null :
                new PriorityQueue<NavigationCoordinate, (TCost Cost, int Y, int X)>();
            var nodes = new Dictionary<NavigationCoordinate, Node<TCost>>();
            nodes.Add(start, new Node<TCost>(zero, start));
            if (queue is not null)
                queue.Enqueue(start);
            else
                frontier!.Enqueue(start, (zero, start.Y, start.X));
            peak = Math.Max(peak, 1);

            int FrontierCount() => queue?.Count ?? frontier!.Count;

            while (FrontierCount() > 0)
            {
                var status = CheckWork();
                if (status != NavigationQueryStatus.Success)
                    return Failure(status);

                NavigationCoordinate current;
                Node<TCost> node;
                if (queue is not null)
                {
                    current = queue.Dequeue();
                    node = nodes[current];
                }
                else
                {
                    current = frontier!.Dequeue();
                    node = nodes[current];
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
                    var path = new NavigationPath(coordinates, toDouble(node.Cost));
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

                    var (newCost, exact) = add(node.Cost, stepCost);
                    if (!exact)
                        return null;
                    nodes.Add(neighbor, new Node<TCost>(newCost, current));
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

    private static (double Cost, bool Exact) AddDouble(double current, float step)
    {
        var sum = current + step;
        // Subtract the larger operand first: the sum and that operand differ
        // by at most a factor of two, so this subtraction is exact (Sterbenz).
        var exact = current >= step ? sum - current == step : sum - step == current;
        return (sum, exact);
    }

    private static (BigInteger Cost, bool Exact) AddExact(BigInteger current, float step)
    {
        // Every positive finite binary32 value is an integer multiple of 2^-149.
        // Sum those units without rounding; only the public TotalCost is rounded.
        var bits = BitConverter.SingleToInt32Bits(step);
        var exponent = (bits >> 23) & 0xff;
        var significand = bits & 0x7fffff;
        var units = exponent == 0
            ? new BigInteger(significand)
            : new BigInteger(significand | 0x800000) << (exponent - 1);
        return (current + units, true);
    }
}
