
namespace Engine.Tests.ECS.Queries;

public sealed class QueryBuilderPairTests
{
    [Fact]
    public void BuildPair_FiltersRequiredAndExcludedComponents()
    {
        using var world = new Engine.ECS.World();

        var valid = world.CreateEntity();
        var disabled = world.CreateEntity();
        var missingVelocity = world.CreateEntity();

        world.Add(valid, new Position { Value = 10 });
        world.Add(valid, new Velocity { Value = 2 });
        world.Add(valid, new Active());

        world.Add(disabled, new Position { Value = 20 });
        world.Add(disabled, new Velocity { Value = 3 });
        world.Add(disabled, new Active());
        world.Add(disabled, new Disabled());

        world.Add(missingVelocity, new Position { Value = 30 });
        world.Add(missingVelocity, new Active());

        var query = world.QueryBuilder()
            .With<Active>()
            .Without<Disabled>()
            .Build<Position, Velocity>();

        var processed = 0;

        foreach (var item in query)
        {
            Assert.Equal(valid, item.Entity);

            item.First.Value += item.Second.Value;
            processed++;
        }

        Assert.Equal(1, processed);
        Assert.Equal(12, world.Get<Position>(valid).Value);
    }

    [Fact]
    public void BuildReadOnlyPair_DoesNotMarkComponentsDirty()
    {
        using var world = new Engine.ECS.World();

        var entity = world.CreateEntity();

        world.Add(entity, new Position { Value = 10 });
        world.Add(entity, new Velocity { Value = 2 });
        world.Add(entity, new Active());

        world.ClearDirty<Position>();
        world.ClearDirty<Velocity>();

        var positionVersion =
            world.GetWriteAccessVersion<Position>();

        var velocityVersion =
            world.GetWriteAccessVersion<Velocity>();

        var query = world.QueryBuilder()
            .With<Active>()
            .BuildReadOnly<Position, Velocity>();

        foreach (var item in query)
        {
            Assert.Equal(10, item.First.Value);
            Assert.Equal(2, item.Second.Value);
        }

        Assert.Equal(
            positionVersion,
            world.GetWriteAccessVersion<Position>());

        Assert.Equal(
            velocityVersion,
            world.GetWriteAccessVersion<Velocity>());

        Assert.True(world.GetDirtyEntities<Position>().IsEmpty);
        Assert.True(world.GetDirtyEntities<Velocity>().IsEmpty);
    }

    private struct Position
    {
        public int Value;
    }

    private struct Velocity
    {
        public int Value;
    }

    private struct Active { }
    private struct Disabled { }
}
