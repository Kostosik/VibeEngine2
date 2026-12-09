
using Engine.ECS;
using Engine.ECS.Components;
using Engine.ECS.Entities;

namespace Engine.ECS.Queries;

public readonly ref struct QueryItem<T>
    where T : struct
{
    private readonly ref T _component;

    public EntityId Entity { get; }

    public ref T Component => ref _component;

    internal QueryItem(EntityId entity, ref T component)
    {
        Entity = entity;
        _component = ref component;
    }
}

public readonly struct Query<T>
    where T : struct
{
    private readonly ComponentStorage<T>? _storage;
    private readonly World? _world;
    private readonly QueryPlan? _plan;

    internal Query(ComponentStorage<T>? storage)
    {
        _storage = storage;
        _world = null;
        _plan = null;
    }

    internal Query(World world, QueryPlan plan)
    {
        _storage = null;
        _world = world;
        _plan = plan;
    }

    public Enumerator GetEnumerator()
    {
        if (_plan is null)
            return new Enumerator(_storage);

        if (!_plan.TryPrepare(out var execution) ||
            !_world!.TryGetStorage<T>(out var storage))
        {
            return new Enumerator(null);
        }

        return new Enumerator(storage!, execution);
    }

    public ref struct Enumerator
    {
        private readonly ComponentStorage<T>? _storage;
        private readonly QueryExecution _execution;
        private readonly bool _filtered;

        private int _index;
        private EntityId _currentEntity;

        internal Enumerator(ComponentStorage<T>? storage)
        {
            _storage = storage;
            _execution = default;
            _filtered = false;
            _index = -1;
            _currentEntity = default;
        }

        internal Enumerator(
            ComponentStorage<T> storage,
            QueryExecution execution)
        {
            _storage = storage;
            _execution = execution;
            _filtered = true;
            _index = -1;
            _currentEntity = default;
        }

        public QueryItem<T> Current
        {
            get
            {
                if (!_filtered)
                {
                    var entity = _storage!.GetEntity(_index);

                    ref var component =
                        ref _storage.GetByIndex(_index);

                    return new QueryItem<T>(
                        entity,
                        ref component);
                }

                if (ReferenceEquals(
                        _storage,
                        _execution.DriveStorage))
                {
                    ref var component =
                        ref _storage!.GetByIndex(_index);

                    return new QueryItem<T>(
                        _currentEntity,
                        ref component);
                }

                ref var filteredComponent =
                    ref _storage!.Get(_currentEntity);

                return new QueryItem<T>(
                    _currentEntity,
                    ref filteredComponent);
            }
        }

        public bool MoveNext()
        {
            if (!_filtered)
            {
                if (_storage is null)
                    return false;

                _index++;

                return _index < _storage.Count;
            }

            var drive = _execution.DriveStorage;

            if (drive is null)
                return false;

            while (++_index < drive.Count)
            {
                var entity = drive.GetEntity(_index);

                if (!_execution.Matches(entity))
                    continue;

                _currentEntity = entity;
                return true;
            }

            return false;
        }
    }
}
