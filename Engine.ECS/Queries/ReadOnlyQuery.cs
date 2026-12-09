using Engine.ECS.Components;
using Engine.ECS.Entities;

namespace Engine.ECS.Queries;

public readonly ref struct ReadOnlyQueryItem<T>
    where T : struct
{
    private readonly ref readonly T _component;

    public EntityId Entity { get; }

    public ref readonly T Component =>
        ref _component;

    internal ReadOnlyQueryItem(
        EntityId entity,
        ref readonly T component)
    {
        Entity =
            entity;

        _component =
            ref component;
    }
}


public readonly struct ReadOnlyQuery<T>
    where T : struct
{
    private readonly ComponentStorage<T>? _storage;
    private readonly World? _world;
    private readonly QueryPlan? _plan;

    internal ReadOnlyQuery(ComponentStorage<T>? storage)
    {
        _storage = storage;
        _world = null;
        _plan = null;
    }

    internal ReadOnlyQuery(World world, QueryPlan plan)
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

        public ReadOnlyQueryItem<T> Current
        {
            get
            {
                if (!_filtered)
                {
                    var entity = _storage!.GetEntity(_index);

                    ref readonly var component =
                        ref _storage.GetByIndexReadOnly(_index);

                    return new ReadOnlyQueryItem<T>(
                        entity,
                        in component);
                }

                if (ReferenceEquals(
                        _storage,
                        _execution.DriveStorage))
                {
                    ref readonly var component =
                        ref _storage!.GetByIndexReadOnly(_index);

                    return new ReadOnlyQueryItem<T>(
                        _currentEntity,
                        in component);
                }

                ref readonly var filteredComponent =
                    ref _storage!.GetReadOnly(_currentEntity);

                return new ReadOnlyQueryItem<T>(
                    _currentEntity,
                    in filteredComponent);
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

public readonly ref struct ReadOnlyQueryItem<T1, T2>
    where T1 : struct
    where T2 : struct
{
    private readonly ref readonly T1 _first;
    private readonly ref readonly T2 _second;

    public EntityId Entity { get; }

    public ref readonly T1 First =>
        ref _first;

    public ref readonly T2 Second =>
        ref _second;

    internal ReadOnlyQueryItem(
        EntityId entity,
        ref readonly T1 first,
        ref readonly T2 second)
    {
        Entity =
            entity;

        _first =
            ref first;

        _second =
            ref second;
    }
}


public readonly struct ReadOnlyQuery<T1, T2>
    where T1 : struct
    where T2 : struct
{
    private readonly ComponentStorage<T1>? _first;
    private readonly ComponentStorage<T2>? _second;

    private readonly World? _world;
    private readonly QueryPlan? _plan;

    internal ReadOnlyQuery(
        ComponentStorage<T1>? first,
        ComponentStorage<T2>? second)
    {
        _first = first;
        _second = second;

        _world = null;
        _plan = null;
    }

    internal ReadOnlyQuery(
        World world,
        QueryPlan plan)
    {
        _first = null;
        _second = null;

        _world = world;
        _plan = plan;
    }

    public Enumerator GetEnumerator()
    {
        if (_plan is null)
        {
            return new Enumerator(
                _first,
                _second);
        }

        if (!_plan.TryPrepare(out var execution) ||
            !_world!.TryGetStorage<T1>(out var first) ||
            !_world.TryGetStorage<T2>(out var second))
        {
            return new Enumerator(
                null,
                null);
        }

        return new Enumerator(
            first,
            second,
            execution);
    }

    public ref struct Enumerator
    {
        private readonly ComponentStorage<T1>? _first;
        private readonly ComponentStorage<T2>? _second;

        private readonly QueryExecution _execution;
        private readonly bool _filtered;

        private readonly bool _iterateFirst;

        private int _index;
        private EntityId _currentEntity;

        internal Enumerator(
            ComponentStorage<T1>? first,
            ComponentStorage<T2>? second)
        {
            _first = first;
            _second = second;

            _execution = default;
            _filtered = false;

            _iterateFirst =
                first is not null &&
                second is not null &&
                first.Count <= second.Count;

            _index = -1;
            _currentEntity = default;
        }

        internal Enumerator(
            ComponentStorage<T1> first,
            ComponentStorage<T2> second,
            QueryExecution execution)
        {
            _first = first;
            _second = second;

            _execution = execution;
            _filtered = true;

            _iterateFirst = false;

            _index = -1;
            _currentEntity = default;
        }

        public ReadOnlyQueryItem<T1, T2> Current
        {
            get
            {
                if (!_filtered)
                {
                    if (_iterateFirst)
                    {
                        var entity =
                            _first!.GetEntity(_index);

                        ref readonly var first =
                            ref _first.GetByIndexReadOnly(_index);

                        ref readonly var second =
                            ref _second!.GetReadOnly(entity);

                        return new ReadOnlyQueryItem<T1, T2>(
                            entity,
                            in first,
                            in second);
                    }

                    var secondEntity =
                        _second!.GetEntity(_index);

                    ref readonly var secondComponent =
                        ref _second.GetByIndexReadOnly(_index);

                    ref readonly var firstComponent =
                        ref _first!.GetReadOnly(secondEntity);

                    return new ReadOnlyQueryItem<T1, T2>(
                        secondEntity,
                        in firstComponent,
                        in secondComponent);
                }

                if (ReferenceEquals(
                        _first,
                        _execution.DriveStorage))
                {
                    ref readonly var first =
                        ref _first!.GetByIndexReadOnly(_index);

                    ref readonly var second =
                        ref _second!.GetReadOnly(_currentEntity);

                    return new ReadOnlyQueryItem<T1, T2>(
                        _currentEntity,
                        in first,
                        in second);
                }

                if (ReferenceEquals(
                        _second,
                        _execution.DriveStorage))
                {
                    ref readonly var first =
                        ref _first!.GetReadOnly(_currentEntity);

                    ref readonly var second =
                        ref _second.GetByIndexReadOnly(_index);

                    return new ReadOnlyQueryItem<T1, T2>(
                        _currentEntity,
                        in first,
                        in second);
                }

                ref readonly var filteredFirst =
                    ref _first!.GetReadOnly(_currentEntity);

                ref readonly var filteredSecond =
                    ref _second!.GetReadOnly(_currentEntity);

                return new ReadOnlyQueryItem<T1, T2>(
                    _currentEntity,
                    in filteredFirst,
                    in filteredSecond);
            }
        }

        public bool MoveNext()
        {
            if (!_filtered)
            {
                if (_first is null ||
                    _second is null)
                {
                    return false;
                }

                if (_iterateFirst)
                {
                    while (++_index < _first.Count)
                    {
                        var entity =
                            _first.GetEntity(_index);

                        if (_second.Has(entity))
                            return true;
                    }

                    return false;
                }

                while (++_index < _second.Count)
                {
                    var entity =
                        _second.GetEntity(_index);

                    if (_first.Has(entity))
                        return true;
                }

                return false;
            }

            var drive = _execution.DriveStorage;

            if (drive is null)
                return false;

            while (++_index < drive.Count)
            {
                var entity =
                    drive.GetEntity(_index);

                if (!_execution.Matches(entity))
                    continue;

                _currentEntity = entity;
                return true;
            }

            return false;
        }
    }
}
