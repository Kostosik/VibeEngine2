using Engine.Core.Math;
using Engine.ECS;
using Engine.ECS.Components;
using Engine.ECS.Entities;
using Engine.Physics.Components;
using Engine.Physics.Queries;
using Engine.Physics.Shapes;

namespace Engine.Tests.Physics;

public sealed class PhysicsQueryOverlap2DTests
{

    [Fact]
    public void OverlapPoint_RefreshesIndexAfterTransformChange()
    {
        using var world = new World();

        var entity = world.CreateEntity();

        world.Add(
            entity,
            new WorldTransform2D(FixedVector2.Zero));

        world.Add(
            entity,
            new Collider2D(new CircleShape2D(Fixed32.One)));

        var query = new PhysicsQuery2D(world);
        var results = new List<EntityId>();

        query.OverlapPoint(FixedVector2.Zero, results);

        Assert.Equal(new[] { entity }, results);

        ref var transform =
            ref world.Get<WorldTransform2D>(entity);

        transform.Position = new FixedVector2(
            Fixed32.FromInt(5),
            Fixed32.Zero);

        query.OverlapPoint(FixedVector2.Zero, results);

        Assert.Empty(results);

        query.OverlapPoint(
            new FixedVector2(Fixed32.FromInt(5), Fixed32.Zero),
            results);

        Assert.Equal(new[] { entity }, results);
    }

    [Fact]
    public void OverlapPoint_RefreshesIndexAfterColliderRemoved()
    {
        using var world = new World();

        var entity = world.CreateEntity();

        world.Add(
            entity,
            new WorldTransform2D(FixedVector2.Zero));

        world.Add(
            entity,
            new Collider2D(new CircleShape2D(Fixed32.One)));

        var query = new PhysicsQuery2D(world);
        var results = new List<EntityId>();

        query.OverlapPoint(FixedVector2.Zero, results);

        Assert.Equal(new[] { entity }, results);

        Assert.True(world.Remove<Collider2D>(entity));

        query.OverlapPoint(FixedVector2.Zero, results);

        Assert.Empty(results);
    }

    [Fact]
    public void OverlapPoint_RefreshesIndexAfterColliderAdded()
    {
        using var world = new World();

        var query = new PhysicsQuery2D(world);
        var results = new List<EntityId>();

        // Инициализируем индекс на пустом мире.
        query.OverlapPoint(FixedVector2.Zero, results);
        Assert.Empty(results);

        // Добавляем коллайдер уже после построения индекса.
        var entity = world.CreateEntity();

        world.Add(
            entity,
            new WorldTransform2D(FixedVector2.Zero));

        world.Add(
            entity,
            new Collider2D(new CircleShape2D(Fixed32.One)));

        query.OverlapPoint(FixedVector2.Zero, results);

        Assert.Equal(new[] { entity }, results);
    }

    [Fact]
    public void OverlapBounds_FindsRotatedPolygon()
    {
        using var world =
            new World();

        var entity =
            world.CreateEntity();

        world.Add(
            entity,
            new WorldTransform2D(
                new FixedVector2(
                    Fixed32.FromInt(2),
                    Fixed32.Zero))
            {
                Rotation =
                    Fixed32.Pi /
                    Fixed32.FromInt(4)
            });

        world.Add(
            entity,
            new Collider2D(
                new PolygonShape2D(
                    new[]
                    {
                    new FixedVector2(
                        Fixed32.FromInt(-1),
                        Fixed32.FromInt(-1)),

                    new FixedVector2(
                        Fixed32.One,
                        Fixed32.FromInt(-1)),

                    new FixedVector2(
                        Fixed32.One,
                        Fixed32.One),

                    new FixedVector2(
                        Fixed32.FromInt(-1),
                        Fixed32.One)
                    })));

        var query =
            new PhysicsQuery2D(
                world);

        var results =
            new List<EntityId>();

        query.OverlapBounds(
            new FixedBounds2(
                new FixedVector2(
                    Fixed32.FromFloat(0.5f),
                    Fixed32.FromFloat(-0.5f)),

                new FixedVector2(
                    Fixed32.FromInt(2),
                    Fixed32.FromFloat(0.5f))),
            results);

        Assert.Single(
            results);

        Assert.Equal(
            entity,
            results[0]);
    }

    [Fact]
    public void OverlapPoint_FindsContainingCircle()
    {
        var world =
            new World();

        var entity =
            world.CreateEntity();

        world.Add(
            entity,
            new WorldTransform2D(
                FixedVector2.Zero));

        world.Add(
            entity,
            new Collider2D(
                new CircleShape2D(
                    Fixed32.One)));

        var query =
            new PhysicsQuery2D(
                world);

        var results =
            new List<EntityId>();

        query.OverlapPoint(
            FixedVector2.Zero,
            results);

        Assert.Single(
            results);

        Assert.Equal(
            entity,
            results[0]);
    }

    [Fact]
    public void OverlapPoint_DoesNotFindSeparatedCollider()
    {
        var world =
            new World();

        var entity =
            world.CreateEntity();

        world.Add(
            entity,
            new WorldTransform2D(
                new FixedVector2(
                    Fixed32.FromInt(3),
                    Fixed32.Zero)));

        world.Add(
            entity,
            new Collider2D(
                new CircleShape2D(
                    Fixed32.One)));

        var query =
            new PhysicsQuery2D(
                world);

        var results =
            new List<EntityId>();

        query.OverlapPoint(
            FixedVector2.Zero,
            results);

        Assert.Empty(
            results);
    }

    [Fact]
    public void OverlapPoint_FindsPolygon()
    {
        var world =
            new World();

        var entity =
            world.CreateEntity();

        world.Add(
            entity,
            new WorldTransform2D(
                FixedVector2.Zero));

        world.Add(
            entity,
            new Collider2D(
                new PolygonShape2D(
                    new[]
                    {
                        new FixedVector2(
                            Fixed32.FromInt(-1),
                            Fixed32.FromInt(-1)),

                        new FixedVector2(
                            Fixed32.One,
                            Fixed32.FromInt(-1)),

                        new FixedVector2(
                            Fixed32.One,
                            Fixed32.One),

                        new FixedVector2(
                            Fixed32.FromInt(-1),
                            Fixed32.One)
                    })));

        var query =
            new PhysicsQuery2D(
                world);

        var results =
            new List<EntityId>();

        query.OverlapPoint(
            FixedVector2.Zero,
            results);

        Assert.Single(
            results);

        Assert.Equal(
            entity,
            results[0]);
    }

    [Fact]
    public void OverlapBounds_ReturnsIntersectingColliders()
    {
        var world =
            new World();

        var first =
            world.CreateEntity();

        var second =
            world.CreateEntity();

        world.Add(
            first,
            new WorldTransform2D(
                new FixedVector2(
                    Fixed32.FromInt(1),
                    Fixed32.Zero)));

        world.Add(
            second,
            new WorldTransform2D(
                new FixedVector2(
                    Fixed32.FromInt(5),
                    Fixed32.Zero)));

        world.Add(
            first,
            new Collider2D(
                new CircleShape2D(
                    Fixed32.One)));

        world.Add(
            second,
            new Collider2D(
                new CircleShape2D(
                    Fixed32.One)));

        var query =
            new PhysicsQuery2D(
                world);

        var results =
            new List<EntityId>();

        query.OverlapBounds(
            new FixedBounds2(
                new FixedVector2(
                    Fixed32.Zero,
                    Fixed32.FromInt(-1)),

                new FixedVector2(
                    Fixed32.FromInt(2),
                    Fixed32.One)),
            results);

        Assert.Single(
            results);

        Assert.Equal(
            first,
            results[0]);
    }

    [Fact]
    public void OverlapBounds_ExcludesTriggersByDefault()
    {
        var world =
            new World();

        var entity =
            world.CreateEntity();

        world.Add(
            entity,
            new WorldTransform2D(
                FixedVector2.Zero));

        var collider =
            new Collider2D(
                new CircleShape2D(
                    Fixed32.One));

        collider.IsTrigger =
            true;

        world.Add(
            entity,
            collider);

        var query =
            new PhysicsQuery2D(
                world);

        var results =
            new List<EntityId>();

        query.OverlapBounds(
            new FixedBounds2(
                new FixedVector2(
                    Fixed32.FromInt(-2),
                    Fixed32.FromInt(-2)),

                new FixedVector2(
                    Fixed32.FromInt(2),
                    Fixed32.FromInt(2))),
            results);

        Assert.Empty(
            results);
    }

    [Theory]
    [InlineData(PhysicsShapeType.Aabb, false)]
    [InlineData(PhysicsShapeType.Circle, false)]
    [InlineData(PhysicsShapeType.Polygon, false)]
    [InlineData(PhysicsShapeType.Polygon, true)]
    public void Queries_UseWorldScale(PhysicsShapeType shapeType, bool reflected)
    {
        using var world = new World();
        var entity = world.CreateEntity();

        var collider = shapeType switch
        {
            PhysicsShapeType.Aabb => new Collider2D(new AabbShape2D(Vector(2, 2))),
            PhysicsShapeType.Circle => new Collider2D(new CircleShape2D(Fixed32.One)),
            PhysicsShapeType.Polygon => new Collider2D(new PolygonShape2D(new[]
            {
                Vector(reflected ? 0 : -1, -1),
                Vector(1, -1),
                Vector(1, 1),
                Vector(reflected ? 0 : -1, 1)
            })),
            _ => throw new ArgumentOutOfRangeException(nameof(shapeType))
        };

        world.Add(entity, collider);
        world.Add(entity, new WorldTransform2D(FixedVector2.Zero)
        {
            Scale = Vector(reflected ? -3 : 3, 1)
        });

        var query = new PhysicsQuery2D(world);
        var results = new List<EntityId>();

        Assert.True(query.Raycast(Vector(-5, 0), Vector(1, 0), Fixed32.FromInt(10), out var hit));
        Assert.Equal(entity, hit.Entity);
        Assert.Equal(Fixed32.FromInt(2), hit.Distance);

        query.OverlapPoint(Vector(-2.5f, 0), results);
        Assert.Equal(new[] { entity }, results);

        query.OverlapBounds(new FixedBounds2(Vector(-2.75f, -0.25f), Vector(-2.25f, 0.25f)), results);
        Assert.Equal(new[] { entity }, results);

        if (reflected)
        {
            query.OverlapPoint(Vector(0.5f, 0), results);
            Assert.Empty(results);
        }

        Assert.Equal(collider.Shape, world.GetReadOnly<Collider2D>(entity).Shape);
    }

    [Theory]
    [InlineData(1, 3)]
    [InlineData(2, 6)]
    [InlineData(-2, -6)]
    public void Queries_UseRotatedAndScaledOffset(int scaleX, int centerY)
    {
        using var world = new World();
        var entity = world.CreateEntity();

        var collider = new Collider2D(new CircleShape2D(Fixed32.FromFloat(0.5f)))
        {
            Offset = Vector(3, 0)
        };

        world.Add(entity, collider);
        world.Add(entity, new WorldTransform2D(FixedVector2.Zero)
        {
            Scale = Vector(scaleX, 1),
            Rotation = Fixed32.HalfPi
        });

        var query = new PhysicsQuery2D(world);
        var results = new List<EntityId>();
        var point = Vector(0, centerY);

        Assert.True(query.Raycast(Vector(-4, centerY), Vector(1, 0), Fixed32.FromInt(8), out var hit));
        Assert.Equal(entity, hit.Entity);

        query.OverlapPoint(point, results);
        Assert.Equal(new[] { entity }, results);

        query.OverlapBounds(new FixedBounds2(
            Vector(-0.25f, centerY - 0.25f),
            Vector(0.25f, centerY + 0.25f)), results);
        Assert.Equal(new[] { entity }, results);

        var stored = world.GetReadOnly<Collider2D>(entity);
        Assert.Equal(collider.Shape, stored.Shape);
        Assert.Equal(collider.Offset, stored.Offset);
    }

    [Fact]
    public void Queries_RefreshIndexWhenScaleChangesAndExcludeZeroScale()
    {
        using var world = new World();
        var entity = world.CreateEntity();
        world.Add(entity, new Collider2D(new CircleShape2D(Fixed32.One)));
        world.Add(entity, new WorldTransform2D(FixedVector2.Zero));

        var query = new PhysicsQuery2D(world);
        var results = new List<EntityId>();

        query.OverlapPoint(Vector(2.5f, 0), results);
        Assert.Empty(results);

        world.Get<WorldTransform2D>(entity).Scale = Vector(3, 1);
        query.OverlapPoint(Vector(2.5f, 0), results);
        Assert.Equal(new[] { entity }, results);

        world.Get<WorldTransform2D>(entity).Scale = Vector(0, 1);
        Assert.False(query.Raycast(Vector(-2, 0), Vector(1, 0), Fixed32.FromInt(4), out _));
        query.OverlapPoint(FixedVector2.Zero, results);
        Assert.Empty(results);
        query.OverlapBounds(new FixedBounds2(Vector(-1, -1), Vector(1, 1)), results);
        Assert.Empty(results);

        world.Get<WorldTransform2D>(entity).Scale = FixedVector2.One;
        query.OverlapPoint(FixedVector2.Zero, results);
        Assert.Equal(new[] { entity }, results);
    }

    [Theory]
    [InlineData(2u, false, false, true)]
    [InlineData(1u, false, false, false)]
    [InlineData(2u, true, false, false)]
    [InlineData(2u, true, true, true)]
    public void Queries_FilterByQueryLayerMaskNotTargetCollisionMask(
        uint layerMask, bool isTrigger, bool includeTriggers, bool expected)
    {
        using var world = new World();
        var entity = world.CreateEntity();
        world.Add(entity, new Collider2D(new CircleShape2D(Fixed32.One))
        {
            CollisionLayer = 2u,
            CollisionMask = 0u,
            IsTrigger = isTrigger
        });
        world.Add(entity, new WorldTransform2D(FixedVector2.Zero));

        var query = new PhysicsQuery2D(world);
        var results = new List<EntityId>();

        Assert.Equal(expected, query.Raycast(Vector(-2, 0), Vector(1, 0),
            Fixed32.FromInt(4), out _, layerMask, includeTriggers));

        query.OverlapPoint(FixedVector2.Zero, results, layerMask, includeTriggers);
        Assert.Equal(expected, results.Contains(entity));

        query.OverlapBounds(new FixedBounds2(Vector(-1, -1), Vector(1, 1)),
            results, layerMask, includeTriggers);
        Assert.Equal(expected, results.Contains(entity));
    }

    private static FixedVector2 Vector(float x, float y) =>
        new(Fixed32.FromFloat(x), Fixed32.FromFloat(y));
}