using Engine.ECS;
using Engine.ECS.Components;
using Engine.ECS.Entities;

namespace Engine.ECS.Queries;

public readonly ref struct QueryItem<T1, T2, T3>
    where T1 : struct
    where T2 : struct
    where T3 : struct
{
    private readonly ref T1 _first;
    private readonly ref T2 _second;
    private readonly ref T3 _third;

    public EntityId Entity { get; }

    public ref T1 First => ref _first;
    public ref T2 Second => ref _second;
    public ref T3 Third => ref _third;

    internal QueryItem(
        EntityId entity,
        ref T1 first,
        ref T2 second,
        ref T3 third)
    {
        Entity = entity;
        _first = ref first;
        _second = ref second;
        _third = ref third;
    }
}

public readonly struct Query<T1, T2, T3>
    where T1 : struct
    where T2 : struct
    where T3 : struct
{
    private readonly World _world;
    private readonly QueryPlan _plan;

    internal Query(World world, QueryPlan plan)
    {
        _world = world;
        _plan = plan;
    }

    public Enumerator GetEnumerator()
    {
        if (!_plan.TryPrepare(out var execution))
        {
            return new Enumerator(
                execution,
                null,
                null,
                null);
        }

        if (!_world.TryGetStorage<T1>(out var first) ||
            !_world.TryGetStorage<T2>(out var second) ||
            !_world.TryGetStorage<T3>(out var third))
        {
            throw new InvalidOperationException(
                "Query plan storage bindings are inconsistent.");
        }

        return new Enumerator(
            execution,
            first,
            second,
            third);
    }

    public ref struct Enumerator
    {
        private readonly QueryExecution _execution;

        private readonly ComponentStorage<T1>? _first;
        private readonly ComponentStorage<T2>? _second;
        private readonly ComponentStorage<T3>? _third;

        private int _index;

        internal Enumerator(
            QueryExecution execution,
            ComponentStorage<T1>? first,
            ComponentStorage<T2>? second,
            ComponentStorage<T3>? third)
        {
            _execution = execution;

            _first = first;
            _second = second;
            _third = third;

            _index = -1;
        }

        public QueryItem<T1, T2, T3> Current
        {
            get
            {
                var driveStorage =
                    _execution.DriveStorage!;

                var entity =
                    driveStorage.GetEntity(_index);

                ref var first = ref (
                    ReferenceEquals(_first, driveStorage)
                        ? ref _first!.GetByIndex(_index)
                        : ref _first!.Get(entity));

                ref var second = ref (
                    ReferenceEquals(_second, driveStorage)
                        ? ref _second!.GetByIndex(_index)
                        : ref _second!.Get(entity));

                ref var third = ref (
                    ReferenceEquals(_third, driveStorage)
                        ? ref _third!.GetByIndex(_index)
                        : ref _third!.Get(entity));

                return new QueryItem<T1, T2, T3>(
                    entity,
                    ref first,
                    ref second,
                    ref third);
            }
        }

        public bool MoveNext()
        {
            var driveStorage =
                _execution.DriveStorage;

            if (driveStorage is null)
            {
                return false;
            }

            while (++_index < driveStorage.Count)
            {
                var entity =
                    driveStorage.GetEntity(_index);

                if (_execution.Matches(entity))
                {
                    return true;
                }
            }

            return false;
        }
    }
}