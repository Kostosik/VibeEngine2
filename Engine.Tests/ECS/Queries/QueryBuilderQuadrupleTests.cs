namespace Engine.Tests.ECS.Queries;

public sealed class QueryBuilderQuadrupleTests
{
    [Fact]
    public void BuildQuadruple_FiltersAndReturnsAllFourComponents()
    {
        using var world = new Engine.ECS.World();

        var valid = world.CreateEntity();
        var missing = world.CreateEntity();
        var excluded = world.CreateEntity();

        world.Add(valid, new Position { Value = 10 });
        world.Add(valid, new Velocity { Value = 2 });
        world.Add(valid, new Health { Value = 3 });
        world.Add(valid, new Armor { Value = 4 });
        world.Add(valid, new Active());

        world.Add(missing, new Position { Value = 20 });
        world.Add(missing, new Velocity { Value = 5 });
        world.Add(missing, new Health { Value = 6 });
        world.Add(missing, new Active());

        world.Add(excluded, new Position { Value = 30 });
        world.Add(excluded, new Velocity { Value = 5 });
        world.Add(excluded, new Health { Value = 6 });
        world.Add(excluded, new Armor { Value = 4 });
        world.Add(excluded, new Active());
        world.Add(excluded, new Disabled());

        var query = world.QueryBuilder()
            .With<Active>()
            .Without<Disabled>()
            .Build<Position, Velocity, Health, Armor>();

        var processed = 0;

        foreach (var item in query)
        {
            Assert.Equal(valid, item.Entity);

            item.First.Value += item.Second.Value;
            item.Third.Value += item.Fourth.Value;

            processed++;
        }

        Assert.Equal(1, processed);
        Assert.Equal(12, world.Get<Position>(valid).Value);
        Assert.Equal(7, world.Get<Health>(valid).Value);
    }

    [Fact]
    public void BuildReadOnlyQuadruple_DoesNotMarkComponentsDirty()
    {
        using var world = new Engine.ECS.World();

        var entity = world.CreateEntity();

        world.Add(entity, new Position { Value = 10 });
        world.Add(entity, new Velocity { Value = 2 });
        world.Add(entity, new Health { Value = 3 });
        world.Add(entity, new Armor { Value = 4 });
        world.Add(entity, new Active());

        world.ClearDirty<Position>();
        world.ClearDirty<Velocity>();
        world.ClearDirty<Health>();
        world.ClearDirty<Armor>();

        var versions = new[]
        {
            world.GetWriteAccessVersion<Position>(),
            world.GetWriteAccessVersion<Velocity>(),
            world.GetWriteAccessVersion<Health>(),
            world.GetWriteAccessVersion<Armor>()
        };

        var query = world.QueryBuilder()
            .With<Active>()
            .BuildReadOnly<Position, Velocity, Health, Armor>();

        var sum = 0;

        foreach (var item in query)
        {
            sum += item.First.Value;
            sum += item.Second.Value;
            sum += item.Third.Value;
            sum += item.Fourth.Value;
        }

        Assert.Equal(19, sum);

        Assert.Equal(
            versions[0],
            world.GetWriteAccessVersion<Position>());
        Assert.Equal(
            versions[1],
            world.GetWriteAccessVersion<Velocity>());
        Assert.Equal(
            versions[2],
            world.GetWriteAccessVersion<Health>());
        Assert.Equal(
            versions[3],
            world.GetWriteAccessVersion<Armor>());

        Assert.True(world.GetDirtyEntities<Position>().IsEmpty);
        Assert.True(world.GetDirtyEntities<Velocity>().IsEmpty);
        Assert.True(world.GetDirtyEntities<Health>().IsEmpty);
        Assert.True(world.GetDirtyEntities<Armor>().IsEmpty);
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

    private struct Armor
    {
        public int Value;
    }

    private struct Active { }
    private struct Disabled { }
}