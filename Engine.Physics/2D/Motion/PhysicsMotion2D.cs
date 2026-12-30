using Engine.Core.Math;
using Engine.ECS.Components;
using Engine.ECS.Entities;
using Engine.Physics.Components;
using Engine.Physics.Queries;
using static Engine.Physics.Queries.ShapeCastMath2D;

namespace Engine.Physics.Motion;

/// <summary>Resolves bounded, translational kinematic motion against current query geometry.</summary>
public static class PhysicsMotion2D
{
    private const int MaxIterations = 16;

    /// <summary>
    /// Resolves motion without writing ECS state. When sliding, each remaining
    /// displacement is constrained by encountered normals and cast again.
    /// </summary>
    /// <param name="queries">Query service for the current world.</param>
    /// <param name="collider">Source collider, including its shape and offset.</param>
    /// <param name="start">Source world transform; rotation and scale remain fixed.</param>
    /// <param name="displacement">Requested world-space translation.</param>
    /// <param name="slide">Whether to attempt sliding after the first contact.</param>
    /// <param name="maxIterations">Maximum number of casts (1 to 16).</param>
    /// <param name="layerMask">Target layer mask; defaults to the source CollisionMask.</param>
    /// <param name="excludeEntity">Full entity ID of the source, if present in the world.</param>
    /// <param name="contacts">Optional reusable list, cleared before resolving; hits are appended in cast order.</param>
    public static PhysicsMotionResult2D Resolve(
        PhysicsQuery2D queries,
        Collider2D collider,
        WorldTransform2D start,
        FixedVector2 displacement,
        bool slide = true,
        int maxIterations = 4,
        uint? layerMask = null,
        EntityId excludeEntity = default,
        List<PhysicsShapeCastHit2D>? contacts = null)
    {
        ArgumentNullException.ThrowIfNull(queries);
        if (maxIterations is < 1 or > MaxIterations)
            throw new ArgumentOutOfRangeException(nameof(maxIterations));

        contacts?.Clear();
        var current = start;
        var remaining = displacement;
        var mask = layerMask ?? collider.CollisionMask;
        var hitCount = 0;
        var lastHit = default(PhysicsShapeCastHit2D);
        Span<RawVector> normals = stackalloc RawVector[maxIterations];
        var normalCount = 0;

        for (var iteration = 0; iteration < maxIterations; iteration++)
        {
            // Even a zero displacement must query for initial penetration.
            if (!queries.ShapeCastForMotion(collider, current, remaining, out var hit, out var motionNormal,
                    mask, excludeEntity))
            {
                current.Position += remaining;
                return Result(PhysicsMotionStopReason2D.Completed);
            }

            hitCount++;
            lastHit = hit;
            contacts?.Add(hit);
            if (hit.StartedOverlapping)
                return Result(PhysicsMotionStopReason2D.StartedOverlapping);

            current.Position += hit.SafeTranslation;
            if (!slide)
                return Result(PhysicsMotionStopReason2D.Blocked);

            var residual = remaining - hit.SafeTranslation;
            if (residual == FixedVector2.Zero)
                return Result(PhysicsMotionStopReason2D.Completed);
            if (motionNormal == default)
                return Result(PhysicsMotionStopReason2D.Blocked);

            // Preserve all constraints during this call: an acute corner must
            // not reintroduce movement into a surface hit on an earlier cast.
            // The public Fixed32 unit normal may point slightly into the
            // real plane after rounding. Keep the underlying geometry direction.
            if (!normals[..normalCount].Contains(motionNormal))
                normals[normalCount++] = motionNormal;

            var projected = Project(residual, normals[..normalCount]);
            if (projected == FixedVector2.Zero)
                return Result(PhysicsMotionStopReason2D.Blocked);
            if (hit.SafeTranslation == FixedVector2.Zero && projected == remaining)
                return Result(PhysicsMotionStopReason2D.NoProgress);

            remaining = projected;
        }

        return Result(PhysicsMotionStopReason2D.IterationLimit);

        PhysicsMotionResult2D Result(PhysicsMotionStopReason2D reason) =>
            new(current.Position, current.Position - start.Position, hitCount, lastHit, reason);
    }

    private static FixedVector2 Project(FixedVector2 residual, ReadOnlySpan<RawVector> normals)
    {
        var rawResidual = new RawVector(residual);
        if (IsFeasible(rawResidual, normals))
            return residual;

        // In 2D the closest point of the continuous feasible cone is either
        // the origin or on a constraint line. Evaluate adjacent raw lattice
        // points around each exact projection; reject any inward rounding.
        // Int128 avoids Fixed32 dot/length overflow even for large motions.
        var best = FixedVector2.Zero;
        var lengthSquared = rawResidual.Dot(rawResidual);
        var bestDistance = lengthSquared;
        foreach (var normal in normals)
        {
            var n2 = normal.Dot(normal);
            var dot = rawResidual.Dot(normal);
            var x = FloorDiv((Int128)rawResidual.X * n2 - dot * normal.X, n2);
            var y = FloorDiv((Int128)rawResidual.Y * n2 - dot * normal.Y, n2);

            for (var dx = 0; dx <= 1; dx++)
            for (var dy = 0; dy <= 1; dy++)
            {
                var rawX = x + dx;
                var rawY = y + dy;
                if (rawX < int.MinValue || rawX > int.MaxValue ||
                    rawY < int.MinValue || rawY > int.MaxValue)
                    continue;

                var candidate = new FixedVector2(Fixed32.FromRaw((int)rawX), Fixed32.FromRaw((int)rawY));
                var rawCandidate = new RawVector(candidate);
                if (rawCandidate.Dot(rawCandidate) > lengthSquared || !IsFeasible(rawCandidate, normals))
                    continue;

                var differenceX = rawX - residual.X.RawValue;
                var differenceY = rawY - residual.Y.RawValue;
                var distance = differenceX * differenceX + differenceY * differenceY;
                // Stable tie order (first normal, then raw coordinate order).
                if (distance < bestDistance)
                {
                    best = candidate;
                    bestDistance = distance;
                }
            }
        }

        // Every chosen candidate is still cast before any further movement.
        return best;
    }

    private static bool IsFeasible(RawVector vector, ReadOnlySpan<RawVector> normals)
    {
        foreach (var normal in normals)
            if (vector.Dot(normal) < 0)
                return false;
        return true;
    }

    private static Int128 FloorDiv(Int128 numerator, Int128 denominator)
    {
        var quotient = numerator / denominator;
        return numerator % denominator < 0 ? quotient - 1 : quotient;
    }
}
