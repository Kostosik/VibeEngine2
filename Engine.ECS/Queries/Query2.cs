using Engine.ECS.Components;
using Engine.ECS.Entities;

namespace Engine.ECS.Queries;

public readonly ref struct QueryItem<T1, T2>
    where T1 : struct
    where T2 : struct
{
    private readonly ref T1 _first;
    private readonly ref T2 _second;

    public EntityId Entity { get; }

    public ref T1 First =>
        ref _first;

    public ref T2 Second =>
        ref _second;

    internal QueryItem(
        EntityId entity,
        ref T1 first,
        ref T2 second)
    {
        Entity = entity;
        _first = ref first;
        _second = ref second;
    }
}


public readonly struct Query<T1, T2>
    where T1 : struct
    where T2 : struct
{
    private readonly ComponentStorage<T1>? _first;
    private readonly ComponentStorage<T2>? _second;

    private readonly World? _world;
    private readonly QueryPlan? _plan;

    internal Query(
        ComponentStorage<T1>? first,
        ComponentStorage<T2>? second)
    {
        _first = first;
        _second = second;
        _world = null;
        _plan = null;
    }

    internal Query(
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

        public QueryItem<T1, T2> Current
        {
            get
            {
                if (!_filtered)
                {
                    if (_iterateFirst)
                    {
                        var entity =
                            _first!.GetEntity(_index);

                        ref var first =
                            ref _first.GetByIndex(_index);

                        ref var second =
                            ref _second!.Get(entity);

                        return new QueryItem<T1, T2>(
                            entity,
                            ref first,
                            ref second);
                    }

                    var secondEntity =
                        _second!.GetEntity(_index);

                    ref var secondComponent =
                        ref _second.GetByIndex(_index);

                    ref var firstComponent =
                        ref _first!.Get(secondEntity);

                    return new QueryItem<T1, T2>(
                        secondEntity,
                        ref firstComponent,
                        ref secondComponent);
                }

                if (ReferenceEquals(
                        _first,
                        _execution.DriveStorage))
                {
                    ref var first =
                        ref _first!.GetByIndex(_index);

                    ref var second =
                        ref _second!.Get(_currentEntity);

                    return new QueryItem<T1, T2>(
                        _currentEntity,
                        ref first,
                        ref second);
                }

                if (ReferenceEquals(
                        _second,
                        _execution.DriveStorage))
                {
                    ref var first =
                        ref _first!.Get(_currentEntity);

                    ref var second =
                        ref _second.GetByIndex(_index);

                    return new QueryItem<T1, T2>(
                        _currentEntity,
                        ref first,
                        ref second);
                }

                ref var filteredFirst =
                    ref _first!.Get(_currentEntity);

                ref var filteredSecond =
                    ref _second!.Get(_currentEntity);

                return new QueryItem<T1, T2>(
                    _currentEntity,
                    ref filteredFirst,
                    ref filteredSecond);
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
