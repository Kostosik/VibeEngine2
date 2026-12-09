
using Engine.ECS.Components;
using Engine.ECS.Entities;

namespace Engine.ECS.Queries;

internal sealed class QueryPlan
{
    private readonly World _world;
    private readonly Type[] _requiredTypes;
    private readonly Type[] _excludedTypes;

    private IComponentStorage[] _requiredStorages =
        Array.Empty<IComponentStorage>();

    private IComponentStorage[] _excludedStorages =
        Array.Empty<IComponentStorage>();

    private IComponentStorage? _driveStorage;

    private ulong _resolvedVersion;
    private int _driveIndex = -1;
    private bool _hasResolved;
    private bool _isEmpty = true;

    internal IComponentStorage? DriveStorage =>
        _driveStorage;

    internal QueryPlan(
        World world,
        Type[] requiredTypes,
        Type[] excludedTypes)
    {
        _world = world;
        _requiredTypes = requiredTypes;
        _excludedTypes = excludedTypes;
    }

    internal bool Prepare()
    {
        _world.EnsureQueryAccess();

        var version = _world.ComponentStorageVersion;

        if (!_hasResolved ||
            _resolvedVersion != version)
        {
            Resolve(version);
        }

        if (_isEmpty)
        {
            return false;
        }

        var smallestCount = int.MaxValue;
        var selectedIndex = -1;

        for (var i = 0; i < _requiredStorages.Length; i++)
        {
            var count = _requiredStorages[i].Count;

            if (count >= smallestCount)
                continue;

            smallestCount = count;
            selectedIndex = i;
        }

        if (selectedIndex < 0)
            return false;

        _driveIndex = selectedIndex;
        _driveStorage = _requiredStorages[selectedIndex];

        return true;
    }

    internal bool Matches(EntityId entity)
    {
        for (var i = 0; i < _requiredStorages.Length; i++)
        {
            if (i == _driveIndex)
                continue;

            if (!_requiredStorages[i].Has(entity))
                return false;
        }

        foreach (var storage in _excludedStorages)
        {
            if (storage.Has(entity))
                return false;
        }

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
            new List<IComponentStorage>(
                _excludedTypes.Length);

        foreach (var type in _excludedTypes)
        {
            if (_world.TryGetStorage(
                    type,
                    out var storage))
            {
                excluded.Add(storage!);
            }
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

        _driveStorage = null;
        _driveIndex = -1;

        _isEmpty = true;
        _resolvedVersion = version;
        _hasResolved = true;
    }
}
