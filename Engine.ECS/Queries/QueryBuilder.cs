
using Engine.ECS;

namespace Engine.ECS.Queries;

public sealed class QueryBuilder
{
    private readonly World _world;

    private readonly HashSet<Type> _required = new();
    private readonly HashSet<Type> _excluded = new();

    internal QueryBuilder(World world)
    {
        _world = world;
    }

    public QueryBuilder With<T>()
        where T : struct
    {
        var type = typeof(T);

        if (_excluded.Contains(type))
        {
            throw new InvalidOperationException(
                $"Component '{type.Name}' is already excluded.");
        }

        _required.Add(type);

        return this;
    }

    public QueryBuilder Without<T>()
        where T : struct
    {
        var type = typeof(T);

        if (_required.Contains(type))
        {
            throw new InvalidOperationException(
                $"Component '{type.Name}' is already required.");
        }

        _excluded.Add(type);

        return this;
    }

    public Query<T1, T2, T3, T4> Build<T1, T2, T3, T4>()
    where T1 : struct
    where T2 : struct
    where T3 : struct
    where T4 : struct
    {
        return new Query<T1, T2, T3, T4>(
            _world,
            CreatePlan(
                typeof(T1),
                typeof(T2),
                typeof(T3),
                typeof(T4)));
    }

    public ReadOnlyQuery<T1, T2, T3, T4> BuildReadOnly<T1, T2, T3, T4>()
        where T1 : struct
        where T2 : struct
        where T3 : struct
        where T4 : struct
    {
        return new ReadOnlyQuery<T1, T2, T3, T4>(
            _world,
            CreatePlan(
                typeof(T1),
                typeof(T2),
                typeof(T3),
                typeof(T4)));
    }

    public Query<T1, T2, T3> Build<T1, T2, T3>()
    where T1 : struct
    where T2 : struct
    where T3 : struct
    {
        return new Query<T1, T2, T3>(
            _world,
            CreatePlan(
                typeof(T1),
                typeof(T2),
                typeof(T3)));
    }

    public ReadOnlyQuery<T1, T2, T3> BuildReadOnly<T1, T2, T3>()
        where T1 : struct
        where T2 : struct
        where T3 : struct
    {
        return new ReadOnlyQuery<T1, T2, T3>(
            _world,
            CreatePlan(
                typeof(T1),
                typeof(T2),
                typeof(T3)));
    }

    public Query<T1, T2> Build<T1, T2>()
        where T1 : struct
        where T2 : struct
    {
        return new Query<T1, T2>(
            _world,
            CreatePlan(
                typeof(T1),
                typeof(T2)));
    }

    public ReadOnlyQuery<T1, T2> BuildReadOnly<T1, T2>()
        where T1 : struct
        where T2 : struct
    {
        return new ReadOnlyQuery<T1, T2>(
            _world,
            CreatePlan(
                typeof(T1),
                typeof(T2)));
    }


    public Query<T> Build<T>()
        where T : struct
    {
        return new Query<T>(
            _world,
            CreatePlan(typeof(T)));
    }

    public ReadOnlyQuery<T> BuildReadOnly<T>()
        where T : struct
    {
        return new ReadOnlyQuery<T>(
            _world,
            CreatePlan(typeof(T)));
    }

    private QueryPlan CreatePlan(params Type[] resultTypes)
    {
        _world.EnsureQueryAccess();

        var required = new HashSet<Type>(_required);
        var resultTypesSet = new HashSet<Type>();

        foreach (var type in resultTypes)
        {
            if (!resultTypesSet.Add(type))
            {
                throw new InvalidOperationException(
                    $"Component '{type.Name}' appears more than once in query output.");
            }

            if (_excluded.Contains(type))
            {
                throw new InvalidOperationException(
                    $"Component '{type.Name}' cannot be both excluded and selected.");
            }

            required.Add(type);
        }

        return new QueryPlan(
            _world,
            required.ToArray(),
            _excluded.ToArray());
    }
}
