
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

    public void GetClosestPoints(
    Segment3 other,
    out Vector3 pointOnThis,
    out Vector3 pointOnOther)
    {
        GetClosestAmounts(
            other,
            out var thisAmount,
            out var otherAmount);

        pointOnThis = GetPoint(thisAmount);
        pointOnOther = other.GetPoint(otherAmount);
    }

    public double DistanceSquaredTo(Segment3 other)
    {
        GetClosestAmounts(
            other,
            out var thisAmount,
            out var otherAmount);

        return GetDistanceSquaredAt(
            other,
            thisAmount,
            otherAmount);
    }

    public double DistanceTo(Segment3 other)
    {
        return System.Math.Sqrt(DistanceSquaredTo(other));
    }

    private void GetClosestAmounts(
    Segment3 other,
    out double thisAmount,
    out double otherAmount)
    {
        if (!IsValid || !other.IsValid)
            throw new InvalidOperationException("Segment is not initialized.");

        var bestDistanceSquared = double.PositiveInfinity;
        var bestThisAmount = 0.0;
        var bestOtherAmount = 0.0;

        // Boundary candidates.
        ConsiderClosestCandidate(
            other,
            0.0,
            other.GetClosestAmount(Start),
            ref bestDistanceSquared,
            ref bestThisAmount,
            ref bestOtherAmount);

        ConsiderClosestCandidate(
            other,
            1.0,
            other.GetClosestAmount(End),
            ref bestDistanceSquared,
            ref bestThisAmount,
            ref bestOtherAmount);

        ConsiderClosestCandidate(
            other,
            GetClosestAmount(other.Start),
            0.0,
            ref bestDistanceSquared,
            ref bestThisAmount,
            ref bestOtherAmount);

        ConsiderClosestCandidate(
            other,
            GetClosestAmount(other.End),
            1.0,
            ref bestDistanceSquared,
            ref bestThisAmount,
            ref bestOtherAmount);

        // Interior candidate, when it exists within both segments.
        if (GeometryPredicates.TryGetSegmentClosestParameters(
                this,
                other,
                out var interiorThisAmount,
                out var interiorOtherAmount))
        {
            ConsiderClosestCandidate(
                other,
                interiorThisAmount,
                interiorOtherAmount,
                ref bestDistanceSquared,
                ref bestThisAmount,
                ref bestOtherAmount);
        }

        thisAmount = bestThisAmount;
        otherAmount = bestOtherAmount;
    }

    private void ConsiderClosestCandidate(
        Segment3 other,
        double thisAmount,
        double otherAmount,
        ref double bestDistanceSquared,
        ref double bestThisAmount,
        ref double bestOtherAmount)
    {
        var distanceSquared = GetDistanceSquaredAt(
            other,
            thisAmount,
            otherAmount);

        if (distanceSquared >= bestDistanceSquared)
            return;

        bestDistanceSquared = distanceSquared;
        bestThisAmount = thisAmount;
        bestOtherAmount = otherAmount;
    }

    private double GetDistanceSquaredAt(
        Segment3 other,
        double thisAmount,
        double otherAmount)
    {
        var thisX = (double)Start.X +
                    ((double)End.X - Start.X) * thisAmount;
        var thisY = (double)Start.Y +
                    ((double)End.Y - Start.Y) * thisAmount;
        var thisZ = (double)Start.Z +
                    ((double)End.Z - Start.Z) * thisAmount;

        var otherX = (double)other.Start.X +
                     ((double)other.End.X - other.Start.X) * otherAmount;
        var otherY = (double)other.Start.Y +
                     ((double)other.End.Y - other.Start.Y) * otherAmount;
        var otherZ = (double)other.Start.Z +
                     ((double)other.End.Z - other.Start.Z) * otherAmount;

        var dx = thisX - otherX;
        var dy = thisY - otherY;
        var dz = thisZ - otherZ;

        return dx * dx + dy * dy + dz * dz;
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

        if (IsDegenerate)
        {
            if (!GeometryPredicates.IsPointOnSegment(Start, other))
                return SegmentIntersectionType.None;

            point = Start;
            return SegmentIntersectionType.Point;
        }

        if (other.IsDegenerate)
        {
            if (!GeometryPredicates.IsPointOnSegment(other.Start, this))
                return SegmentIntersectionType.None;

            point = other.Start;
            return SegmentIntersectionType.Point;
        }

        if (GeometryPredicates.AreParallel(this, other))
        {
            if (!GeometryPredicates.AreCollinear(other.Start, this))
                return SegmentIntersectionType.None;

            return IntersectCollinear(
                other,
                out point,
                out overlap);
        }

        // Preserve exact shared endpoint coordinates.
        if (GeometryPredicates.IsPointOnSegment(other.Start, this))
        {
            point = other.Start;
            return SegmentIntersectionType.Point;
        }

        if (GeometryPredicates.IsPointOnSegment(other.End, this))
        {
            point = other.End;
            return SegmentIntersectionType.Point;
        }

        if (GeometryPredicates.IsPointOnSegment(Start, other))
        {
            point = Start;
            return SegmentIntersectionType.Point;
        }

        if (GeometryPredicates.IsPointOnSegment(End, other))
        {
            point = End;
            return SegmentIntersectionType.Point;
        }

        if (!GeometryPredicates.TryGetSegmentIntersectionParameters(
                this, other, out var firstAmount, out _))
        {
            return SegmentIntersectionType.None;
        }

        point = GetPoint(firstAmount);
        return SegmentIntersectionType.Point;
    }

    private SegmentIntersectionType IntersectCollinear(
        Segment3 other,
        out Vector3 point,
        out Segment3 overlap)
    {
        point = default;
        overlap = default;

        var dx = System.Math.Abs((double)End.X - Start.X);
        var dy = System.Math.Abs((double)End.Y - Start.Y);
        var dz = System.Math.Abs((double)End.Z - Start.Z);

        var axis = dx >= dy && dx >= dz
            ? 0
            : dy >= dz
                ? 1
                : 2;

        var firstStart = GetProjection(Start, axis);
        var firstEnd = GetProjection(End, axis);
        var secondStart = GetProjection(other.Start, axis);
        var secondEnd = GetProjection(other.End, axis);

        var minimum = System.Math.Max(
            System.Math.Min(firstStart, firstEnd),
            System.Math.Min(secondStart, secondEnd));

        var maximum = System.Math.Min(
            System.Math.Max(firstStart, firstEnd),
            System.Math.Max(secondStart, secondEnd));

        if (minimum > maximum)
            return SegmentIntersectionType.None;

        var minimumPoint = GetEndpointAtProjection(
            this, other, axis, minimum);

        if (minimum == maximum)
        {
            point = minimumPoint;
            return SegmentIntersectionType.Point;
        }

        var maximumPoint = GetEndpointAtProjection(
            this, other, axis, maximum);

        overlap = firstStart < firstEnd
            ? new Segment3(minimumPoint, maximumPoint)
            : new Segment3(maximumPoint, minimumPoint);

        return SegmentIntersectionType.Overlap;
    }

    private static float GetProjection(Vector3 point, int axis)
    {
        return axis switch
        {
            0 => point.X,
            1 => point.Y,
            _ => point.Z
        };
    }

    private static Vector3 GetEndpointAtProjection(
        Segment3 first,
        Segment3 second,
        int axis,
        float projection)
    {
        if (GetProjection(first.Start, axis) == projection)
            return first.Start;

        if (GetProjection(first.End, axis) == projection)
            return first.End;

        if (GetProjection(second.Start, axis) == projection)
            return second.Start;

        if (GetProjection(second.End, axis) == projection)
            return second.End;

        throw new InvalidOperationException(
            "Collinear overlap endpoint could not be resolved.");
    }


    public bool Intersects(Segment3 other)
    {
        return Intersect(other, out _, out _) !=
               SegmentIntersectionType.None;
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
