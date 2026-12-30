using Engine.Core.Events;
using Engine.Core.Math;
using Engine.Core.Systems;
using Engine.Core.Time;
using Engine.ECS;
using Engine.ECS.Components;
using Engine.ECS.Entities;
using Engine.Physics;
using Engine.Physics.Components;
using Engine.Physics.Motion;
using Engine.Physics.Queries;
using Engine.Physics.Shapes;

namespace Engine.Tests.Physics;

public sealed class PhysicsMotion2DTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(8, -4)]
    public void Resolve_FreeMotionConsumesRequestedTranslation(int x, int y)
    {
        using var world = new World();
        var delta = V(x, y);
        var result = PhysicsMotion2D.Resolve(new PhysicsQuery2D(world), Box(), Start(1, 2), delta);

        Assert.Equal(V(1, 2) + delta, result.Position);
        Assert.Equal(delta, result.Translation);
        Assert.Equal(0, result.HitCount);
        Assert.Equal(default, result.LastHit);
        Assert.Equal(PhysicsMotionStopReason2D.Completed, result.StopReason);
    }

    [Fact]
    public void Resolve_StopAtThinWallDoesNotTunnel()
    {
        using var world = new World();
        var wall = new Collider2D(new AabbShape2D(new FixedVector2(Fixed32.Epsilon, Fixed32.FromInt(4))));
        var entity = Add(world, wall, V(4, 0) + new FixedVector2(Fixed32.Epsilon, Fixed32.Zero));
        var query = new PhysicsQuery2D(world);

        var result = PhysicsMotion2D.Resolve(query, Box(), Start(0, 0), V(8, 0), slide: false);

        Near(result.Position.X, 3);
        Assert.Equal(Fixed32.Zero, result.Position.Y);
        Assert.Equal(PhysicsMotionStopReason2D.Blocked, result.StopReason);
        Assert.Equal(entity, result.LastHit.Entity);
        Assert.Equal(1, result.HitCount);
        AssertClear(query, Box(), result.Position);
    }

    [Fact]
    public void Resolve_SlidesAlongWallAndDoesNotMutateWorld()
    {
        using var world = new World();
        var wall = Add(world, Box(2, 20), V(5, 0));
        var query = new PhysicsQuery2D(world);
        var contacts = new List<PhysicsShapeCastHit2D>();
        var cv = world.GetWriteAccessVersion<Collider2D>();
        var tv = world.GetWriteAccessVersion<WorldTransform2D>();

        var result = PhysicsMotion2D.Resolve(query, Box(), Start(0, 0), V(8, 4), contacts: contacts);
        var repeat = PhysicsMotion2D.Resolve(query, Box(), Start(0, 0), V(8, 4), contacts: contacts);

        Assert.Equal(result, repeat);
        Near(result.Position.X, 3);
        Assert.Equal(Fixed32.FromInt(4), result.Position.Y);
        Assert.Equal(PhysicsMotionStopReason2D.Completed, result.StopReason);
        Assert.Equal(wall, Assert.Single(contacts).Entity);
        Assert.Equal(result.LastHit, contacts[0]);
        Assert.Equal(1, result.HitCount);
        Assert.Equal(cv, world.GetWriteAccessVersion<Collider2D>());
        Assert.Equal(tv, world.GetWriteAccessVersion<WorldTransform2D>());
        AssertClear(query, Box(), result.Position);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(7)]
    public void Resolve_CornerHonorsBothContacts(int top)
    {
        using var world = new World();
        var wall = Add(world, Box(2, 20), V(5, 0));
        var ceiling = Add(world, Box(20, 2), V(0, top));
        var query = new PhysicsQuery2D(world);
        var contacts = new List<PhysicsShapeCastHit2D>();

        var result = PhysicsMotion2D.Resolve(query, Box(), Start(0, 0), V(8, 8), contacts: contacts);

        Near(result.Position.X, 3);
        Near(result.Position.Y, top - 2);
        Assert.Equal(PhysicsMotionStopReason2D.Blocked, result.StopReason);
        Assert.Equal(2, result.HitCount);
        Assert.Equal(new[] { wall, ceiling }, contacts.Select(h => h.Entity));
        AssertClear(query, Box(), result.Position);
    }

    [Theory]
    [InlineData(-2, 0, -2, 0)]
    [InlineData(0, 2, 0, 2)]
    [InlineData(2, 2, 0, 2)]
    [InlineData(2, 0, 0, 0)]
    public void Resolve_InitialTouchAllowsTangentAndOutwardMotion(int dx, int dy, int x, int y)
    {
        using var world = new World();
        Add(world, Box(2, 20), V(2, 0));
        var query = new PhysicsQuery2D(world);

        var result = PhysicsMotion2D.Resolve(query, Box(), Start(0, 0), V(dx, dy));

        Assert.Equal(V(x, y), result.Position);
        Assert.Equal(x == 0 && y == 0 ? PhysicsMotionStopReason2D.Blocked : PhysicsMotionStopReason2D.Completed,
            result.StopReason);
        AssertClear(query, Box(), result.Position);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void Resolve_InitialOverlapStopsWithoutDepenetration(int dx)
    {
        using var world = new World();
        var obstacle = Add(world, Box(), V(0, 0));
        var result = PhysicsMotion2D.Resolve(new PhysicsQuery2D(world), Box(), Start(0, 0), V(dx, 0));

        Assert.Equal(FixedVector2.Zero, result.Translation);
        Assert.Equal(PhysicsMotionStopReason2D.StartedOverlapping, result.StopReason);
        Assert.Equal(obstacle, result.LastHit.Entity);
        Assert.True(result.LastHit.StartedOverlapping);
        Assert.Equal(1, result.HitCount);
    }

    [Fact]
    public void Resolve_FiltersAndClearsCallerBuffer()
    {
        using var world = new World();
        var shape = Box();
        shape.CollisionMask = 1;
        var self = Add(world, shape, V(0, 0));
        var disabled = Box(); disabled.Enabled = false;
        Add(world, disabled, V(0, 0));
        var trigger = Box(); trigger.IsTrigger = true;
        Add(world, trigger, V(3, 0));
        var filtered = Box(); filtered.CollisionLayer = 2;
        var otherLayer = Add(world, filtered, V(4, 0));
        var target = Box(); target.CollisionMask = 0;
        var expected = Add(world, target, V(6, 0));
        var query = new PhysicsQuery2D(world);
        var contacts = new List<PhysicsShapeCastHit2D>();

        var result = PhysicsMotion2D.Resolve(query, shape, Start(0, 0), V(8, 0),
            excludeEntity: self, contacts: contacts);
        Assert.Equal(expected, Assert.Single(contacts).Entity);
        Assert.Equal(expected, result.LastHit.Entity);
        Near(result.Position.X, 4);

        result = PhysicsMotion2D.Resolve(query, shape, Start(0, 0), V(8, 0),
            layerMask: 2, excludeEntity: self, contacts: contacts);
        Assert.Equal(otherLayer, Assert.Single(contacts).Entity);
        Near(result.Position.X, 2);

        result = PhysicsMotion2D.Resolve(query, shape, Start(0, 0), V(8, 0),
            layerMask: 0, excludeEntity: self, contacts: contacts);
        Assert.Equal(V(8, 0), result.Position);
        Assert.Empty(contacts);

        world.DestroyEntity(self);
        var replacement = Add(world, shape, V(0, 0));
        Assert.Equal(self.Index, replacement.Index);
        Assert.NotEqual(self.Generation, replacement.Generation);
        result = PhysicsMotion2D.Resolve(query, shape, Start(0, 0), V(8, 0), excludeEntity: self);
        Assert.Equal(replacement, result.LastHit.Entity);
        Assert.Equal(PhysicsMotionStopReason2D.StartedOverlapping, result.StopReason);
    }

    [Fact]
    public void Resolve_IterationBudgetReturnsOnlyVerifiedMovement()
    {
        using var world = new World();
        Add(world, Box(2, 20), V(5, 0));
        var query = new PhysicsQuery2D(world);
        var result = PhysicsMotion2D.Resolve(query, Box(), Start(0, 0), V(8, 4), maxIterations: 1);

        Assert.Equal(PhysicsMotionStopReason2D.IterationLimit, result.StopReason);
        Assert.Equal(result.LastHit.SafeTranslation, result.Translation);
        Assert.Equal(1, result.HitCount);
        AssertClear(query, Box(), result.Position);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            PhysicsMotion2D.Resolve(query, Box(), Start(0, 0), V(8, 4), maxIterations: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            PhysicsMotion2D.Resolve(query, Box(), Start(0, 0), V(8, 4), maxIterations: 17));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void Resolve_GrazingDoesNotBlockButShapeCastStillReportsTouch(bool movingCircle, bool targetCircle)
    {
        using var world = new World();
        var circle = new Collider2D(new CircleShape2D(Fixed32.One));
        var mover = movingCircle ? circle : Box();
        var obstacle = Add(world, targetCircle ? circle : Box(), V(0, 0));
        var query = new PhysicsQuery2D(world);
        var start = Start(-4, 2);
        var delta = V(8, 0);

        // PHYS-03 remains a contact query, even for a non-penetrating path.
        Assert.True(query.ShapeCast(mover, start, delta, out var touch));
        Assert.Equal(obstacle, touch.Entity);
        var result = PhysicsMotion2D.Resolve(query, mover, start, delta);
        Assert.Equal(PhysicsMotionStopReason2D.Completed, result.StopReason);
        Assert.Equal(delta, result.Translation);
        Assert.Equal(0, result.HitCount);
        AssertClear(query, mover, result.Position);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void Resolve_OneRawUnitOfPenetrationStillBlocks(bool movingCircle, bool targetCircle)
    {
        using var world = new World();
        var circle = new Collider2D(new CircleShape2D(Fixed32.One));
        var mover = movingCircle ? circle : Box();
        var obstacle = Add(world, targetCircle ? circle : Box(), V(0, 0));
        var query = new PhysicsQuery2D(world);
        var start = Start(-4, 2);
        start.Position -= new FixedVector2(Fixed32.Zero, Fixed32.Epsilon);

        var result = PhysicsMotion2D.Resolve(query, mover, start, V(8, 0), slide: false);

        Assert.Equal(PhysicsMotionStopReason2D.Blocked, result.StopReason);
        Assert.Equal(obstacle, result.LastHit.Entity);
        Assert.True(result.Position.X < Fixed32.Zero);
        AssertClear(query, mover, result.Position);
    }

    [Fact]
    public void Resolve_InwardEndpointTouchRemainsBlocking()
    {
        using var world = new World();
        var obstacle = Add(world, Box(), V(5, 0));
        var query = new PhysicsQuery2D(world);

        var result = PhysicsMotion2D.Resolve(query, Box(), Start(0, 0), V(3, 0), slide: false);

        Assert.Equal(PhysicsMotionStopReason2D.Blocked, result.StopReason);
        Assert.Equal(obstacle, result.LastHit.Entity);
        Assert.Equal(Fixed32.One, result.LastHit.Fraction);
        Near(result.Position.X, 3);
        AssertClear(query, Box(), result.Position);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Resolve_SlidesAcrossAdjacentWallCollidersOverMultipleTicks(int inward)
    {
        using var world = new World();
        Add(world, Box(4, 2), V(0, 0));
        Add(world, Box(4, 2), V(4, 0));
        Add(world, Box(4, 2), V(8, 0));
        var query = new PhysicsQuery2D(world);
        var mover = Box(1, 1);
        var start = Start(0, 1.5);
        for (var tick = 0; tick < 2; tick++)
        {
            var result = PhysicsMotion2D.Resolve(query, mover, start, V(4, inward));
            Assert.Equal(PhysicsMotionStopReason2D.Completed, result.StopReason);
            Assert.Equal(V(4, 0), result.Translation);
            AssertClear(query, mover, result.Position);
            start.Position = result.Position;
        }
    }

    [Fact]
    public void Resolve_InstantaneousCornerGrazeDoesNotHideLaterBlockingContact()
    {
        using var world = new World();
        var grazing = Add(world, Box(), V(0, 0));
        var blocking = Add(world, Box(), V(3, 7));
        var query = new PhysicsQuery2D(world);
        var start = Start(-4, 0);
        var delta = V(8, 8);

        Assert.True(query.ShapeCast(Box(), start, delta, out var touch));
        Assert.Equal(grazing, touch.Entity);
        var result = PhysicsMotion2D.Resolve(query, Box(), start, delta, slide: false);
        Assert.Equal(PhysicsMotionStopReason2D.Blocked, result.StopReason);
        Assert.Equal(blocking, result.LastHit.Entity);
        Assert.Equal(1, result.HitCount);
        Near(result.Position.X, 1);
        Near(result.Position.Y, 5);
        AssertClear(query, Box(), result.Position);
    }

    [Theory]
    [InlineData(29)]
    [InlineData(30)]
    [InlineData(35)]
    [InlineData(73)]
    [InlineData(84)]
    public void Resolve_QuantizedObliqueWallAllowsSustainedSliding(int degrees)
    {
        using var world = new World();
        var radians = degrees * System.Math.PI / 180;
        var tx = System.Math.Cos(radians);
        var ty = System.Math.Sin(radians);
        var wall = new Collider2D(new PolygonShape2D(new[] { V(-100, -1), V(100, -1), V(100, 1), V(-100, 1) }));
        var entity = Add(world, wall, V(0, 0));
        world.Get<WorldTransform2D>(entity).Rotation = Fixed32.FromDouble(radians);
        var query = new PhysicsQuery2D(world);
        var mover = Box(0.5, 0.5);
        var start = Start(-ty * 3, tx * 3);
        var desired = V(tx * 1.2 + ty * 0.6, ty * 1.2 - tx * 0.6);
        for (var tick = 0; tick < 18; tick++)
        {
            var result = PhysicsMotion2D.Resolve(query, mover, start, desired);
            var progress = result.Translation.X.ToDouble() * tx + result.Translation.Y.ToDouble() * ty;
            Assert.True(progress > 0.25, $"Wall at {degrees} degrees, tick {tick}: {result.StopReason}, progress {progress}");
            AssertClear(query, mover, result.Position);
            start.Position = result.Position;
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void Resolve_CircleSlidesPastOffCenterContact(int offset)
    {
        using var world = new World();
        var circle = new Collider2D(new CircleShape2D(Fixed32.One));
        Add(world, circle, V(4, offset));
        var query = new PhysicsQuery2D(world);

        var result = PhysicsMotion2D.Resolve(query, circle, Start(0, 0), V(8, 0));

        Assert.Equal(PhysicsMotionStopReason2D.Completed, result.StopReason);
        Assert.True(result.Position.X > Fixed32.FromInt(2));
        Assert.True(result.Position.Y * Fixed32.FromInt(offset) < -Fixed32.One);
        AssertClear(query, circle, result.Position);
    }

    [Fact]
    public void Resolve_SlidesOnObliquePolygon()
    {
        using var world = new World();
        var poly = new Collider2D(new PolygonShape2D(new[] { V(-8, -1), V(8, -1), V(8, 1), V(-8, 1) }));
        var wall = Add(world, poly, V(0, 0));
        world.Get<WorldTransform2D>(wall).Rotation = Fixed32.FromDouble(System.Math.PI / 4);
        var mover = Box(0.5, 0.5);
        var query = new PhysicsQuery2D(world);

        var result = PhysicsMotion2D.Resolve(query, mover, Start(-3, 3), V(6, -2));

        Assert.Equal(PhysicsMotionStopReason2D.Completed, result.StopReason);
        Assert.True(result.HitCount >= 1);
        Assert.True(result.Position.X > Fixed32.Zero);
        Assert.True(result.Position.Y > Fixed32.One);
        AssertClear(query, mover, result.Position);
    }

    [Fact]
    public void Resolve_ObliqueCornerDoesNotReintroduceMotionIntoFirstWall()
    {
        using var world = new World();
        var wall = Add(world, Box(2, 20), V(2, 0));
        var poly = new Collider2D(new PolygonShape2D(new[] { V(-8, -1), V(8, -1), V(8, 1), V(-8, 1) }));
        var slope = Add(world, poly, V(0, 5));
        world.Get<WorldTransform2D>(slope).Rotation = Fixed32.FromDouble(System.Math.PI / 4);
        var query = new PhysicsQuery2D(world);
        var contacts = new List<PhysicsShapeCastHit2D>();

        var result = PhysicsMotion2D.Resolve(query, Box(), Start(0, 0), V(4, 8), contacts: contacts);

        Assert.Equal(PhysicsMotionStopReason2D.Blocked, result.StopReason);
        Assert.Equal(Fixed32.Zero, result.Position.X);
        Assert.InRange(result.Position.Y.RawValue, Fixed32.One.RawValue, Fixed32.FromInt(4).RawValue);
        Assert.Equal(new[] { wall, slope }, contacts.Select(h => h.Entity));
        AssertClear(query, Box(), result.Position);
    }

    [Fact]
    public void Resolve_LargeDisplacementDoesNotOverflowProjection()
    {
        using var world = new World();
        Add(world, Box(2, 25000), V(0, 0));
        var query = new PhysicsQuery2D(world);

        var result = PhysicsMotion2D.Resolve(query, Box(), Start(-10000, -10000), V(20000, 20000));

        Assert.Equal(PhysicsMotionStopReason2D.Completed, result.StopReason);
        Assert.InRange(result.Position.X.RawValue, Fixed32.FromInt(-3).RawValue, Fixed32.FromInt(-2).RawValue);
        Assert.Equal(Fixed32.FromInt(10000), result.Position.Y);
        AssertClear(query, Box(), result.Position);
    }

    [Fact]
    public void Resolve_UsesRestoredWorldWithoutCachingContacts()
    {
        using var world = new World();
        using var source = new World();
        Add(world, Box(), V(5, 0));
        Add(source, Box(), V(20, 0));
        var query = new PhysicsQuery2D(world);
        var snapshot = world.CreateSnapshot();
        var first = PhysicsMotion2D.Resolve(query, Box(), Start(0, 0), V(8, 0));
        world.RestoreState(source.CaptureState());
        var clear = PhysicsMotion2D.Resolve(query, Box(), Start(0, 0), V(8, 0));
        Assert.Equal(V(8, 0), clear.Position);
        world.RestoreSnapshot(snapshot);
        Assert.Equal(first, PhysicsMotion2D.Resolve(query, Box(), Start(0, 0), V(8, 0)));
    }

    [Fact]
    public void Resolve_ExplicitApplicationToRootKinematicBodySurvivesPhysicsAndSync()
    {
        using var world = new World();
        Add(world, Box(2, 20), V(5, 0));
        var self = Add(world, Box(), V(0, 0));
        world.Add(self, new LocalTransform2D());
        world.Add(self, new PhysicsBody2D(PhysicsBodyType.Kinematic, Fixed32.One));
        var physics = new PhysicsSystem2D(world, new PhysicsSettings2D(), new EventBus());
        var sync = new PhysicsTransformSyncSystem(world);
        var query = new PhysicsQuery2D(world);

        for (var tick = 0; tick < 3; tick++)
        {
            var result = PhysicsMotion2D.Resolve(query, Box(), world.Get<WorldTransform2D>(self),
                V(2, 1), excludeEntity: self);
            world.Get<WorldTransform2D>(self).Position = result.Position;
            var context = new FixedSystemContext(new SimulationTime(Fixed32.One, new Tick((ulong)tick)));
            physics.FixedUpdate(context);
            sync.FixedUpdate(context);
            Assert.Equal(result.Position, world.Get<WorldTransform2D>(self).Position);
            Assert.Equal(result.Position, world.Get<LocalTransform2D>(self).Position);
        }

        Near(world.Get<WorldTransform2D>(self).Position.X, 3);
        Assert.Equal(Fixed32.FromInt(3), world.Get<LocalTransform2D>(self).Position.Y);
    }

    private static void AssertClear(PhysicsQuery2D query, Collider2D shape, FixedVector2 position) =>
        Assert.False(query.ShapeCast(shape, new WorldTransform2D(position), FixedVector2.Zero, out _));

    private static void Near(Fixed32 value, int expected) =>
        Assert.InRange(value.RawValue, Fixed32.FromInt(expected).RawValue - 32, Fixed32.FromInt(expected).RawValue);

    private static Collider2D Box(double x = 2, double y = 2) => new(new AabbShape2D(V(x, y)));
    private static WorldTransform2D Start(double x, double y) => new(V(x, y));
    private static FixedVector2 V(double x, double y) => new(Fixed32.FromDouble(x), Fixed32.FromDouble(y));

    private static EntityId Add(World world, Collider2D collider, FixedVector2 position)
    {
        var entity = world.CreateEntity();
        world.Add(entity, new WorldTransform2D(position));
        world.Add(entity, collider);
        return entity;
    }
}
