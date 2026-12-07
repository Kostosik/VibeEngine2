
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
    /// Gets the closest points between this segment and another segment.
    /// For intersecting segments, both points are the intersection point.
    /// For overlapping segments, both points are the start of the overlap.
    /// </summary>
    public void GetClosestPoints(
        Segment2 other,
        out Vector2 pointOnThis,
        out Vector2 pointOnOther)
    {
        _ = GetClosestPair(
            other,
            out pointOnThis,
            out pointOnOther);
    }

    public double DistanceSquaredTo(Segment2 other)
    {
        return GetClosestPair(
            other,
            out _,
            out _);
    }

    public double DistanceTo(Segment2 other)
    {
        return System.Math.Sqrt(DistanceSquaredTo(other));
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

        if (IsDegenerate)
        {
            if (!GeometryPredicates.IsPointOnSegment(
                    Start, other.Start, other.End))
            {
                return SegmentIntersectionType.None;
            }

            point = Start;
            return SegmentIntersectionType.Point;
        }

        if (other.IsDegenerate)
        {
            if (!GeometryPredicates.IsPointOnSegment(
                    other.Start, Start, End))
            {
                return SegmentIntersectionType.None;
            }

            point = other.Start;
            return SegmentIntersectionType.Point;
        }

        var firstOrientation = GeometryPredicates.Orient2D(
            Start, End, other.Start);

        var secondOrientation = GeometryPredicates.Orient2D(
            Start, End, other.End);

        var thirdOrientation = GeometryPredicates.Orient2D(
            other.Start, other.End, Start);

        var fourthOrientation = GeometryPredicates.Orient2D(
            other.Start, other.End, End);

        // Collinear segments.
        if (firstOrientation == 0 && secondOrientation == 0)
        {
            return IntersectCollinear(
                other,
                out point,
                out overlap);
        }

        // Shared endpoints.
        if (firstOrientation == 0 &&
            GeometryPredicates.IsPointOnSegment(
                other.Start, Start, End))
        {
            point = other.Start;
            return SegmentIntersectionType.Point;
        }

        if (secondOrientation == 0 &&
            GeometryPredicates.IsPointOnSegment(
                other.End, Start, End))
        {
            point = other.End;
            return SegmentIntersectionType.Point;
        }

        if (thirdOrientation == 0 &&
            GeometryPredicates.IsPointOnSegment(
                Start, other.Start, other.End))
        {
            point = Start;
            return SegmentIntersectionType.Point;
        }

        if (fourthOrientation == 0 &&
            GeometryPredicates.IsPointOnSegment(
                End, other.Start, other.End))
        {
            point = End;
            return SegmentIntersectionType.Point;
        }

        var firstCrosses =
            (firstOrientation < 0 && secondOrientation > 0) ||
            (firstOrientation > 0 && secondOrientation < 0);

        var secondCrosses =
            (thirdOrientation < 0 && fourthOrientation > 0) ||
            (thirdOrientation > 0 && fourthOrientation < 0);

        if (!firstCrosses || !secondCrosses)
            return SegmentIntersectionType.None;

        if (!GeometryPredicates.TryGetSegmentIntersectionParameters(
                this, other, out var firstAmount, out _))
        {
            return SegmentIntersectionType.None;
        }

        point = GetPoint(firstAmount);
        return SegmentIntersectionType.Point;
    }

    private SegmentIntersectionType IntersectCollinear(
        Segment2 other,
        out Vector2 point,
        out Segment2 overlap)
    {
        point = default;
        overlap = default;

        var dx = System.Math.Abs((double)End.X - Start.X);
        var dy = System.Math.Abs((double)End.Y - Start.Y);
        var useX = dx >= dy;

        var firstStart = GetProjection(Start, useX);
        var firstEnd = GetProjection(End, useX);
        var secondStart = GetProjection(other.Start, useX);
        var secondEnd = GetProjection(other.End, useX);

        var minimum = System.Math.Max(
            System.Math.Min(firstStart, firstEnd),
            System.Math.Min(secondStart, secondEnd));

        var maximum = System.Math.Min(
            System.Math.Max(firstStart, firstEnd),
            System.Math.Max(secondStart, secondEnd));

        if (minimum > maximum)
            return SegmentIntersectionType.None;

        var minimumPoint = GetEndpointAtProjection(
            this, other, useX, minimum);

        if (minimum == maximum)
        {
            point = minimumPoint;
            return SegmentIntersectionType.Point;
        }

        var maximumPoint = GetEndpointAtProjection(
            this, other, useX, maximum);

        overlap = firstStart < firstEnd
            ? new Segment2(minimumPoint, maximumPoint)
            : new Segment2(maximumPoint, minimumPoint);

        return SegmentIntersectionType.Overlap;
    }

    private static float GetProjection(Vector2 point, bool useX)
    {
        return useX ? point.X : point.Y;
    }

    private static Vector2 GetEndpointAtProjection(
        Segment2 first,
        Segment2 second,
        bool useX,
        float projection)
    {
        if (GetProjection(first.Start, useX) == projection)
            return first.Start;

        if (GetProjection(first.End, useX) == projection)
            return first.End;

        if (GetProjection(second.Start, useX) == projection)
            return second.Start;

        if (GetProjection(second.End, useX) == projection)
            return second.End;

        throw new InvalidOperationException(
            "Collinear overlap endpoint could not be resolved.");
    }


    public bool Intersects(Segment2 other)
    {
        return Intersect(other, out _, out _) !=
               SegmentIntersectionType.None;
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

    private double GetClosestPair(
    Segment2 other,
    out Vector2 pointOnThis,
    out Vector2 pointOnOther)
    {
        // Handle intersections and collinear overlaps first.
        var intersectionType = Intersect(
            other,
            out var intersectionPoint,
            out var overlap);

        if (intersectionType == SegmentIntersectionType.Point)
        {
            pointOnThis = intersectionPoint;
            pointOnOther = intersectionPoint;
            return 0.0;
        }

        if (intersectionType == SegmentIntersectionType.Overlap)
        {
            pointOnThis = overlap.Start;
            pointOnOther = overlap.Start;
            return 0.0;
        }

        var bestDistanceSquared = double.PositiveInfinity;
        var bestThisAmount = 0.0;
        var bestOtherAmount = 0.0;

        // First segment endpoints projected onto the second segment.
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

        // Second segment endpoints projected onto the first segment.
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

        pointOnThis = GetPoint(bestThisAmount);
        pointOnOther = other.GetPoint(bestOtherAmount);

        return bestDistanceSquared;
    }

    private void ConsiderClosestCandidate(
        Segment2 other,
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
        Segment2 other,
        double thisAmount,
        double otherAmount)
    {
        var thisX = (double)Start.X +
                    ((double)End.X - Start.X) * thisAmount;

        var thisY = (double)Start.Y +
                    ((double)End.Y - Start.Y) * thisAmount;

        var otherX = (double)other.Start.X +
                     ((double)other.End.X - other.Start.X) * otherAmount;

        var otherY = (double)other.Start.Y +
                     ((double)other.End.Y - other.Start.Y) * otherAmount;

        var dx = thisX - otherX;
        var dy = thisY - otherY;

        return dx * dx + dy * dy;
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
