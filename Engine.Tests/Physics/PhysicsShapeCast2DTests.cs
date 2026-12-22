using Engine.Core.Math;
using Engine.ECS;
using Engine.ECS.Components;
using Engine.ECS.Entities;
using Engine.Physics.Components;
using Engine.Physics.Queries;
using Engine.Physics.Shapes;

namespace Engine.Tests.Physics;

public sealed class PhysicsShapeCast2DTests
{
    [Theory]
    [InlineData(PhysicsShapeType.Aabb, PhysicsShapeType.Aabb)]
    [InlineData(PhysicsShapeType.Aabb, PhysicsShapeType.Circle)]
    [InlineData(PhysicsShapeType.Aabb, PhysicsShapeType.Polygon)]
    [InlineData(PhysicsShapeType.Circle, PhysicsShapeType.Aabb)]
    [InlineData(PhysicsShapeType.Circle, PhysicsShapeType.Circle)]
    [InlineData(PhysicsShapeType.Circle, PhysicsShapeType.Polygon)]
    [InlineData(PhysicsShapeType.Polygon, PhysicsShapeType.Aabb)]
    [InlineData(PhysicsShapeType.Polygon, PhysicsShapeType.Circle)]
    [InlineData(PhysicsShapeType.Polygon, PhysicsShapeType.Polygon)]
    public void ShapeCast_HitsAllDirectedPairs(PhysicsShapeType moving, PhysicsShapeType target)
    {
        using var world = new World();
        var obstacle = Add(world, Shape(target), V(5, 0));
        var query = new PhysicsQuery2D(world);

        Assert.True(query.ShapeCast(Shape(moving), Start(0, 0), V(8, 0), out var hit));
        Assert.Equal(obstacle, hit.Entity);
        Assert.Equal(V(-1, 0), hit.Normal);
        Assert.Equal(Fixed32.FromRatio(3, 8), hit.Fraction);
        Assert.InRange(hit.SafeFraction.RawValue, hit.Fraction.RawValue - 2, hit.Fraction.RawValue);
        Assert.InRange(hit.SafeTranslation.X.RawValue, 3 * 65536 - 16, 3 * 65536);
        Assert.Equal(Fixed32.Zero, hit.SafeTranslation.Y);
        Assert.False(hit.StartedOverlapping);
    }

    [Fact]
    public void ShapeCast_DoesNotTunnelThroughSingleRawUnitWall()
    {
        using var world = new World();
        var wall = new Collider2D(new AabbShape2D(new FixedVector2(Fixed32.Epsilon, Fixed32.FromInt(4))));
        var entity = Add(world, wall, new FixedVector2(Fixed32.FromInt(4) + Fixed32.Epsilon, Fixed32.Zero));
        var query = new PhysicsQuery2D(world);

        Assert.True(query.ShapeCast(Shape(PhysicsShapeType.Aabb), Start(0, 0), V(8, 0), out var hit));
        Assert.Equal(entity, hit.Entity);
        Assert.Equal(Fixed32.FromRatio(3, 8), hit.Fraction);
        Assert.True(hit.SafeTranslation.X <= Fixed32.FromInt(3));
    }

    [Fact]
    public void ShapeCast_CircleContactShorterThanFixed32FractionQuantum()
    {
        using var world = new World();
        var circle = new Collider2D(new CircleShape2D(Fixed32.Epsilon));
        var entity = Add(world, circle, V(0, 0));
        var query = new PhysicsQuery2D(world);

        Assert.True(query.ShapeCast(circle, Start(-10000, 0), V(20000, 0), out var hit));
        Assert.Equal(entity, hit.Entity);
        Assert.Equal(Fixed32.Half, hit.Fraction);
        Assert.Equal(V(-1, 0), hit.Normal);
        Assert.True(hit.SafeTranslation.X < Fixed32.FromInt(10000));
    }

    [Fact]
    public void ShapeCast_DoesNotHitOutsideRoundedAabbCorner()
    {
        using var world = new World();
        Add(world, Shape(PhysicsShapeType.Aabb), V(0, 0));
        var query = new PhysicsQuery2D(world);

        Assert.False(query.ShapeCast(Shape(PhysicsShapeType.Circle),
            Start(2.25, 1.75), V(-0.5, 0), out _));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ShapeCast_CircleHitsVertexWithObliqueNormal(bool reversed)
    {
        using var world = new World();
        var circle = Shape(PhysicsShapeType.Circle);
        var polygon = Shape(PhysicsShapeType.Polygon);
        var entity = Add(world, reversed ? circle : polygon, reversed ? V(3, 1.6) : V(0, 0));
        var query = new PhysicsQuery2D(world);

        Assert.True(query.ShapeCast(reversed ? polygon : circle,
            reversed ? Start(0, 0) : Start(3, 1.6),
            reversed ? V(2, 0) : V(-2, 0), out var hit));
        Assert.Equal(entity, hit.Entity);
        Assert.InRange(hit.Fraction.RawValue, Fixed32.FromDouble(0.6).RawValue - 2, Fixed32.FromDouble(0.6).RawValue + 2);
        Assert.InRange(hit.Normal.X.RawValue, Fixed32.FromDouble(reversed ? -0.8 : 0.8).RawValue - 3,
            Fixed32.FromDouble(reversed ? -0.8 : 0.8).RawValue + 3);
        Assert.InRange(hit.Normal.Y.RawValue, Fixed32.FromDouble(reversed ? -0.6 : 0.6).RawValue - 3,
            Fixed32.FromDouble(reversed ? -0.6 : 0.6).RawValue + 3);
    }

    [Fact]
    public void ShapeCast_CircleGrazingAtMidpathIsAHit()
    {
        using var world = new World();
        Add(world, Shape(PhysicsShapeType.Circle), V(0, 0));
        var query = new PhysicsQuery2D(world);

        Assert.True(query.ShapeCast(Shape(PhysicsShapeType.Circle), Start(-3, 2), V(6, 0), out var hit));
        Assert.Equal(Fixed32.Half, hit.Fraction);
        Assert.Equal(V(0, 1), hit.Normal);
    }

    [Theory]
    [InlineData(PhysicsShapeType.Aabb, PhysicsShapeType.Aabb)]
    [InlineData(PhysicsShapeType.Circle, PhysicsShapeType.Circle)]
    [InlineData(PhysicsShapeType.Circle, PhysicsShapeType.Polygon)]
    [InlineData(PhysicsShapeType.Polygon, PhysicsShapeType.Circle)]
    public void ShapeCast_InitialTouchOnlyBlocksInwardMotion(PhysicsShapeType moving, PhysicsShapeType target)
    {
        using var world = new World();
        Add(world, Shape(target), V(2, 0));
        var query = new PhysicsQuery2D(world);
        var shape = Shape(moving);

        Assert.True(query.ShapeCast(shape, Start(0, 0), V(1, 0), out var hit));
        Assert.False(hit.StartedOverlapping);
        Assert.Equal(Fixed32.Zero, hit.Fraction);
        Assert.Equal(V(-1, 0), hit.Normal);
        Assert.Equal(FixedVector2.Zero, hit.SafeTranslation);
        Assert.False(query.ShapeCast(shape, Start(0, 0), V(-1, 0), out _));
        Assert.False(query.ShapeCast(shape, Start(0, 0), V(0, 1), out _));
        Assert.False(query.ShapeCast(shape, Start(0, 0), V(0, 0), out _));
    }

    [Theory]
    [InlineData(PhysicsShapeType.Aabb, PhysicsShapeType.Polygon)]
    [InlineData(PhysicsShapeType.Circle, PhysicsShapeType.Circle)]
    [InlineData(PhysicsShapeType.Circle, PhysicsShapeType.Polygon)]
    public void ShapeCast_InitialOverlapBlocksEvenWithZeroMotion(PhysicsShapeType moving, PhysicsShapeType target)
    {
        using var world = new World();
        Add(world, Shape(target), V(0, 0));
        var query = new PhysicsQuery2D(world);

        Assert.True(query.ShapeCast(Shape(moving), Start(0, 0), V(0, 0), out var hit));
        Assert.True(hit.StartedOverlapping);
        Assert.Equal(Fixed32.Zero, hit.Fraction);
        Assert.Equal(Fixed32.Zero, hit.SafeFraction);
        Assert.Equal(FixedVector2.Zero, hit.SafeTranslation);
    }

    [Fact]
    public void ShapeCast_InitialCornerTouchCanMoveAlongOtherAxis()
    {
        using var world = new World();
        Add(world, Shape(PhysicsShapeType.Aabb), V(2, 2));
        var query = new PhysicsQuery2D(world);
        Assert.False(query.ShapeCast(Shape(PhysicsShapeType.Aabb), Start(0, 0), V(1, 0), out _));
        Assert.True(query.ShapeCast(Shape(PhysicsShapeType.Aabb), Start(0, 0), V(1, 1), out var hit));
        Assert.Equal(Fixed32.Zero, hit.Fraction);
    }

    [Fact]
    public void ShapeCast_FiltersAndExcludesFullEntityId()
    {
        using var world = new World();
        var shape = Shape(PhysicsShapeType.Aabb);
        var self = Add(world, shape, V(0, 0));
        var disabled = shape; disabled.Enabled = false;
        Add(world, disabled, V(0, 0));
        var trigger = shape; trigger.IsTrigger = true;
        Add(world, trigger, V(3, 0));
        var filtered = shape; filtered.CollisionLayer = 2;
        Add(world, filtered, V(4, 0));
        var target = shape; target.CollisionMask = 0;
        var expected = Add(world, target, V(6, 0));
        var query = new PhysicsQuery2D(world);

        Assert.True(query.ShapeCast(shape, Start(0, 0), V(8, 0), out var hit, layerMask: 1, excludeEntity: self));
        Assert.Equal(expected, hit.Entity);
        Assert.Equal(Fixed32.Half, hit.Fraction);
        Assert.True(query.ShapeCast(shape, Start(0, 0), V(8, 0), out var withTriggers, layerMask: 1,
            includeTriggers: true, excludeEntity: self));
        Assert.Equal(Fixed32.FromRatio(1, 8), withTriggers.Fraction);
        Assert.True(query.ShapeCast(shape, Start(0, 0), V(8, 0), out var otherLayer, layerMask: 2, excludeEntity: self));
        Assert.Equal(Fixed32.FromRatio(1, 4), otherLayer.Fraction);

        world.DestroyEntity(self);
        var replacement = Add(world, shape, V(0, 0));
        Assert.Equal(self.Index, replacement.Index);
        Assert.NotEqual(self.Generation, replacement.Generation);
        Assert.True(query.ShapeCast(shape, Start(0, 0), V(8, 0), out var reused, layerMask: 1, excludeEntity: self));
        Assert.Equal(replacement, reused.Entity);
        Assert.True(reused.StartedOverlapping);
    }

    [Fact]
    public void ShapeCast_SameTimeChoosesLowestIdAndInitialOverlapWins()
    {
        using var world = new World();
        var shape = Shape(PhysicsShapeType.Aabb);
        var first = Add(world, shape, V(5, 0));
        Add(world, shape, V(5, 0));
        var query = new PhysicsQuery2D(world);
        Assert.True(query.ShapeCast(shape, Start(0, 0), V(8, 0), out var hit));
        Assert.Equal(first, hit.Entity);
        world.Get<WorldTransform2D>(first).Position = V(2, 0);
        var inside = Add(world, shape, V(0, 0));
        Assert.True(query.ShapeCast(shape, Start(0, 0), V(8, 0), out hit));
        Assert.Equal(inside, hit.Entity);
        Assert.True(hit.StartedOverlapping);
    }

    [Fact]
    public void ShapeCast_ReusesGeometryForScaleOffsetAndRotation()
    {
        using var world = new World();
        var target = Shape(PhysicsShapeType.Polygon);
        target.Offset = V(0, 1);
        var transform = Start(6, 0);
        transform.Scale = V(-2, 1);
        transform.Rotation = Fixed32.HalfPi;
        var entity = world.CreateEntity();
        world.Add(entity, transform);
        world.Add(entity, target);

        var query = new PhysicsQuery2D(world);
        var source = Shape(PhysicsShapeType.Circle);
        var start = Start(0, 0);
        start.Scale = V(2, -1);
        Assert.True(query.ShapeCast(source, start, V(8, 0), out var hit));
        Assert.Equal(entity, hit.Entity);
        // Target center is approximately x=5 with x half-extent 1;
        // scaled circle radius is exactly 2: contact at x approximately 2.
        Assert.InRange(hit.Fraction.RawValue, Fixed32.FromRatio(1, 4).RawValue - 24,
            Fixed32.FromRatio(1, 4).RawValue + 24);
        Assert.True(hit.Normal.X < Fixed32.FromDouble(-0.99));
    }

    [Fact]
    public void ShapeCast_RejectsInvalidSourceInsteadOfReportingFreePath()
    {
        using var world = new World();
        var query = new PhysicsQuery2D(world);
        var shape = Shape(PhysicsShapeType.Aabb);
        var invalid = Start(0, 0);
        invalid.Scale = V(0, 1);
        Assert.Throws<ArgumentException>(() => query.ShapeCast(shape, invalid, V(1, 0), out _));
        shape.Enabled = false;
        Assert.Throws<ArgumentException>(() => query.ShapeCast(shape, Start(0, 0), V(1, 0), out _));
    }

    [Fact]
    public void ShapeCast_ReadOnlyAndRestoresIndexWithoutStaleHit()
    {
        using var world = new World();
        using var source = new World();
        var shape = Shape(PhysicsShapeType.Aabb);
        var entity = Add(world, shape, V(5, 0));
        Add(source, shape, V(20, 0));
        var query = new PhysicsQuery2D(world);
        var colliderVersion = world.GetWriteAccessVersion<Collider2D>();
        var transformVersion = world.GetWriteAccessVersion<WorldTransform2D>();
        var snapshot = world.CreateSnapshot();

        Assert.True(query.ShapeCast(shape, Start(0, 0), V(8, 0), out var first));
        Assert.Equal(entity, first.Entity);
        Assert.Equal(colliderVersion, world.GetWriteAccessVersion<Collider2D>());
        Assert.Equal(transformVersion, world.GetWriteAccessVersion<WorldTransform2D>());

        world.RestoreState(source.CaptureState());
        Assert.False(query.ShapeCast(shape, Start(0, 0), V(8, 0), out _));
        // RestoreSnapshot belongs to the same World; history of the query must be rebuilt.
        world.RestoreSnapshot(snapshot);
        Assert.True(query.ShapeCast(shape, Start(0, 0), V(8, 0), out var restored));
        Assert.Equal(first, restored);
    }

    [Fact]
    public void ShapeCast_RotatedPolygonProducesObliqueSatNormal()
    {
        using var world = new World();
        var polygon = Add(world, Shape(PhysicsShapeType.Polygon), V(0, 0));
        world.Get<WorldTransform2D>(polygon).Rotation = Fixed32.FromDouble(System.Math.PI / 4);
        var mover = new Collider2D(new AabbShape2D(V(0.2, 0.2)));
        var query = new PhysicsQuery2D(world);
        Assert.True(query.ShapeCast(mover, Start(3, 3), V(-3, -3), out var hit));
        Assert.Equal(polygon, hit.Entity);
        var expected = Fixed32.FromDouble((6 - System.Math.Sqrt(2) - 0.2) / 6);
        Assert.InRange(hit.Fraction.RawValue, expected.RawValue - 12, expected.RawValue + 12);
        var normal = Fixed32.FromDouble(System.Math.Sqrt(0.5)).RawValue;
        Assert.InRange(hit.Normal.X.RawValue, normal - 5, normal + 5);
        Assert.InRange(hit.Normal.Y.RawValue, normal - 5, normal + 5);
    }

    [Fact]
    public void ShapeCast_LargeDiagonalUsesBoundedIndexAndFindsNearest()
    {
        using var world = new World();
        var large = new Collider2D(new AabbShape2D(V(200, 200)));
        var hitEntity = Add(world, large, V(0, 0));
        Add(world, Shape(PhysicsShapeType.Aabb), V(200, 200));
        Add(world, Shape(PhysicsShapeType.Aabb), V(-200, 200));
        var query = new PhysicsQuery2D(world);

        Assert.True(query.ShapeCast(Shape(PhysicsShapeType.Circle),
            Start(-10000, -10000), V(20000, 20000), out var hit));
        Assert.Equal(hitEntity, hit.Entity);
        Assert.True(hit.Fraction < Fixed32.Half);

        var results = new List<EntityId>();
        query.OverlapPoint(V(0, 0), results);
        Assert.Equal(new[] { hitEntity }, results);
        query.OverlapBounds(new FixedBounds2(V(-110, -110), V(110, 110)), results);
        Assert.Equal(new[] { hitEntity }, results);

        world.DestroyEntity(hitEntity);
        query.OverlapPoint(V(0, 0), results);
        Assert.Empty(results);
    }

    [Theory]
    [InlineData(int.MaxValue - 32768)]
    [InlineData(int.MinValue + 32768)]
    public void ShapeCast_SpatialIndexHandlesFixed32Limits(int raw)
    {
        using var world = new World();
        var center = new FixedVector2(Fixed32.FromRaw(raw), Fixed32.Zero);
        var circle = new Collider2D(new CircleShape2D(Fixed32.FromRaw(1024)));
        var entity = Add(world, circle, center);
        var query = new PhysicsQuery2D(world);
        var results = new List<EntityId>();
        query.OverlapPoint(center, results);
        Assert.Equal(new[] { entity }, results);

        var start = new WorldTransform2D(center - V(0, 1));
        Assert.True(query.ShapeCast(circle, start, V(0, 2), out var hit));
        Assert.Equal(entity, hit.Entity);
        Assert.Equal(V(0, -1), hit.Normal);
    }

    [Fact]
    public void ShapeCast_SafeTranslationRemainsClearWhenTimeRoundsUp()
    {
        using var world = new World();
        Add(world, Shape(PhysicsShapeType.Circle), V(5, 2));
        var query = new PhysicsQuery2D(world);
        var shape = Shape(PhysicsShapeType.Circle);
        var start = Start(0, 0);
        var delta = V(8, 1);
        Assert.True(query.ShapeCast(shape, start, delta, out var hit));
        Assert.True(hit.SafeFraction > Fixed32.Zero);
        Assert.False(query.ShapeCast(shape, start, hit.SafeTranslation, out _));
    }

    private static Collider2D Shape(PhysicsShapeType type) => type switch
    {
        PhysicsShapeType.Aabb => new Collider2D(new AabbShape2D(V(2, 2))),
        PhysicsShapeType.Circle => new Collider2D(new CircleShape2D(Fixed32.One)),
        PhysicsShapeType.Polygon => new Collider2D(new PolygonShape2D(new[] { V(-1, -1), V(1, -1), V(1, 1), V(-1, 1) })),
        _ => throw new ArgumentOutOfRangeException(nameof(type))
    };

    private static EntityId Add(World world, Collider2D collider, FixedVector2 position)
    {
        var entity = world.CreateEntity();
        world.Add(entity, new WorldTransform2D(position));
        world.Add(entity, collider);
        return entity;
    }

    private static WorldTransform2D Start(double x, double y) => new(V(x, y));
    private static FixedVector2 V(double x, double y) => new(Fixed32.FromDouble(x), Fixed32.FromDouble(y));
}
