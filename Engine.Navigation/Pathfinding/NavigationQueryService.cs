using Engine.Jobs.Jobs;
using Engine.Jobs.Scheduling;
using Engine.Navigation.Maps;

namespace Engine.Navigation.Pathfinding;

public sealed class NavigationQueryService
{
    private readonly INavigationMap _map;
    private readonly INavigationPathfinder _pathfinder;

    public NavigationQueryService(INavigationMap map, INavigationPathfinder pathfinder)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(pathfinder);
        _map = map;
        _pathfinder = pathfinder;
    }

    public JobHandle Schedule(JobScheduler scheduler, NavigationPathQuery query,
        out NavigationPathQueryJob job, params JobHandle[] dependencies) =>
        Schedule(scheduler, query, default, default, out job, dependencies);

    public JobHandle Schedule(JobScheduler scheduler, NavigationPathQuery query,
        NavigationQueryOptions options, CancellationToken cancellationToken,
        out NavigationPathQueryJob job, params JobHandle[] dependencies)
    {
        ArgumentNullException.ThrowIfNull(scheduler);
        ArgumentNullException.ThrowIfNull(dependencies);
        job = new NavigationPathQueryJob(this, query, options, cancellationToken);
        return scheduler.Schedule(job, dependencies);
    }

    public NavigationQueryResult FindPath(NavigationPathQuery query,
        NavigationQueryOptions options = default, CancellationToken cancellationToken = default) =>
        NavigationQueryExecution.Execute(_map, cancellationToken, view =>
        {
            var status = NavigationQueryExecution.ValidateEndpoints(view, query);
            if (cancellationToken.IsCancellationRequested)
                return NavigationQueryResult.Failure(NavigationQueryStatus.Cancelled);
            if (status != NavigationQueryStatus.Success)
                return NavigationQueryResult.Failure(status);
            var result = _pathfinder.FindPath(view, query, options, cancellationToken);
            if (result.Status == NavigationQueryStatus.NotExecuted)
                throw new InvalidOperationException("Pathfinder returned a non-executed result.");
            return result;
        });
}
