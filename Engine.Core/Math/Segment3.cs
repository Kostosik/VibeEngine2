
namespace Engine.Core.Math;

public readonly record struct Segment3
{
    public Segment3(Vector3 start, Vector3 end)
    {
        if (!start.IsFinite)
            throw new ArgumentOutOfRangeException(nameof(start));

        if (!end.IsFinite)
            throw new ArgumentOutOfRangeException(nameof(end));

        Start = start;
        End = end;
    }

    public Vector3 Start { get; }

    public Vector3 End { get; }

    public bool IsValid =>
        Start.IsFinite && End.IsFinite;

    public bool IsDegenerate => Start == End;

    public double LengthSquared
    {
        get
        {
            var dx = (double)End.X - Start.X;
            var dy = (double)End.Y - Start.Y;
            var dz = (double)End.Z - Start.Z;

            return dx * dx + dy * dy + dz * dz;
        }
    }

    public double Length => System.Math.Sqrt(LengthSquared);

    public Vector3 Midpoint => new(
        (float)(((double)Start.X + End.X) * 0.5),
        (float)(((double)Start.Y + End.Y) * 0.5),
        (float)(((double)Start.Z + End.Z) * 0.5));

    /// <summary>
    /// Returns a point along the segment.
    /// Amount must be in the range [0, 1].
    /// </summary>
    public Vector3 GetPoint(double amount)
    {
        if (!double.IsFinite(amount) || amount < 0.0 || amount > 1.0)
            throw new ArgumentOutOfRangeException(nameof(amount));

        return new Vector3(
            (float)((double)Start.X +
                ((double)End.X - Start.X) * amount),

            (float)((double)Start.Y +
                ((double)End.Y - Start.Y) * amount),

            (float)((double)Start.Z +
                ((double)End.Z - Start.Z) * amount));
    }

    public Vector3 ClosestPoint(Vector3 point)
    {
        if (!IsValid)
            throw new InvalidOperationException("Segment is not initialized.");

        if (!point.IsFinite)
            throw new ArgumentOutOfRangeException(nameof(point));

        return GetPoint(GetClosestAmount(point));
    }


    public double DistanceSquaredTo(Vector3 point)
    {
        if (!IsValid)
            throw new InvalidOperationException("Segment is not initialized.");

        if (!point.IsFinite)
            throw new ArgumentOutOfRangeException(nameof(point));

        var amount = GetClosestAmount(point);

        var closestX =
            (double)Start.X + ((double)End.X - Start.X) * amount;

        var closestY =
            (double)Start.Y + ((double)End.Y - Start.Y) * amount;

        var closestZ =
            (double)Start.Z + ((double)End.Z - Start.Z) * amount;

        var dx = (double)point.X - closestX;
        var dy = (double)point.Y - closestY;
        var dz = (double)point.Z - closestZ;

        return dx * dx + dy * dy + dz * dz;
    }

    public double DistanceTo(Vector3 point)
    {
        return System.Math.Sqrt(DistanceSquaredTo(point));
    }




    /// <summary>
    /// Calculates the intersection with another segment.
    /// Collinear overlapping segments return Overlap.
    /// The overlap follows this segment's direction.
    /// </summary>
    public SegmentIntersectionType Intersect(
        Segment3 other,
        out Vector3 point,
        out Segment3 overlap)
    {
        point = default;
        overlap = default;

        if (!IsValid || !other.IsValid)
            throw new InvalidOperationException("Segment is not initialized.");

        var ux = (double)End.X - Start.X;
        var uy = (double)End.Y - Start.Y;
        var uz = (double)End.Z - Start.Z;

        var vx = (double)other.End.X - other.Start.X;
        var vy = (double)other.End.Y - other.Start.Y;
        var vz = (double)other.End.Z - other.Start.Z;

        var uu = Dot(ux, uy, uz, ux, uy, uz);
        var vv = Dot(vx, vy, vz, vx, vy, vz);

        // Both segments are points.
        if (uu == 0.0 && vv == 0.0)
        {
            if (Start != other.Start)
                return SegmentIntersectionType.None;

            point = Start;
            return SegmentIntersectionType.Point;
        }

        // This segment is a point.
        if (uu == 0.0)
        {
            if (!IsPointOnSegment(Start, other))
                return SegmentIntersectionType.None;

            point = Start;
            return SegmentIntersectionType.Point;
        }

        // The other segment is a point.
        if (vv == 0.0)
        {
            if (!IsPointOnSegment(other.Start, this))
                return SegmentIntersectionType.None;

            point = other.Start;
            return SegmentIntersectionType.Point;
        }

        var rx = (double)other.Start.X - Start.X;
        var ry = (double)other.Start.Y - Start.Y;
        var rz = (double)other.Start.Z - Start.Z;

        Cross(
            ux, uy, uz,
            vx, vy, vz,
            out var nx, out var ny, out var nz);

        var normalSquared = Dot(nx, ny, nz, nx, ny, nz);

        if (normalSquared != 0.0)
        {
            // Non-parallel lines must be coplanar to intersect.
            if (Dot(rx, ry, rz, nx, ny, nz) != 0.0)
                return SegmentIntersectionType.None;

            Cross(
                rx, ry, rz,
                vx, vy, vz,
                out var firstCrossX,
                out var firstCrossY,
                out var firstCrossZ);

            Cross(
                rx, ry, rz,
                ux, uy, uz,
                out var secondCrossX,
                out var secondCrossY,
                out var secondCrossZ);

            var firstAmount =
                Dot(firstCrossX, firstCrossY, firstCrossZ,
                    nx, ny, nz) / normalSquared;

            var secondAmount =
                Dot(secondCrossX, secondCrossY, secondCrossZ,
                    nx, ny, nz) / normalSquared;

            if (firstAmount < 0.0 || firstAmount > 1.0 ||
                secondAmount < 0.0 || secondAmount > 1.0)
            {
                return SegmentIntersectionType.None;
            }

            point = GetPoint(firstAmount);
            return SegmentIntersectionType.Point;
        }

        // Parallel segments: check collinearity.
        Cross(
            rx, ry, rz,
            ux, uy, uz,
            out var collinearX,
            out var collinearY,
            out var collinearZ);

        if (collinearX != 0.0 ||
            collinearY != 0.0 ||
            collinearZ != 0.0)
        {
            return SegmentIntersectionType.None;
        }

        // Project the other segment onto this segment.
        var otherEndX = (double)other.End.X - Start.X;
        var otherEndY = (double)other.End.Y - Start.Y;
        var otherEndZ = (double)other.End.Z - Start.Z;

        var t0 = Dot(rx, ry, rz, ux, uy, uz) / uu;
        var t1 = Dot(otherEndX, otherEndY, otherEndZ,
                     ux, uy, uz) / uu;

        var overlapStart = System.Math.Max(
            0.0,
            System.Math.Min(t0, t1));

        var overlapEnd = System.Math.Min(
            1.0,
            System.Math.Max(t0, t1));

        if (overlapStart > overlapEnd)
            return SegmentIntersectionType.None;

        if (overlapStart == overlapEnd)
        {
            point = GetPoint(overlapStart);
            return SegmentIntersectionType.Point;
        }

        overlap = new Segment3(
            GetPoint(overlapStart),
            GetPoint(overlapEnd));

        return SegmentIntersectionType.Overlap;
    }

    public bool Intersects(Segment3 other)
    {
        return Intersect(other, out _, out _) !=
               SegmentIntersectionType.None;
    }

    private static bool IsPointOnSegment(
        Vector3 point,
        Segment3 segment)
    {
        var dx = (double)segment.End.X - segment.Start.X;
        var dy = (double)segment.End.Y - segment.Start.Y;
        var dz = (double)segment.End.Z - segment.Start.Z;

        var px = (double)point.X - segment.Start.X;
        var py = (double)point.Y - segment.Start.Y;
        var pz = (double)point.Z - segment.Start.Z;

        Cross(
            px, py, pz,
            dx, dy, dz,
            out var cx, out var cy, out var cz);

        if (cx != 0.0 || cy != 0.0 || cz != 0.0)
            return false;

        var dot = Dot(px, py, pz, dx, dy, dz);
        var lengthSquared = Dot(dx, dy, dz, dx, dy, dz);

        return dot >= 0.0 && dot <= lengthSquared;
    }

    private static double Dot(
        double ax, double ay, double az,
        double bx, double by, double bz)
    {
        return ax * bx + ay * by + az * bz;
    }

    private static void Cross(
        double ax, double ay, double az,
        double bx, double by, double bz,
        out double x, out double y, out double z)
    {
        x = ay * bz - az * by;
        y = az * bx - ax * bz;
        z = ax * by - ay * bx;
    }


    /// <summary>
    /// Returns true when the segment intersects or touches the sphere.
    /// </summary>
    public bool Intersects(Sphere3 sphere)
    {
        if (!IsValid)
            throw new InvalidOperationException("Segment is not initialized.");

        if (!sphere.IsValid)
            return false;

        return DistanceSquaredTo(sphere.Center) <=
               (double)sphere.Radius * sphere.Radius;
    }


    public Bounds3 GetBounds()
    {
        if (!IsValid)
            throw new InvalidOperationException("Segment is not initialized.");

        return new Bounds3(
            Vector3.Min(Start, End),
            Vector3.Max(Start, End));
    }

    public Segment3 Translate(Vector3 offset)
    {
        if (!offset.IsFinite)
            throw new ArgumentOutOfRangeException(nameof(offset));

        return new Segment3(
            TranslatePoint(Start, offset),
            TranslatePoint(End, offset));
    }

    private double GetClosestAmount(Vector3 point)
    {
        var dx = (double)End.X - Start.X;
        var dy = (double)End.Y - Start.Y;
        var dz = (double)End.Z - Start.Z;

        var lengthSquared =
            dx * dx + dy * dy + dz * dz;

        if (lengthSquared == 0.0)
            return 0.0;

        var px = (double)point.X - Start.X;
        var py = (double)point.Y - Start.Y;
        var pz = (double)point.Z - Start.Z;

        var amount =
            (px * dx + py * dy + pz * dz) / lengthSquared;

        return System.Math.Clamp(amount, 0.0, 1.0);
    }

    private static Vector3 TranslatePoint(
        Vector3 point,
        Vector3 offset)
    {
        var result = new Vector3(
            (float)((double)point.X + offset.X),
            (float)((double)point.Y + offset.Y),
            (float)((double)point.Z + offset.Z));

        if (!result.IsFinite)
        {
            throw new InvalidOperationException(
                "Segment translation produced non-finite coordinates.");
        }

        return result;
    }
}
