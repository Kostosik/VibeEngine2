using Engine.ECS;
using Engine.ECS.Components;
using Engine.ECS.Entities;

namespace Engine.ECS.Queries;

public readonly ref struct ReadOnlyQueryItem<T1, T2, T3>
    where T1 : struct
    where T2 : struct
    where T3 : struct
{
    private readonly ref readonly T1 _first;
    private readonly ref readonly T2 _second;
    private readonly ref readonly T3 _third;

    public EntityId Entity { get; }

    public ref readonly T1 First => ref _first;
    public ref readonly T2 Second => ref _second;
    public ref readonly T3 Third => ref _third;

    internal ReadOnlyQueryItem(
        EntityId entity,
        ref readonly T1 first,
        ref readonly T2 second,
        ref readonly T3 third)
    {
        Entity = entity;

        _first = ref first;
        _second = ref second;
        _third = ref third;
    }
}

public readonly struct ReadOnlyQuery<T1, T2, T3>
    where T1 : struct
    where T2 : struct
    where T3 : struct
{
    private readonly World _world;
    private readonly QueryPlan _plan;

    internal ReadOnlyQuery(World world, QueryPlan plan)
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

        public ReadOnlyQueryItem<T1, T2, T3> Current
        {
            get
            {
                var driveStorage =
                    _execution.DriveStorage!;

                var entity =
                    driveStorage.GetEntity(_index);

                ref readonly var first = ref (
                    ReferenceEquals(_first, driveStorage)
                        ? ref _first!.GetByIndexReadOnly(_index)
                        : ref _first!.GetReadOnly(entity));

                ref readonly var second = ref (
                    ReferenceEquals(_second, driveStorage)
                        ? ref _second!.GetByIndexReadOnly(_index)
                        : ref _second!.GetReadOnly(entity));

                ref readonly var third = ref (
                    ReferenceEquals(_third, driveStorage)
                        ? ref _third!.GetByIndexReadOnly(_index)
                        : ref _third!.GetReadOnly(entity));

                return new ReadOnlyQueryItem<T1, T2, T3>(
                    entity,
                    in first,
                    in second,
                    in third);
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