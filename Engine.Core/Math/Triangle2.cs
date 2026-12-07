namespace Engine.Core.Math;

public readonly record struct Triangle2
{
    public Triangle2(Vector2 a, Vector2 b, Vector2 c)
    {
        if (!a.IsFinite)
            throw new ArgumentOutOfRangeException(nameof(a));

        if (!b.IsFinite)
            throw new ArgumentOutOfRangeException(nameof(b));

        if (!c.IsFinite)
            throw new ArgumentOutOfRangeException(nameof(c));

        A = a;
        B = b;
        C = c;
    }

    public Vector2 A { get; }
    public Vector2 B { get; }
    public Vector2 C { get; }

    public bool IsValid =>
        A.IsFinite && B.IsFinite && C.IsFinite;

    public bool IsDegenerate =>
        !IsValid || GeometryPredicates.Orient2D(A, B, C) == 0;

    public double SignedArea =>
        GeometryPredicates.GetSignedArea2D(A, B, C);

    public double Area =>
        System.Math.Abs(SignedArea);

    public Vector2 Centroid => new(
        (float)(((double)A.X + B.X + C.X) / 3.0),
        (float)(((double)A.Y + B.Y + C.Y) / 3.0));

    public Bounds2 GetBounds()
    {
        if (!IsValid)
            throw new InvalidOperationException("Triangle is not initialized.");

        return new Bounds2(
            Vector2.Min(A, Vector2.Min(B, C)),
            Vector2.Max(A, Vector2.Max(B, C)));
    }

    public bool Contains(Vector2 point)
    {
        if (!IsValid || !point.IsFinite)
            return false;

        var orientation = GeometryPredicates.Orient2D(A, B, C);

        if (orientation == 0)
        {
            return
                GeometryPredicates.IsPointOnSegment(point, A, B) ||
                GeometryPredicates.IsPointOnSegment(point, B, C) ||
                GeometryPredicates.IsPointOnSegment(point, C, A);
        }

        var ab = GeometryPredicates.Orient2D(A, B, point);
        var bc = GeometryPredicates.Orient2D(B, C, point);
        var ca = GeometryPredicates.Orient2D(C, A, point);

        return orientation > 0
            ? ab >= 0 && bc >= 0 && ca >= 0
            : ab <= 0 && bc <= 0 && ca <= 0;
    }

    public bool TryGetBarycentricCoordinates(
        Vector2 point,
        out Vector3 coordinates)
    {
        coordinates = Vector3.Zero;

        if (!IsValid || !point.IsFinite)
            return false;

        if (!GeometryPredicates.TryGetBarycentricCoordinates(
                point, A, B, C,
                out var weightA,
                out var weightB,
                out var weightC))
        {
            return false;
        }

        var result = new Vector3(
            (float)weightA,
            (float)weightB,
            (float)weightC);

        if (!result.IsFinite)
            return false;

        coordinates = result;
        return true;
    }

    public Vector2 ClosestPoint(Vector2 point)
    {
        if (!IsValid)
            throw new InvalidOperationException("Triangle is not initialized.");

        if (!point.IsFinite)
            throw new ArgumentOutOfRangeException(nameof(point));

        if (Contains(point))
            return point;

        var edgeAB = new Segment2(A, B);
        var edgeBC = new Segment2(B, C);
        var edgeCA = new Segment2(C, A);

        var bestPoint = edgeAB.ClosestPoint(point);
        var bestDistance = DistanceSquared(point, bestPoint);

        var candidate = edgeBC.ClosestPoint(point);
        var candidateDistance = DistanceSquared(point, candidate);

        if (candidateDistance < bestDistance)
        {
            bestPoint = candidate;
            bestDistance = candidateDistance;
        }

        candidate = edgeCA.ClosestPoint(point);
        candidateDistance = DistanceSquared(point, candidate);

        if (candidateDistance < bestDistance)
            bestPoint = candidate;

        return bestPoint;
    }

    public double DistanceSquaredTo(Vector2 point)
    {
        var closest = ClosestPoint(point);
        return DistanceSquared(point, closest);
    }

    public double DistanceTo(Vector2 point)
    {
        return System.Math.Sqrt(DistanceSquaredTo(point));
    }

    private static double DistanceSquared(
        Vector2 left,
        Vector2 right)
    {
        var dx = (double)left.X - right.X;
        var dy = (double)left.Y - right.Y;

        return dx * dx + dy * dy;
    }
}