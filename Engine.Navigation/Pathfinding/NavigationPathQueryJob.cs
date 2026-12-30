using Engine.Jobs.Jobs;

namespace Engine.Navigation.Pathfinding;

public sealed class NavigationPathQueryJob : IJob
{
    private readonly NavigationQueryService _service;
    private readonly NavigationPathQuery _query;
    private readonly NavigationQueryOptions _options;
    private readonly CancellationToken _cancellationToken;

    public NavigationPathQueryJob(NavigationQueryService service, NavigationPathQuery query,
        NavigationQueryOptions options = default, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(service);
        _service = service;
        _query = query;
        _options = options;
        _cancellationToken = cancellationToken;
    }

    public NavigationQueryResult Result { get; private set; }

    public void Execute() =>
        Result = _service.FindPath(_query, _options, _cancellationToken);
}
