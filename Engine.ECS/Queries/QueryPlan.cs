
using Engine.ECS.Components;
using Engine.ECS.Entities;

namespace Engine.ECS.Queries;

internal readonly struct QueryExecution
{
    private readonly IComponentStorage[] _required;
    private readonly IComponentStorage[] _excluded;

    internal IComponentStorage? DriveStorage { get; }

    internal QueryExecution(
        IComponentStorage driveStorage,
        IComponentStorage[] required,
        IComponentStorage[] excluded)
    {
        DriveStorage = driveStorage;
        _required = required;
        _excluded = excluded;
    }

    internal bool Matches(EntityId entity)
    {
        foreach (var storage in _required)
        {
            if (ReferenceEquals(storage, DriveStorage))
                continue;

            if (!storage.Has(entity))
                return false;
        }

        foreach (var storage in _excluded)
        {
            if (storage.Has(entity))
                return false;
        }

        return true;
    }
}

internal sealed class QueryPlan
{
    private readonly World _world;
    private readonly Type[] _requiredTypes;
    private readonly Type[] _excludedTypes;

    private IComponentStorage[] _requiredStorages =
        Array.Empty<IComponentStorage>();

    private IComponentStorage[] _excludedStorages =
        Array.Empty<IComponentStorage>();

    private ulong _resolvedVersion;
    private bool _hasResolved;
    private bool _isEmpty = true;

    internal QueryPlan(
        World world,
        Type[] requiredTypes,
        Type[] excludedTypes)
    {
        _world = world;
        _requiredTypes = requiredTypes;
        _excludedTypes = excludedTypes;
    }

    internal bool TryPrepare(
        out QueryExecution execution)
    {
        _world.EnsureQueryAccess();

        var version = _world.ComponentStorageVersion;

        if (!_hasResolved || _resolvedVersion != version)
            Resolve(version);

        execution = default;

        if (_isEmpty)
            return false;

        IComponentStorage? driveStorage = null;
        var smallestCount = int.MaxValue;

        foreach (var storage in _requiredStorages)
        {
            if (driveStorage is not null &&
                storage.Count >= smallestCount)
            {
                continue;
            }

            smallestCount = storage.Count;
            driveStorage = storage;
        }

        if (driveStorage is null)
            return false;

        execution = new QueryExecution(
            driveStorage,
            _requiredStorages,
            _excludedStorages);

        return true;
    }

    private void Resolve(ulong version)
    {
        var required =
            new IComponentStorage[_requiredTypes.Length];

        for (var i = 0; i < _requiredTypes.Length; i++)
        {
            if (!_world.TryGetStorage(
                    _requiredTypes[i],
                    out var storage))
            {
                SetEmpty(version);
                return;
            }

            required[i] = storage!;
        }

        var excluded =
            new List<IComponentStorage>(_excludedTypes.Length);

        foreach (var type in _excludedTypes)
        {
            if (_world.TryGetStorage(type, out var storage))
                excluded.Add(storage!);
        }

        _requiredStorages = required;
        _excludedStorages = excluded.ToArray();

        _isEmpty = false;
        _resolvedVersion = version;
        _hasResolved = true;
    }

    private void SetEmpty(ulong version)
    {
        _requiredStorages =
            Array.Empty<IComponentStorage>();

        _excludedStorages =
            Array.Empty<IComponentStorage>();

        _isEmpty = true;
        _resolvedVersion = version;
        _hasResolved = true;
    }
}
