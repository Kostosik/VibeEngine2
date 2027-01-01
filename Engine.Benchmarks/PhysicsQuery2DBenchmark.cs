
using System.Diagnostics;
using Engine.Core.Math;
using Engine.ECS;
using Engine.ECS.Components;
using Engine.ECS.Entities;
using Engine.Physics.Components;
using Engine.Physics.Motion;
using Engine.Physics.Queries;
using Engine.Physics.Shapes;

namespace Engine.Benchmarks;

internal static class PhysicsQuery2DBenchmark
{
    private const int SampleCount = 5;
    private const int CallsPerSample = 20;
    private const int WarmupCalls = 10;
    private const int ColliderSpacing = 4;

    private static readonly int[] ColliderCounts =
    [
        100,
        500,
        1_000,
        2_500,
        5_000
    ];

    public static void Run()
    {
        Console.WriteLine("Physics Query 2D Benchmark");
        Console.WriteLine(
            "Scene: sparse grid, 1x1 AABB colliders");
        Console.WriteLine(
            $"Samples: {SampleCount}, calls per sample: {CallsPerSample}");
        Console.WriteLine(
            "Colliders have Collider2D and WorldTransform2D, without PhysicsBody2D.");

        foreach (var colliderCount in ColliderCounts)
        {
            using var world = CreateWorld(
                colliderCount,
                out var movingEntity);

            var query = new PhysicsQuery2D(world);

            var pointResults = new List<EntityId>();
            var boundsResults = new List<EntityId>();

            var queryBounds = new FixedBounds2(
                new FixedVector2(
                    Fixed32.FromInt(-1),
                    Fixed32.FromInt(-1)),
                new FixedVector2(
                    Fixed32.One,
                    Fixed32.One));

            var columns = (int)Math.Ceiling(
                Math.Sqrt(colliderCount));

            var rayOrigin = new FixedVector2(
                Fixed32.FromInt(-10),
                Fixed32.Zero);

            var rayDirection = new FixedVector2(
                Fixed32.One,
                Fixed32.Zero);

            var rayDistance = Fixed32.FromInt(
                columns * ColliderSpacing + 20);

            // Прогрев и измерение начинаются после создания мира.
            Console.WriteLine();
            Console.WriteLine($"Colliders: {colliderCount}");

            Measure(
                "Raycast",
                () =>
                {
                    query.Raycast(
                        rayOrigin,
                        rayDirection,
                        rayDistance,
                        out _);
                });

            Measure(
                "OverlapPoint",
                () =>
                {
                    query.OverlapPoint(
                        FixedVector2.Zero,
                        pointResults);
                });

            var moveAway = false;

            void MoveIndexedCollider()
            {
                ref var transform =
                    ref world.Get<WorldTransform2D>(movingEntity);

                transform.Position = moveAway
                    ? FixedVector2.Zero
                    : new FixedVector2(
                        Fixed32.FromInt(ColliderSpacing),
                        Fixed32.Zero);

                moveAway = !moveAway;
            }

            Measure(
                "OverlapPoint (refresh + warm)",
                () =>
                {
                    query.OverlapPoint(
                        FixedVector2.Zero,
                        pointResults);
                },
                beforeSample: MoveIndexedCollider);

            Measure(
                "OverlapBounds",
                () =>
                {
                    query.OverlapBounds(
                        queryBounds,
                        boundsResults);
                });
        }

        Console.WriteLine();
        Console.WriteLine("Physics query benchmark complete.");
        RunShapeCasts();
        RunMotions();
        RunSequentialCharacters();
    }

    private static void RunShapeCasts()
    {
        Console.WriteLine();
        Console.WriteLine("ShapeCast: mixed AABB/circle/convex polygon grid");
        var source = new Collider2D(new CircleShape2D(Fixed32.Half));
        var polygon = new Collider2D(new PolygonShape2D(new[]
        {
            new FixedVector2(-Fixed32.Half, -Fixed32.Half),
            new FixedVector2(Fixed32.Half, -Fixed32.Half),
            new FixedVector2(Fixed32.Zero, Fixed32.Half)
        }));

        foreach (var count in ColliderCounts)
        {
            using var world = CreateWorld(count, out var movingEntity);
            var entities = new List<EntityId>();
            foreach (var item in world.QueryReadOnly<Collider2D>())
                entities.Add(item.Entity);
            for (var i = 0; i < entities.Count; i++)
            {
                if (i % 3 == 1)
                    world.Get<Collider2D>(entities[i]) = source;
                else if (i % 3 == 2)
                    world.Get<Collider2D>(entities[i]) = polygon;
            }

            var query = new PhysicsQuery2D(world);
            var start = new WorldTransform2D(new FixedVector2(Fixed32.FromInt(-4), Fixed32.Zero));
            var shortMotion = new FixedVector2(Fixed32.FromInt(8), Fixed32.Zero);
            var longStart = new WorldTransform2D(new FixedVector2(Fixed32.FromInt(-1000), Fixed32.FromInt(-1000)));
            var longMotion = new FixedVector2(Fixed32.FromInt(2000), Fixed32.FromInt(2000));
            var moveAway = false;
            Console.WriteLine();
            Console.WriteLine($"Colliders: {count}");
            Measure("ShapeCast", () => query.ShapeCast(source, start, shortMotion, out _));
            Measure("ShapeCast (refresh + warm)", () => query.ShapeCast(source, start, shortMotion, out _),
                beforeSample: () =>
                {
                    world.Get<WorldTransform2D>(movingEntity).Position = moveAway
                        ? FixedVector2.Zero
                        : new FixedVector2(Fixed32.FromInt(ColliderSpacing), Fixed32.Zero);
                    moveAway = !moveAway;
                });
            Measure("ShapeCast (long diagonal)", () => query.ShapeCast(source, longStart, longMotion, out _));
        }
    }

    private static void RunMotions()
    {
        Console.WriteLine();
        Console.WriteLine("Motion: sparse static grid plus two walls (warmed query, reused contacts)");
        Console.WriteLine($"Samples: {SampleCount}, 500 calls/sample (warmed), {CallsPerSample} calls/sample (ECS write)");
        var mover = new Collider2D(new AabbShape2D(V(1, 1)));
        var freeStart = new WorldTransform2D(V(-24, -40));
        var slideStart = new WorldTransform2D(V(-18, -28));
        var cornerStart = new WorldTransform2D(V(-18, -24));
        var freeDelta = V(8, 4);
        var slideDelta = V(12, 4);
        var cornerDelta = V(12, 12);
        var contacts = new List<PhysicsShapeCastHit2D>(4);

        foreach (var count in ColliderCounts)
        {
            using var world = CreateWorld(count, out _);
            Add(V(-10, -20), new Collider2D(new AabbShape2D(V(2, 20))));
            Add(V(-20, -15), new Collider2D(new AabbShape2D(V(20, 2))));
            var self = Add(freeStart.Position, mover);
            var query = new PhysicsQuery2D(world);

            var free = PhysicsMotion2D.Resolve(query, mover, freeStart, freeDelta, excludeEntity: self);
            var slide = PhysicsMotion2D.Resolve(query, mover, slideStart, slideDelta);
            var corner = PhysicsMotion2D.Resolve(query, mover, cornerStart, cornerDelta);
            if (free.Translation != freeDelta || free.HitCount != 0 ||
                slide.StopReason != PhysicsMotionStopReason2D.Completed || slide.HitCount != 1 ||
                corner.StopReason != PhysicsMotionStopReason2D.Blocked || corner.HitCount != 2)
                throw new InvalidOperationException("Motion benchmark scene did not exercise the expected paths.");

            Console.WriteLine();
            Console.WriteLine($"Colliders: {count} grid + 3");
            Measure("ShapeCast (free)", () => query.ShapeCast(mover, freeStart, freeDelta, out _, excludeEntity: self),
                callsPerSample: 500);
            Measure("Motion (free)", () => PhysicsMotion2D.Resolve(query, mover, freeStart, freeDelta,
                excludeEntity: self, contacts: contacts), callsPerSample: 500);
            Measure("Motion (slide)", () => PhysicsMotion2D.Resolve(query, mover, slideStart, slideDelta,
                contacts: contacts), callsPerSample: 500);
            Measure("Motion (corner)", () => PhysicsMotion2D.Resolve(query, mover, cornerStart, cornerDelta,
                contacts: contacts), callsPerSample: 500);

            // A sequential character update takes write access after the query.
            // Separate this cost from the warmed motion calculation: the next
            // call must observe the changed ECS transform via the query index.
            var alternate = false;
            Measure("ShapeCast (ECS write)", () =>
            {
                var start = world.GetReadOnly<WorldTransform2D>(self);
                var delta = alternate ? V(-1, 0) : V(1, 0);
                var translation = query.ShapeCast(mover, start, delta, out var hit, excludeEntity: self)
                    ? hit.SafeTranslation : delta;
                world.Get<WorldTransform2D>(self).Position = start.Position + translation;
                alternate = !alternate;
            });
            Measure("Motion (ECS write)", () =>
            {
                var start = world.GetReadOnly<WorldTransform2D>(self);
                var delta = alternate ? V(-1, 0) : V(1, 0);
                var result = PhysicsMotion2D.Resolve(query, mover, start, delta, excludeEntity: self, contacts: contacts);
                world.Get<WorldTransform2D>(self).Position = result.Position;
                alternate = !alternate;
            });

            EntityId Add(FixedVector2 position, Collider2D collider)
            {
                var entity = world.CreateEntity();
                world.Add(entity, new WorldTransform2D(position));
                world.Add(entity, collider);
                return entity;
            }
        }

        static FixedVector2 V(int x, int y) => new(Fixed32.FromInt(x), Fixed32.FromInt(y));
    }

    public static void RunSequentialCharacters()
    {
        const int samples = 15;
        const int warmupTicks = 12;
        Console.WriteLine();
        Console.WriteLine("Sequential character movement: query + immediate ECS write, headless");
        Console.WriteLine($"Samples: {samples}, warmup: {warmupTicks}, runtime: {Environment.Version}, CPUs: {Environment.ProcessorCount}");
        var scenarios = new (int Statics, int Characters)[]
        {
            (100, 10), (1000, 100), (5000, 100), (10000, 100), (5000, 500)
        };
        foreach (var (staticCount, characterCount) in scenarios)
        {
            using var world = CreateWorld(staticCount, out _);
            var collider = new Collider2D(new AabbShape2D(new FixedVector2(Fixed32.One, Fixed32.One)));
            var characters = new EntityId[characterCount];
            // Disjoint lanes outside the static grid; move back and forth so each
            // measured tick has the same density, travel distance and query shape.
            for (var i = 0; i < characterCount; i++)
            {
                var entity = world.CreateEntity();
                world.Add(entity, collider);
                world.Add(entity, new WorldTransform2D(new FixedVector2(
                    Fixed32.FromInt(-10), Fixed32.FromInt(i * ColliderSpacing))));
                characters[i] = entity;
            }

            var query = new PhysicsQuery2D(world);
            var contacts = new List<PhysicsShapeCastHit2D>(4);
            var alternate = false;
            void Tick()
            {
                var displacement = new FixedVector2(alternate ? -Fixed32.One : Fixed32.One, Fixed32.Zero);
                foreach (var entity in characters)
                {
                    var start = world.GetReadOnly<WorldTransform2D>(entity);
                    var result = PhysicsMotion2D.Resolve(query, collider, start, displacement,
                        excludeEntity: entity, contacts: contacts);
                    if (result.Translation != displacement || result.HitCount != 0)
                        throw new InvalidOperationException("Sequential character scene did not permit the expected motion.");
                    world.Get<WorldTransform2D>(entity).Position = result.Position;
                }
                alternate = !alternate;
            }

            for (var i = 0; i < warmupTicks; i++)
                Tick();

            var times = new double[samples];
            var allocations = new long[samples];
            var gen0 = GC.CollectionCount(0);
            var gen1 = GC.CollectionCount(1);
            var gen2 = GC.CollectionCount(2);
            for (var i = 0; i < samples; i++)
            {
                var before = GC.GetAllocatedBytesForCurrentThread();
                var started = Stopwatch.GetTimestamp();
                Tick();
                times[i] = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                allocations[i] = GC.GetAllocatedBytesForCurrentThread() - before;
            }
            Array.Sort(times);
            Array.Sort(allocations);
            Console.WriteLine($"  Statics={staticCount,5} Characters={characterCount,4}: " +
                $"median={times[samples / 2]:F3} ms/tick, p95={times[(int)Math.Ceiling(samples * 0.95) - 1]:F3}, " +
                $"alloc={allocations[samples / 2]} B/tick, GC={GC.CollectionCount(0) - gen0}/{GC.CollectionCount(1) - gen1}/{GC.CollectionCount(2) - gen2}");
        }
    }

    private static World CreateWorld(
        int colliderCount,
        out EntityId movingEntity)
    {
        var world = new World();
        movingEntity = default;

        try
        {
            var columns = (int)Math.Ceiling(
                Math.Sqrt(colliderCount));

            for (var i = 0; i < colliderCount; i++)
            {
                var entity = world.CreateEntity();

                if (i == 0)
                {
                    movingEntity = entity;
                }

                var position = new FixedVector2(
                    Fixed32.FromInt(
                        (i % columns) * ColliderSpacing),
                    Fixed32.FromInt(
                        (i / columns) * ColliderSpacing));

                world.Add(
                    entity,
                    new WorldTransform2D(position));

                world.Add(
                    entity,
                    new Collider2D(
                        new AabbShape2D(
                            new FixedVector2(
                                Fixed32.One,
                                Fixed32.One))));
            }

            return world;
        }
        catch
        {
            world.Dispose();
            throw;
        }
    }

    private static void Measure(
        string name,
        Action action,
        Action? beforeSample = null,
        int callsPerSample = CallsPerSample)
    {
        for (var i = 0; i < WarmupCalls; i++)
        {
            action();
        }

        var timesMs = new double[SampleCount];
        var allocations = new long[SampleCount];

        for (var sample = 0; sample < SampleCount; sample++)
        {
            var allocatedBefore =
                GC.GetAllocatedBytesForCurrentThread();

            var started = Stopwatch.GetTimestamp();

            beforeSample?.Invoke();

            for (var call = 0; call < callsPerSample; call++)
            {
                action();
            }

            var elapsed = Stopwatch.GetElapsedTime(started);

            var allocated =
                GC.GetAllocatedBytesForCurrentThread()
                - allocatedBefore;

            timesMs[sample] =
                elapsed.TotalMilliseconds / callsPerSample;

            allocations[sample] =
                allocated / callsPerSample;
        }

        Array.Sort(timesMs);
        Array.Sort(allocations);

        Console.WriteLine(
            $"  {name,-16} " +
            $"median={timesMs[SampleCount / 2],10:F6} ms/call, " +
            $"alloc={allocations[SampleCount / 2],8:N0} B/call");
    }
}
