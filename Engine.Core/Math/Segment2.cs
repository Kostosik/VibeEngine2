
namespace Engine.Core.Math;

public readonly record struct Segment2
{
    public Segment2(Vector2 start, Vector2 end)
    {
        if (!start.IsFinite)
            throw new ArgumentOutOfRangeException(nameof(start));

        if (!end.IsFinite)
            throw new ArgumentOutOfRangeException(nameof(end));

        Start = start;
        End = end;
    }

    public Vector2 Start { get; }

    public Vector2 End { get; }

    public bool IsValid =>
        Start.IsFinite && End.IsFinite;

    public bool IsDegenerate => Start == End;

    public double LengthSquared
    {
        get
        {
            var dx = (double)End.X - Start.X;
            var dy = (double)End.Y - Start.Y;

            return dx * dx + dy * dy;
        }
    }

    public double Length => System.Math.Sqrt(LengthSquared);

    public Vector2 Midpoint => new(
        (float)(((double)Start.X + End.X) * 0.5),
        (float)(((double)Start.Y + End.Y) * 0.5));

    /// <summary>
    /// Returns a point along the segment.
    /// Amount must be in the range [0, 1].
    /// </summary>
    public Vector2 GetPoint(double amount)
    {
        if (!double.IsFinite(amount) || amount < 0.0 || amount > 1.0)
            throw new ArgumentOutOfRangeException(nameof(amount));

        return new Vector2(
            (float)((double)Start.X +
                ((double)End.X - Start.X) * amount),

            (float)((double)Start.Y +
                ((double)End.Y - Start.Y) * amount));
    }

    public Vector2 ClosestPoint(Vector2 point)
    {
        if (!IsValid)
            throw new InvalidOperationException("Segment is not initialized.");

        if (!point.IsFinite)
            throw new ArgumentOutOfRangeException(nameof(point));

        return GetPoint(GetClosestAmount(point));
    }


    public double DistanceSquaredTo(Vector2 point)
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

        var dx = (double)point.X - closestX;
        var dy = (double)point.Y - closestY;

        return dx * dx + dy * dy;
    }

    public double DistanceTo(Vector2 point)
    {
        return System.Math.Sqrt(DistanceSquaredTo(point));
    }


    /// <summary>
    /// Calculates the intersection with another segment.
    /// Collinear overlapping segments return Overlap.
    /// The overlap follows this segment's direction.
    /// </summary>
    public SegmentIntersectionType Intersect(
        Segment2 other,
        out Vector2 point,
        out Segment2 overlap)
    {
        point = default;
        overlap = default;

        if (!IsValid || !other.IsValid)
            throw new InvalidOperationException("Segment is not initialized.");

        var px = (double)Start.X;
        var py = (double)Start.Y;
        var rx = (double)End.X - Start.X;
        var ry = (double)End.Y - Start.Y;

        var qx = (double)other.Start.X;
        var qy = (double)other.Start.Y;
        var sx = (double)other.End.X - other.Start.X;
        var sy = (double)other.End.Y - other.Start.Y;

        var rr = rx * rx + ry * ry;
        var ss = sx * sx + sy * sy;

        // Both segments are points.
        if (rr == 0.0 && ss == 0.0)
        {
            if (Start != other.Start)
                return SegmentIntersectionType.None;

            point = Start;
            return SegmentIntersectionType.Point;
        }

        // This segment is a point.
        if (rr == 0.0)
        {
            if (!IsPointOnSegment(Start, other))
                return SegmentIntersectionType.None;

            point = Start;
            return SegmentIntersectionType.Point;
        }

        // The other segment is a point.
        if (ss == 0.0)
        {
            if (!IsPointOnSegment(other.Start, this))
                return SegmentIntersectionType.None;

            point = other.Start;
            return SegmentIntersectionType.Point;
        }

        var qpx = qx - px;
        var qpy = qy - py;

        var denominator = Cross(rx, ry, sx, sy);

        if (denominator != 0.0)
        {
            var t = Cross(qpx, qpy, sx, sy) / denominator;
            var u = Cross(qpx, qpy, rx, ry) / denominator;

            if (t < 0.0 || t > 1.0 ||
                u < 0.0 || u > 1.0)
            {
                return SegmentIntersectionType.None;
            }

            point = new Vector2(
                (float)(px + t * rx),
                (float)(py + t * ry));

            return SegmentIntersectionType.Point;
        }

        // Parallel but not collinear.
        if (Cross(qpx, qpy, rx, ry) != 0.0)
            return SegmentIntersectionType.None;

        // Collinear segments: project the other segment onto this one.
        var otherEndX = (double)other.End.X - px;
        var otherEndY = (double)other.End.Y - py;

        var t0 = (qpx * rx + qpy * ry) / rr;
        var t1 = (otherEndX * rx + otherEndY * ry) / rr;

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

        overlap = new Segment2(
            GetPoint(overlapStart),
            GetPoint(overlapEnd));

        return SegmentIntersectionType.Overlap;
    }

    public bool Intersects(Segment2 other)
    {
        return Intersect(other, out _, out _) !=
               SegmentIntersectionType.None;
    }

    private static bool IsPointOnSegment(
        Vector2 point,
        Segment2 segment)
    {
        var dx = (double)segment.End.X - segment.Start.X;
        var dy = (double)segment.End.Y - segment.Start.Y;

        var px = (double)point.X - segment.Start.X;
        var py = (double)point.Y - segment.Start.Y;

        if (Cross(px, py, dx, dy) != 0.0)
            return false;

        var dot = px * dx + py * dy;
        var lengthSquared = dx * dx + dy * dy;

        return dot >= 0.0 && dot <= lengthSquared;
    }

    private static double Cross(
        double ax,
        double ay,
        double bx,
        double by)
    {
        return ax * by - ay * bx;
    }


    /// <summary>
    /// Returns true when the segment intersects or touches the circle.
    /// </summary>
    public bool Intersects(Circle2 circle)
    {
        if (!IsValid)
            throw new InvalidOperationException("Segment is not initialized.");

        if (!circle.IsValid)
            return false;

        return DistanceSquaredTo(circle.Center) <=
               (double)circle.Radius * circle.Radius;
    }


    public Bounds2 GetBounds()
    {
        if (!IsValid)
            throw new InvalidOperationException("Segment is not initialized.");

        return new Bounds2(
            Vector2.Min(Start, End),
            Vector2.Max(Start, End));
    }

    public Segment2 Translate(Vector2 offset)
    {
        if (!offset.IsFinite)
            throw new ArgumentOutOfRangeException(nameof(offset));

        return new Segment2(
            TranslatePoint(Start, offset),
            TranslatePoint(End, offset));
    }

    private double GetClosestAmount(Vector2 point)
    {
        var dx = (double)End.X - Start.X;
        var dy = (double)End.Y - Start.Y;

        var lengthSquared = dx * dx + dy * dy;

        if (lengthSquared == 0.0)
            return 0.0;

        var px = (double)point.X - Start.X;
        var py = (double)point.Y - Start.Y;

        var amount = (px * dx + py * dy) / lengthSquared;

        return System.Math.Clamp(amount, 0.0, 1.0);
    }

    private static Vector2 TranslatePoint(
        Vector2 point,
        Vector2 offset)
    {
        var result = new Vector2(
            (float)((double)point.X + offset.X),
            (float)((double)point.Y + offset.Y));

        if (!result.IsFinite)
        {
            throw new InvalidOperationException(
                "Segment translation produced non-finite coordinates.");
        }

        return result;
    }
}
