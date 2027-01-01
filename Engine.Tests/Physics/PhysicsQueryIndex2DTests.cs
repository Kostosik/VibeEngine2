using Engine.Core.Math;
using Engine.ECS;
using Engine.ECS.Components;
using Engine.ECS.Entities;
using Engine.Physics.Components;
using Engine.Physics.Motion;
using Engine.Physics.Queries;
using Engine.Physics.Shapes;

namespace Engine.Tests.Physics;

public sealed class PhysicsQueryIndex2DTests
{
    [Fact]
    public void RepeatedUnrelatedTransformWrites_DoNotRecreateScaledPolygonGeometry()
    {
        using var world = new World();
        var polygon = new Collider2D(new PolygonShape2D(new[]
        {
            V(-1, -1), V(1, -1), V(1, 1), V(-1, 1)
        }));
        var target = Add(world, V(0, 0), polygon);
        world.Get<WorldTransform2D>(target).Scale = V(2, 2);
        for (var i = 1; i < 32; i++)
        {
            var entity = Add(world, V(i * 8, 0), polygon);
            world.Get<WorldTransform2D>(entity).Scale = V(2, 2);
        }
        var moving = Add(world, V(-20, 0), new Collider2D(new CircleShape2D(Fixed32.One)));
        var query = new PhysicsQuery2D(world);
        var results = new List<EntityId>(4);
        void MoveAndQuery(int i)
        {
            world.Get<WorldTransform2D>(moving).Position = V(-20 - (i % 2), 0);
            query.OverlapPoint(FixedVector2.Zero, results);
        }
        for (var i = 0; i < 32; i++) MoveAndQuery(i);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 20; i++) MoveAndQuery(i);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0L, allocated);
        Assert.Equal(new[] { target }, results);
    }

    [Fact]
    public void IndependentIndexes_ObserveRepeatedWritesAndClearedDirtyTracking()
    {
        using var world = new World();
        var entity = Add(world, V(0, 0), new Collider2D(new CircleShape2D(Fixed32.One)));
        var first = new PhysicsQuery2D(world);
        var second = new PhysicsQuery2D(world);
        var results = new List<EntityId>();
        first.OverlapPoint(V(0, 0), results);
        Assert.Equal(new[] { entity }, results);
        second.OverlapPoint(V(0, 0), results);
        Assert.Equal(new[] { entity }, results);

        for (var i = 1; i <= 4; i++)
        {
            world.Get<WorldTransform2D>(entity).Position = V(i * 8, 0);
            if (i % 2 == 0) world.ClearDirty<WorldTransform2D>();
            first.OverlapPoint(V((i - 1) * 8, 0), results);
            Assert.Empty(results);
            first.OverlapPoint(V(i * 8, 0), results);
            Assert.Equal(new[] { entity }, results);
        }
        second.OverlapPoint(V(0, 0), results);
        Assert.Empty(results);
        second.OverlapPoint(V(32, 0), results);
        Assert.Equal(new[] { entity }, results);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ColliderChanges_RemoveOldCellsAndKeepFreshQueryEquivalence(bool sparse)
    {
        using var world = new World();
        if (sparse)
        {
            for (var i = 0; i < 16; i++)
                world.Add(world.CreateEntity(), new WorldTransform2D(V(i * 3, 5)));
        }
        var entity = Add(world, V(10, 0), new Collider2D(new CircleShape2D(Fixed32.One)));
        var query = new PhysicsQuery2D(world);
        var results = new List<EntityId>();
        var expected = new List<EntityId>();
        var moving = new Collider2D(new CircleShape2D(Fixed32.One));
        var start = new WorldTransform2D(V(-60, 0));
        var direction = V(1, 0);
        var displacement = V(120, 0);
        var bounds = new FixedBounds2(V(-100, -100), V(100, 100));
        void Check()
        {
            var fresh = new PhysicsQuery2D(world);
            foreach (var point in new[] { V(0, 0), V(10, 0), V(50, 0), V(-50, 0), V(1000, 0) })
            {
                fresh.OverlapPoint(point, expected, includeTriggers: true);
                query.OverlapPoint(point, results, includeTriggers: true);
                Assert.Equal(expected, results);
            }
            fresh.OverlapBounds(bounds, expected, includeTriggers: true);
            query.OverlapBounds(bounds, results, includeTriggers: true);
            Assert.Equal(expected, results);

            var expectedRay = fresh.Raycast(start.Position, direction, Fixed32.FromInt(120), out var expectedRayHit, includeTriggers: true);
            var actualRay = query.Raycast(start.Position, direction, Fixed32.FromInt(120), out var actualRayHit, includeTriggers: true);
            Assert.Equal(expectedRay, actualRay);
            Assert.Equal(expectedRayHit, actualRayHit);

            var expectedCast = fresh.ShapeCast(moving, start, displacement, out var expectedCastHit, includeTriggers: true);
            var actualCast = query.ShapeCast(moving, start, displacement, out var actualCastHit, includeTriggers: true);
            Assert.Equal(expectedCast, actualCast);
            Assert.Equal(expectedCastHit, actualCastHit);
            Assert.Equal(PhysicsMotion2D.Resolve(fresh, moving, start, displacement),
                PhysicsMotion2D.Resolve(query, moving, start, displacement));
        }
        Check();
        // Transition normal -> large -> normal membership, mutate filter and shape.
        world.Get<Collider2D>(entity).Shape = PhysicsShape2D.FromAabb(new AabbShape2D(V(200, 200)));
        Check();
        world.Get<Collider2D>(entity).CollisionLayer = 2;
        world.Get<Collider2D>(entity).IsTrigger = true;
        query.OverlapPoint(V(10, 0), results, layerMask: 1, includeTriggers: true);
        Assert.Empty(results);
        Check();
        world.Get<Collider2D>(entity).Shape = PhysicsShape2D.FromCircle(new CircleShape2D(Fixed32.One));
        world.Get<WorldTransform2D>(entity).Position = V(50, 0);
        Check();
        world.Get<Collider2D>(entity).Enabled = false;
        Check();
        world.Get<Collider2D>(entity).Enabled = true;
        Check();
        world.Remove<WorldTransform2D>(entity);
        Check();
        world.Add(entity, new WorldTransform2D(V(-50, 0)));
        Check();
        world.DestroyEntity(entity);
        var replacement = Add(world, V(1000, 0), new Collider2D(new CircleShape2D(Fixed32.One)));
        Assert.Equal(entity.Index, replacement.Index);
        Assert.NotEqual(entity.Generation, replacement.Generation);
        Check();
    }

    [Fact]
    public void FailedRefresh_DoesNotLeaveStaleIndexAfterRepair()
    {
        using var world = new World();
        var a = Add(world, V(0, 0), new Collider2D(new CircleShape2D(Fixed32.One)));
        var b = Add(world, V(10, 0), new Collider2D(new CircleShape2D(Fixed32.One)));
        var query = new PhysicsQuery2D(world);
        var results = new List<EntityId>();
        query.OverlapPoint(V(0, 0), results);
        Assert.Equal(new[] { a }, results);
        world.Get<WorldTransform2D>(a).Position = V(5, 0);
        world.Get<Collider2D>(b) = new Collider2D { Enabled = true };
        Assert.Throws<InvalidOperationException>(() => query.OverlapPoint(V(5, 0), results));
        world.Get<Collider2D>(b) = new Collider2D(new CircleShape2D(Fixed32.One));
        query.OverlapPoint(V(0, 0), results);
        Assert.Empty(results);
        query.OverlapPoint(V(5, 0), results);
        Assert.Equal(new[] { a }, results);
        query.OverlapPoint(V(10, 0), results);
        Assert.Equal(new[] { b }, results);
    }

    private static FixedVector2 V(int x, int y) => new(Fixed32.FromInt(x), Fixed32.FromInt(y));

    private static EntityId Add(World world, FixedVector2 position, Collider2D collider)
    {
        var entity = world.CreateEntity();
        world.Add(entity, new WorldTransform2D(position));
        world.Add(entity, collider);
        return entity;
    }
}
