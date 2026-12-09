namespace Engine.Tests.ECS.Queries;

public sealed class QueryBuilderTripleTests
{
    [Fact]
    public void BuildTriple_FiltersRequiredAndExcludedComponents()
    {
        using var world = new Engine.ECS.World();

        var valid = world.CreateEntity();
        var missing = world.CreateEntity();
        var excluded = world.CreateEntity();

        world.Add(valid, new Position { Value = 10 });
        world.Add(valid, new Velocity { Value = 2 });
        world.Add(valid, new Health { Value = 3 });
        world.Add(valid, new Active());

        world.Add(missing, new Position { Value = 20 });
        world.Add(missing, new Velocity { Value = 5 });
        world.Add(missing, new Active());

        world.Add(excluded, new Position { Value = 30 });
        world.Add(excluded, new Velocity { Value = 5 });
        world.Add(excluded, new Health { Value = 10 });
        world.Add(excluded, new Active());
        world.Add(excluded, new Disabled());

        var query = world.QueryBuilder()
            .With<Active>()
            .Without<Disabled>()
            .Build<Position, Velocity, Health>();

        var processed = 0;

        foreach (var item in query)
        {
            Assert.Equal(valid, item.Entity);

            item.First.Value +=
                item.Second.Value +
                item.Third.Value;

            processed++;
        }

        Assert.Equal(1, processed);
        Assert.Equal(15, world.Get<Position>(valid).Value);
    }

    [Fact]
    public void BuildReadOnlyTriple_DoesNotMarkComponentsDirty()
    {
        using var world = new Engine.ECS.World();

        var entity = world.CreateEntity();

        world.Add(entity, new Position { Value = 10 });
        world.Add(entity, new Velocity { Value = 2 });
        world.Add(entity, new Health { Value = 3 });
        world.Add(entity, new Active());

        world.ClearDirty<Position>();
        world.ClearDirty<Velocity>();
        world.ClearDirty<Health>();

        var positionVersion = world.GetWriteAccessVersion<Position>();
        var velocityVersion = world.GetWriteAccessVersion<Velocity>();
        var healthVersion = world.GetWriteAccessVersion<Health>();

        var sum = 0;

        var query = world.QueryBuilder()
            .With<Active>()
            .BuildReadOnly<Position, Velocity, Health>();

        foreach (var item in query)
        {
            sum += item.First.Value;
            sum += item.Second.Value;
            sum += item.Third.Value;
        }

        Assert.Equal(15, sum);

        Assert.Equal(positionVersion, world.GetWriteAccessVersion<Position>());
        Assert.Equal(velocityVersion, world.GetWriteAccessVersion<Velocity>());
        Assert.Equal(healthVersion, world.GetWriteAccessVersion<Health>());

        Assert.True(world.GetDirtyEntities<Position>().IsEmpty);
        Assert.True(world.GetDirtyEntities<Velocity>().IsEmpty);
        Assert.True(world.GetDirtyEntities<Health>().IsEmpty);
    }

    private struct Position
    {
        public int Value;
    }

    private struct Velocity
    {
        public int Value;
    }

    private struct Health
    {
        public int Value;
    }

    private struct Active { }
    private struct Disabled { }
}