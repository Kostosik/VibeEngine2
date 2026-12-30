using System.Buffers;
using Engine.Core.Math;
using Engine.Physics.BroadPhase;
using Engine.Physics.Shapes;
using static Engine.Physics.Queries.ShapeCastMath2D;

namespace Engine.Physics.Queries;

internal static class PhysicsShapeCast2D
{
    internal readonly record struct Contact(
        TimeBracket Time, FixedVector2 Normal, bool StartedOverlapping, RawVector MotionNormal)
    {
        public Contact(TimeBracket time, RawVector normal)
            : this(time, ShapeCastMath2D.Normal(normal), false, normal) { }

        public static Contact Overlap => new(default, FixedVector2.Zero, true, default);
    }

    public static void ValidateSource(PhysicsColliderProxy proxy)
    {
        if (proxy.Collider.Shape.Type != PhysicsShapeType.Polygon)
            return;

        var count = VertexCount(proxy);
        RawVector[]? rented = null;
        try
        {
            Span<RawVector> vertices = count <= 64 ? stackalloc RawVector[count] :
                (rented = ArrayPool<RawVector>.Shared.Rent(count)).AsSpan(0, count);
            FillVertices(proxy, vertices);
        }
        finally
        {
            if (rented != null)
                ArrayPool<RawVector>.Shared.Return(rented);
        }
    }

    public static bool TryCast(
        PhysicsColliderProxy moving, PhysicsColliderProxy target,
        FixedVector2 displacement, out Contact contact, bool blockingOnly = false)
    {
        var delta = new RawVector(displacement);
        if (!SweptBoundsIntersect(moving.Bounds, target.Bounds, delta))
        {
            contact = default;
            return false;
        }
        var aCircle = moving.Collider.Shape.Type == PhysicsShapeType.Circle;
        var bCircle = target.Collider.Shape.Type == PhysicsShapeType.Circle;
        if (aCircle && bCircle)
        {
            return CastCircle(
                new RawVector(moving.WorldPosition) - new RawVector(target.WorldPosition),
                delta, (long)moving.Collider.Shape.Circle.Radius.RawValue +
                target.Collider.Shape.Circle.Radius.RawValue, out contact, blockingOnly);
        }

        var aCount = aCircle ? 0 : VertexCount(moving);
        var bCount = bCircle ? 0 : VertexCount(target);
        RawVector[]? rentedA = null;
        RawVector[]? rentedB = null;
        try
        {
            Span<RawVector> a = aCount <= 64 ? stackalloc RawVector[aCount] :
                (rentedA = ArrayPool<RawVector>.Shared.Rent(aCount)).AsSpan(0, aCount);
            Span<RawVector> b = bCount <= 64 ? stackalloc RawVector[bCount] :
                (rentedB = ArrayPool<RawVector>.Shared.Rent(bCount)).AsSpan(0, bCount);
            if (!aCircle)
                FillVertices(moving, a);
            if (!bCircle)
                FillVertices(target, b);

            if (aCircle)
                return CastCirclePolygon(new RawVector(moving.WorldPosition),
                    moving.Collider.Shape.Circle.Radius.RawValue, delta, b, out contact, blockingOnly);
            if (bCircle)
            {
                if (!CastCirclePolygon(new RawVector(target.WorldPosition),
                        target.Collider.Shape.Circle.Radius.RawValue, -delta, a, out contact, blockingOnly))
                    return false;
                contact = contact with { Normal = -contact.Normal, MotionNormal = -contact.MotionNormal };
                return true;
            }

            return CastPolygons(a, b, delta, out contact, blockingOnly);
        }
        finally
        {
            if (rentedA != null)
                ArrayPool<RawVector>.Shared.Return(rentedA);
            if (rentedB != null)
                ArrayPool<RawVector>.Shared.Return(rentedB);
        }
    }

    // A continuous AABB test is a conservative rejection step for every
    // shape pair. It avoids expensive narrow-phase tests across the entire
    // rectangular envelope of a long diagonal displacement.
    private static bool SweptBoundsIntersect(FixedBounds2 a, FixedBounds2 b, RawVector delta)
    {
        var enter = Rational.Zero;
        var exit = Rational.One;
        return ClipBoundsAxis(a.Min.X.RawValue, a.Max.X.RawValue, b.Min.X.RawValue, b.Max.X.RawValue,
                   delta.X, ref enter, ref exit) &&
               ClipBoundsAxis(a.Min.Y.RawValue, a.Max.Y.RawValue, b.Min.Y.RawValue, b.Max.Y.RawValue,
                   delta.Y, ref enter, ref exit);
    }

    private static bool ClipBoundsAxis(long minA, long maxA, long minB, long maxB,
        long delta, ref Rational enter, ref Rational exit)
    {
        if (delta == 0)
            return minA <= maxB && minB <= maxA;

        var first = delta > 0 ? new Rational(minB - maxA, delta) :
            new Rational(minA - maxB, -delta);
        var last = delta > 0 ? new Rational(maxB - minA, delta) :
            new Rational(maxA - minB, -delta);
        if (first.CompareTo(enter) > 0)
            enter = first;
        if (last.CompareTo(exit) < 0)
            exit = last;
        return enter.CompareTo(exit) <= 0;
    }

    private static int VertexCount(PhysicsColliderProxy proxy) =>
        proxy.Collider.Shape.Type == PhysicsShapeType.Aabb ? 4 : proxy.Collider.Shape.Polygon.VertexCount;

    private static void FillVertices(PhysicsColliderProxy proxy, Span<RawVector> vertices)
    {
        if (proxy.Collider.Shape.Type == PhysicsShapeType.Aabb)
        {
            var min = new RawVector(proxy.Bounds.Min);
            var max = new RawVector(proxy.Bounds.Max);
            vertices[0] = min;
            vertices[1] = new(max.X, min.Y);
            vertices[2] = max;
            vertices[3] = new(min.X, max.Y);
        }
        else
        {
            for (var i = 0; i < vertices.Length; i++)
                vertices[i] = new(proxy.GetWorldPolygonVertex(i));
        }

        // Rotation/scale quantization can collapse very small polygons.
        // Refuse ambiguous geometry rather than silently allow tunneling.
        var positive = false;
        for (var i = 0; i < vertices.Length; i++)
        {
            var edge = vertices[(i + 1) % vertices.Length] - vertices[i];
            var next = vertices[(i + 2) % vertices.Length] - vertices[(i + 1) % vertices.Length];
            var cross = edge.Cross(next);
            if (edge == default || cross < 0)
                throw new ArgumentException("Shape cast requires non-degenerate convex world geometry.");
            positive |= cross > 0;
        }
        if (!positive)
            throw new ArgumentException("Shape cast requires non-degenerate convex world geometry.");
    }

    private static bool CastPolygons(
        ReadOnlySpan<RawVector> a, ReadOnlySpan<RawVector> b,
        RawVector delta, out Contact contact, bool blockingOnly)
    {
        contact = default;
        var enter = Rational.Zero;
        // For blocking motion, keep the exit bound beyond t=1 so an
        // inward endpoint contact is distinct from a single-instant graze.
        var exit = blockingOnly ? new Rational(2, 1) : Rational.One;
        RawVector entryNormal = default;
        RawVector touchNormal = default;
        var initialContact = true;
        var initialOverlap = true;
        var inward = true;
        if (!ClipAxes(a, a, b, delta, ref enter, ref exit, ref entryNormal,
                ref touchNormal, ref initialContact, ref initialOverlap, ref inward, blockingOnly) ||
            !ClipAxes(b, a, b, delta, ref enter, ref exit, ref entryNormal,
                ref touchNormal, ref initialContact, ref initialOverlap, ref inward, blockingOnly))
            return false;

        if (initialContact)
        {
            if (initialOverlap)
            {
                contact = Contact.Overlap;
                return true;
            }
            if (!inward)
                return false;

            contact = new(default, touchNormal);
            return true;
        }

        if (blockingOnly && (enter.CompareTo(Rational.One) > 0 || enter.CompareTo(exit) >= 0))
            return false;

        contact = new(enter.Bracket(), entryNormal);
        return true;
    }

    private static bool ClipAxes(
        ReadOnlySpan<RawVector> axes, ReadOnlySpan<RawVector> a, ReadOnlySpan<RawVector> b,
        RawVector delta, ref Rational enter, ref Rational exit, ref RawVector entryNormal,
        ref RawVector touchNormal, ref bool initialContact, ref bool initialOverlap, ref bool inward, bool blockingOnly)
    {
        for (var i = 0; i < axes.Length; i++)
        {
            var axis = (axes[(i + 1) % axes.Length] - axes[i]).Outward;
            Project(a, axis, out var minA, out var maxA);
            Project(b, axis, out var minB, out var maxB);
            var speed = delta.Dot(axis);
            if (maxA < minB || maxB < minA)
                initialContact = initialOverlap = false;
            else if (maxA == minB || maxB == minA)
            {
                initialOverlap = false;
                var toward = maxA == minB ? speed > 0 : speed < 0;
                inward &= toward;
                if (touchNormal == default)
                    touchNormal = maxA == minB ? -axis : axis;
            }

            if (speed == 0)
            {
                // A stationary separating/touching axis means the two
                // interiors can never intersect during this translation.
                if (maxA < minB || maxB < minA ||
                    (blockingOnly && (maxA == minB || maxB == minA)))
                    return false;
                continue;
            }

            var first = speed > 0 ? new Rational(minB - maxA, speed) :
                new Rational(minA - maxB, -speed);
            var last = speed > 0 ? new Rational(maxB - minA, speed) :
                new Rational(maxA - minB, -speed);
            if (first.CompareTo(enter) > 0)
            {
                enter = first;
                entryNormal = speed > 0 ? -axis : axis;
            }
            if (last.CompareTo(exit) < 0)
                exit = last;
            if (enter.CompareTo(exit) > 0)
                return false;
        }
        return true;
    }

    private static void Project(ReadOnlySpan<RawVector> vertices, RawVector axis,
        out Int128 min, out Int128 max)
    {
        min = max = vertices[0].Dot(axis);
        foreach (var vertex in vertices[1..])
        {
            var projection = vertex.Dot(axis);
            min = Int128.Min(min, projection);
            max = Int128.Max(max, projection);
        }
    }

    private static bool CastCircle(RawVector p, RawVector delta, long radius, out Contact contact, bool blockingOnly)
    {
        contact = default;
        var r2 = (Int128)radius * radius;
        var c = p.Dot(p) - r2;
        var b = p.Dot(delta);
        if (c < 0)
        {
            contact = Contact.Overlap;
            return true;
        }
        if (c == 0)
        {
            if (b >= 0)
                return false;
            contact = new(default, p);
            return true;
        }

        var a = delta.Dot(delta);
        if (a == 0 || b >= 0)
            return false;

        // B² - A*C = A*r² - cross(p, delta)². The latter
        // avoids overflowing a product of two large world distances.
        var ar2 = (UInt128)a * (UInt128)r2;
        var cross = (UInt128)Int128.Abs(p.Cross(delta));
        if (cross != 0 && cross > ar2 / cross)
            return false;
        var discriminant = ar2 - cross * cross;
        if (blockingOnly && discriminant == 0)
            return false;

        var root = new Root(-b, a, discriminant);
        if (root.CompareTo(Rational.One) > 0)
            return false;

        var time = root.Bracket();
        var nx = (Int128)p.X * TimeScale + (Int128)delta.X * time.Lower;
        var ny = (Int128)p.Y * TimeScale + (Int128)delta.Y * time.Lower;
        // Keep the public normal unchanged and retain extra precision for
        // motion. Bound the raw direction so projection products fit Int128.
        var motionNormal = blockingOnly ? MotionDirection(nx, ny) : default;
        contact = new(time, Normal(nx, ny), false, motionNormal);
        return true;
    }

    private static bool CastCirclePolygon(
        RawVector center, long radius, RawVector delta,
        ReadOnlySpan<RawVector> vertices, out Contact contact, bool blockingOnly)
    {
        contact = default;
        var r2 = (UInt128)radius * (UInt128)radius;
        var inside = true;
        var touch = false;
        RawVector touchNormal = default;

        // Initial circle/convex polygon classification by exact segment distance.
        for (var i = 0; i < vertices.Length; i++)
        {
            var start = vertices[i];
            var edge = vertices[(i + 1) % vertices.Length] - start;
            var p = center - start;
            var outward = edge.Outward;
            var side = p.Dot(outward);
            inside &= side <= 0;
            var projection = p.Dot(edge);
            var length2 = edge.Dot(edge);
            int compare;
            RawVector normal;
            if (projection >= 0 && projection <= length2)
            {
                compare = CompareSquare(side, r2 * (UInt128)length2);
                normal = side >= 0 ? outward : -outward;
            }
            else
            {
                var offset = projection < 0 ? p : p - edge;
                compare = ((UInt128)offset.Dot(offset)).CompareTo(r2);
                normal = offset;
            }

            if (compare < 0)
            {
                contact = Contact.Overlap;
                return true;
            }
            if (compare == 0)
            {
                touch = true;
                touchNormal = normal;
            }
        }

        if (inside)
        {
            contact = Contact.Overlap;
            return true;
        }
        if (touch)
        {
            if (delta.Dot(touchNormal) >= 0)
                return false;
            contact = new(default, touchNormal);
            return true;
        }

        // Expanded polygon = outward offset faces + rounded vertex regions.
        // Test the actual face segment and vertex disks; an expanded AABB
        // would incorrectly block paths outside rounded corners.
        var found = false;
        for (var i = 0; i < vertices.Length; i++)
        {
            var p = center - vertices[i];
            var edge = vertices[(i + 1) % vertices.Length] - vertices[i];
            var outward = edge.Outward;
            var side = p.Dot(outward);
            var speed = delta.Dot(outward);
            var length2 = edge.Dot(edge);
            var k = r2 * (UInt128)length2;
            if (side > 0 && speed < 0 && CompareSquare(side, k) > 0)
            {
                var root = new Root(side, -speed, k);
                if (root.CompareTo(Rational.One) <= 0 &&
                    InSegment(root, p.Dot(edge), delta.Dot(edge), length2))
                {
                    SelectEarlier(new(root.Bracket(), outward), ref found, ref contact);
                }
            }

            if (CastCircle(p, delta, radius, out var vertex, blockingOnly))
                SelectEarlier(vertex, ref found, ref contact);
        }
        return found;
    }

    private static bool InSegment(Root time, Int128 start, Int128 speed, Int128 length2)
    {
        if (speed == 0)
            return start >= 0 && start <= length2;
        if (speed > 0)
            return time.CompareTo(new Rational(-start, speed)) >= 0 &&
                   time.CompareTo(new Rational(length2 - start, speed)) <= 0;
        return time.CompareTo(new Rational(start - length2, -speed)) >= 0 &&
               time.CompareTo(new Rational(start, -speed)) <= 0;
    }

    private static void SelectEarlier(Contact candidate, ref bool found, ref Contact best)
    {
        if (!found || candidate.Time.Upper < best.Time.Upper)
        {
            best = candidate;
            found = true;
        }
        else if (candidate.Time.Lower < best.Time.Lower)
        {
            // Preserve a conservative lower bound even for sub-tick ties.
            best = best with { Time = best.Time with { Lower = candidate.Time.Lower } };
        }
    }
}
