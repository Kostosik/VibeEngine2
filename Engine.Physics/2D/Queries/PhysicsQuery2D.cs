using Engine.Core.Math;
using Engine.ECS;
using Engine.ECS.Entities;
using Engine.ECS.Components;
using Engine.Physics.BroadPhase;
using Engine.Physics.Collision;
using Engine.Physics.Components;
using Engine.Physics.Shapes;

namespace Engine.Physics.Queries;

public sealed class PhysicsQuery2D
{
    private readonly PhysicsQuerySpatialIndex2D _spatialIndex;
    private readonly CollisionDetector2D _collisionDetector;
    public PhysicsQuery2D(
        World world)
    {
        ArgumentNullException.ThrowIfNull(world);

        _spatialIndex = new PhysicsQuerySpatialIndex2D(world);
        _collisionDetector = new CollisionDetector2D();
    }

    public bool ShapeCast(
        Collider2D collider,
        WorldTransform2D start,
        FixedVector2 displacement,
        out PhysicsShapeCastHit2D hit,
        uint layerMask = uint.MaxValue,
        bool includeTriggers = false,
        EntityId excludeEntity = default) =>
        ShapeCastCore(collider, start, displacement, out hit, out _, layerMask, includeTriggers, excludeEntity,
            blockingOnly: false);

    // Kinematic motion needs entry into solid geometry, not all reported
    // surface touches. Reuse the query index, ordering, and safe-path check.
    internal bool ShapeCastForMotion(
        Collider2D collider,
        WorldTransform2D start,
        FixedVector2 displacement,
        out PhysicsShapeCastHit2D hit,
        out ShapeCastMath2D.RawVector motionNormal,
        uint layerMask,
        EntityId excludeEntity) =>
        ShapeCastCore(collider, start, displacement, out hit, out motionNormal, layerMask, false, excludeEntity,
            blockingOnly: true);

    private bool ShapeCastCore(
        Collider2D collider,
        WorldTransform2D start,
        FixedVector2 displacement,
        out PhysicsShapeCastHit2D hit,
        out ShapeCastMath2D.RawVector motionNormal,
        uint layerMask,
        bool includeTriggers,
        EntityId excludeEntity,
        bool blockingOnly)
    {
        if (!PhysicsColliderProxy.TryCreate(excludeEntity, collider, start, out var moving))
            throw new ArgumentException("Shape cast requires an enabled, non-degenerate source collider.", nameof(collider));

        PhysicsShapeCast2D.ValidateSource(moving);

        // Validate both the entity position and the complete swept geometry.
        _ = start.Position + displacement;
        var end = moving.Bounds.Translate(displacement);
        var swept = new FixedBounds2(
            new FixedVector2(Fixed32.Min(moving.Bounds.Min.X, end.Min.X), Fixed32.Min(moving.Bounds.Min.Y, end.Min.Y)),
            new FixedVector2(Fixed32.Max(moving.Bounds.Max.X, end.Max.X), Fixed32.Max(moving.Bounds.Max.Y, end.Max.Y)));

        var candidates = _spatialIndex.QueryBounds(swept);
        hit = default;
        motionNormal = default;
        var found = false;
        PhysicsShapeCast2D.Contact best = default;
        EntityId bestEntity = default;
        var safeTime = ShapeCastMath2D.TimeScale;

        foreach (var target in candidates)
        {
            if (!Eligible(target) || !PhysicsShapeCast2D.TryCast(moving, target, displacement, out var contact, blockingOnly))
                continue;

            safeTime = System.Math.Min(safeTime, contact.Time.Lower);
            if (!found || IsEarlier(contact, target.Entity, best, bestEntity))
            {
                found = true;
                best = contact;
                bestEntity = target.Entity;
            }
        }

        if (!found)
            return false;

        const int TimeShift = 32; // Q48 time to Q16.16
        var fraction = Fixed32.FromRaw((int)((best.Time.Upper + (1L << TimeShift) - 1) >> TimeShift));
        var safeFraction = Fixed32.FromRaw((int)(safeTime >> TimeShift));
        var translation = displacement * safeFraction;

        // Fixed32 vector multiplication rounds each component. Verify the
        // actual resulting path, not merely its theoretical scalar fraction.
        if (!IsSafe(translation))
        {
            safeFraction = Fixed32.Max(Fixed32.Zero, safeFraction - Fixed32.Epsilon);
            translation = displacement * safeFraction;
            if (!IsSafe(translation))
            {
                safeFraction = Fixed32.Zero;
                translation = FixedVector2.Zero;
            }
        }

        hit = new PhysicsShapeCastHit2D(bestEntity, best.Normal, fraction, safeFraction, translation, best.StartedOverlapping);
        motionNormal = best.MotionNormal;
        return true;

        bool Eligible(PhysicsColliderProxy target) =>
            target.Entity != excludeEntity &&
            MatchesQuery(target.Collider, layerMask, includeTriggers) &&
            target.Bounds.Intersects(swept);

        bool IsSafe(FixedVector2 motion)
        {
            if (motion == FixedVector2.Zero)
                return true;
            foreach (var target in candidates)
            {
                if (Eligible(target) && PhysicsShapeCast2D.TryCast(moving, target, motion, out _, blockingOnly))
                    return false;
            }
            return true;
        }
    }

    private static bool IsEarlier(
        PhysicsShapeCast2D.Contact candidate, EntityId entity,
        PhysicsShapeCast2D.Contact best, EntityId bestEntity)
    {
        if (candidate.StartedOverlapping != best.StartedOverlapping)
            return candidate.StartedOverlapping;
        if (candidate.Time.Upper != best.Time.Upper)
            return candidate.Time.Upper < best.Time.Upper;
        return entity.Index < bestEntity.Index ||
            (entity.Index == bestEntity.Index && entity.Generation < bestEntity.Generation);
    }

    public bool Raycast(
        FixedVector2 origin,
        FixedVector2 direction,
        Fixed32 maxDistance,
        out PhysicsRaycastHit2D hit,
        uint layerMask = uint.MaxValue,
        bool includeTriggers = false)
    {
        if (maxDistance <= Fixed32.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxDistance),
                "Maximum raycast distance must be greater than zero.");
        }

        var directionLength = direction.Length();

        if (directionLength == Fixed32.Zero)
        {
            throw new ArgumentException(
                "Raycast direction must not be zero.",
                nameof(direction));
        }

        direction /= directionLength;

        var rayEnd = origin + direction * maxDistance;

        var rayBounds = new FixedBounds2(
            new FixedVector2(
                Fixed32.Min(origin.X, rayEnd.X),
                Fixed32.Min(origin.Y, rayEnd.Y)),
            new FixedVector2(
                Fixed32.Max(origin.X, rayEnd.X),
                Fixed32.Max(origin.Y, rayEnd.Y)));

        var candidates = _spatialIndex.QueryBounds(rayBounds);

        // Сохраняем стабильный порядок обработки кандидатов.
        candidates.Sort(
            static (left, right) =>
                left.Entity.Index.CompareTo(right.Entity.Index));

        var found = false;
        var closestDistance = maxDistance;

        hit = default;

        foreach (var proxy in candidates)
        {
            var entity = proxy.Entity;
            var collider = proxy.Collider;

            if (!MatchesQuery(collider, layerMask, includeTriggers))
            {
                continue;
            }

            if (!TryRaycastShape(
                    collider.Shape,
                    proxy.WorldPosition,
                    proxy.WorldRotation,
                    origin,
                    direction,
                    closestDistance,
                    out var distance,
                    out var normal))
            {
                continue;
            }

            var point = origin + direction * distance;

            hit = new PhysicsRaycastHit2D(
                entity,
                point,
                normal,
                distance);

            closestDistance = distance;
            found = true;
        }

        return found;
    }

    private static bool TryRaycastShape(
        PhysicsShape2D shape,
        FixedVector2 position,
        Fixed32 rotation,
        FixedVector2 origin,
        FixedVector2 direction,
        Fixed32 maxDistance,
        out Fixed32 distance,
        out FixedVector2 normal)
    {
        return shape.Type switch
        {
            PhysicsShapeType.Aabb =>
                TryRaycastAabb(
                    shape.Aabb,
                    position,
                    origin,
                    direction,
                    maxDistance,
                    out distance,
                    out normal),

            PhysicsShapeType.Circle =>
                TryRaycastCircle(
                    shape.Circle,
                    position,
                    origin,
                    direction,
                    maxDistance,
                    out distance,
                    out normal),

            PhysicsShapeType.Polygon =>
                TryRaycastPolygon(
                    shape.Polygon,
                    position,
                    rotation,
                    origin,
                    direction,
                    maxDistance,
                    out distance,
                    out normal),

            _ =>
                throw new InvalidOperationException(
                    $"Unsupported physics shape type '{shape.Type}'.")
        };
    }

    private static bool TryRaycastAabb(
        AabbShape2D shape,
        FixedVector2 position,
        FixedVector2 origin,
        FixedVector2 direction,
        Fixed32 maxDistance,
        out Fixed32 distance,
        out FixedVector2 normal)
    {
        var bounds =
            shape.GetBounds(
                position);

        var tMin =
            Fixed32.Zero;

        var tMax =
            maxDistance;

        var entryNormal =
            -direction;

        if (!ClipAxis(
                origin.X,
                direction.X,
                bounds.Min.X,
                bounds.Max.X,
                new FixedVector2(
                    Fixed32.FromInt(-1),
                    Fixed32.Zero),
                new FixedVector2(
                    Fixed32.One,
                    Fixed32.Zero),
                ref tMin,
                ref tMax,
                ref entryNormal))
        {
            distance = default;
            normal = default;
            return false;
        }

        if (!ClipAxis(
                origin.Y,
                direction.Y,
                bounds.Min.Y,
                bounds.Max.Y,
                new FixedVector2(
                    Fixed32.Zero,
                    Fixed32.FromInt(-1)),
                new FixedVector2(
                    Fixed32.Zero,
                    Fixed32.One),
                ref tMin,
                ref tMax,
                ref entryNormal))
        {
            distance = default;
            normal = default;
            return false;
        }

        if (tMax < Fixed32.Zero ||
            tMin > maxDistance)
        {
            distance = default;
            normal = default;
            return false;
        }

        if (tMin == Fixed32.Zero)
        {
            distance =
                Fixed32.Zero;

            normal =
                -direction;

            return true;
        }

        distance =
            tMin;

        normal =
            entryNormal;

        return true;
    }

    private static bool ClipAxis(
        Fixed32 origin,
        Fixed32 direction,
        Fixed32 minimum,
        Fixed32 maximum,
        FixedVector2 minimumNormal,
        FixedVector2 maximumNormal,
        ref Fixed32 tMin,
        ref Fixed32 tMax,
        ref FixedVector2 entryNormal)
    {
        if (direction == Fixed32.Zero)
        {
            return origin >= minimum &&
                   origin <= maximum;
        }

        var inverse =
            Fixed32.One /
            direction;

        var first =
            (minimum - origin) *
            inverse;

        var second =
            (maximum - origin) *
            inverse;

        var firstNormal =
            minimumNormal;

        var secondNormal =
            maximumNormal;

        if (first > second)
        {
            (first, second) =
                (second, first);

            (firstNormal, secondNormal) =
                (secondNormal, firstNormal);
        }

        if (first > tMin)
        {
            tMin =
                first;

            entryNormal =
                firstNormal;
        }

        tMax =
            Fixed32.Min(
                tMax,
                second);

        return tMin <= tMax;
    }

    private static bool TryRaycastCircle(
        CircleShape2D shape,
        FixedVector2 position,
        FixedVector2 origin,
        FixedVector2 direction,
        Fixed32 maxDistance,
        out Fixed32 distance,
        out FixedVector2 normal)
    {
        var offset =
            origin -
            position;

        var projection =
            offset.Dot(
                direction);

        var discriminant =
            projection * projection -
            (offset.LengthSquared() -
             shape.Radius * shape.Radius);

        if (discriminant < Fixed32.Zero)
        {
            distance = default;
            normal = default;
            return false;
        }

        var root =
            Fixed32.Sqrt(
                discriminant);

        var first =
            -projection -
            root;

        var second =
            -projection +
            root;

        Fixed32 candidate;

        if (first >= Fixed32.Zero)
        {
            candidate =
                first;
        }
        else if (second >= Fixed32.Zero)
        {
            candidate =
                second;
        }
        else
        {
            distance = default;
            normal = default;
            return false;
        }

        if (candidate > maxDistance)
        {
            distance = default;
            normal = default;
            return false;
        }

        var point =
            origin +
            direction *
            candidate;

        normal =
            (point - position).Normalize();

        if (normal == FixedVector2.Zero)
        {
            normal =
                -direction;
        }

        distance =
            candidate;

        return true;
    }

    private static bool TryRaycastPolygon(
        PolygonShape2D shape,
        FixedVector2 position,
        Fixed32 rotation,
        FixedVector2 origin,
        FixedVector2 direction,
        Fixed32 maxDistance,
        out Fixed32 distance,
        out FixedVector2 normal)
    {
        var tEnter =
            Fixed32.Zero;

        var tExit =
            maxDistance;

        var enterNormal =
            -direction;

        var inside =
            true;

        for (var i = 0;
             i < shape.VertexCount;
             i++)
        {
            var nextIndex =
                (i + 1) %
                shape.VertexCount;

            var start =
                Rotate(
                    shape.GetVertex(i),
                    rotation) +
                position;

            var end =
                Rotate(
                    shape.GetVertex(nextIndex),
                    rotation) +
                position;

            var edge =
                end -
                start;

            var outwardNormal =
                new FixedVector2(
                    edge.Y,
                    -edge.X).Normalize();

            var side =
                Cross(
                    edge,
                    origin - start);

            var sideDirection =
                Cross(
                    edge,
                    direction);

            if (side < Fixed32.Zero)
            {
                inside = false;
            }

            if (sideDirection == Fixed32.Zero)
            {
                if (side < Fixed32.Zero)
                {
                    distance = default;
                    normal = default;
                    return false;
                }

                continue;
            }

            var t =
                -side /
                sideDirection;

            if (sideDirection > Fixed32.Zero)
            {
                if (t > tEnter)
                {
                    tEnter =
                        t;

                    enterNormal =
                        outwardNormal;
                }
            }
            else
            {
                tExit =
                    Fixed32.Min(
                        tExit,
                        t);
            }

            if (tEnter > tExit)
            {
                distance = default;
                normal = default;
                return false;
            }
        }

        if (inside)
        {
            distance =
                Fixed32.Zero;

            normal =
                -direction;

            return true;
        }

        if (tEnter < Fixed32.Zero ||
            tEnter > maxDistance)
        {
            distance = default;
            normal = default;
            return false;
        }

        distance =
            tEnter;

        normal =
            enterNormal;

        return true;
    }

    public void OverlapPoint(
    FixedVector2 point,
    List<EntityId> results,
    uint layerMask = uint.MaxValue,
    bool includeTriggers = false)
    {
        ArgumentNullException.ThrowIfNull(results);

        results.Clear();

        var pointBounds = new FixedBounds2(point, point);

        foreach (var proxy in _spatialIndex.QueryBounds(pointBounds))
        {
            var entity = proxy.Entity;
            var collider = proxy.Collider;

            if (!MatchesQuery(collider, layerMask, includeTriggers))
            {
                continue;
            }

            if (ContainsPoint(
                    collider.Shape,
                    proxy.WorldPosition,
                    proxy.WorldRotation,
                    point))
            {
                results.Add(entity);
            }
        }

        SortEntities(results);
    }

    public void OverlapBounds(
    FixedBounds2 bounds,
    List<EntityId> results,
    uint layerMask = uint.MaxValue,
    bool includeTriggers = false)
    {
        ArgumentNullException.ThrowIfNull(results);

        results.Clear();

        var queryCollider = new Collider2D(
            new AabbShape2D(bounds.Size));

        var queryProxy = new PhysicsColliderProxy(
            default,
            bounds,
            queryCollider)
        {
            WorldPosition = bounds.Center
        };

        foreach (var proxy in _spatialIndex.QueryBounds(bounds))
        {
            if (!MatchesQuery(proxy.Collider, layerMask, includeTriggers))
            {
                continue;
            }

            if (_collisionDetector.TryDetectGeometry(
                    proxy,
                    queryProxy,
                    out _))
            {
                results.Add(proxy.Entity);
            }
        }

        SortEntities(results);
    }

    private static bool MatchesQuery(
        Collider2D collider,
        uint layerMask,
        bool includeTriggers)
    {
        return collider.Enabled &&
               (collider.CollisionLayer & layerMask) != 0 &&
               (includeTriggers || !collider.IsTrigger);
    }

    private static bool ContainsPoint(
    PhysicsShape2D shape,
    FixedVector2 position,
    Fixed32 rotation,
    FixedVector2 point)
    {
        return shape.Type switch
        {
            PhysicsShapeType.Aabb =>
                shape.Aabb
                    .GetBounds(position)
                    .Contains(point),

            PhysicsShapeType.Circle =>
                shape.Circle
                    .ContainsPoint(
                        position,
                        point),

            PhysicsShapeType.Polygon =>
                ContainsPointPolygon(
                    shape.Polygon,
                    position,
                    rotation,
                    point),

            _ =>
                throw new InvalidOperationException(
                    $"Unsupported physics shape type '{shape.Type}'.")
        };
    }

    private static bool ContainsPointPolygon(
    PolygonShape2D polygon,
    FixedVector2 position,
    Fixed32 rotation,
    FixedVector2 point)
    {
        for (var i = 0;
             i < polygon.VertexCount;
             i++)
        {
            var nextIndex =
                (i + 1) %
                polygon.VertexCount;

            var current =
                Rotate(
                    polygon.GetVertex(i),
                    rotation) +
                position;

            var next =
                Rotate(
                    polygon.GetVertex(nextIndex),
                    rotation) +
                position;

            var edge =
                next -
                current;

            var toPoint =
                point -
                current;

            var cross =
                edge.X * toPoint.Y -
                edge.Y * toPoint.X;

            if (cross < Fixed32.Zero)
            {
                return false;
            }
        }

        return true;
    }

    private static void SortEntities(
        List<EntityId> entities)
    {
        entities.Sort(
            static (left, right) =>
                left.Index.CompareTo(
                    right.Index));
    }

    private static FixedVector2 Rotate(
    FixedVector2 value,
    Fixed32 angle)
    {
        var cosine =
            Fixed32.Cos(angle);

        var sine =
            Fixed32.Sin(angle);

        return new FixedVector2(
            value.X * cosine -
            value.Y * sine,

            value.X * sine +
            value.Y * cosine);
    }

    private static Fixed32 Cross(
        FixedVector2 left,
        FixedVector2 right)
    {
        return
            left.X * right.Y -
            left.Y * right.X;
    }
}