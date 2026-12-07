namespace Engine.Core.Math;

public readonly record struct Triangle3
{
    public Triangle3(Vector3 a, Vector3 b, Vector3 c)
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

    public Vector3 A { get; }
    public Vector3 B { get; }
    public Vector3 C { get; }

    public bool IsValid =>
        A.IsFinite && B.IsFinite && C.IsFinite;

    public bool IsDegenerate =>
        !IsValid || GeometryPredicates.AreCollinear(A, B, C);

    public double Area
    {
        get
        {
            var normal = GetUnnormalizedNormal();

            return System.Math.Sqrt(
                normal.X * normal.X +
                normal.Y * normal.Y +
                normal.Z * normal.Z) * 0.5;
        }
    }

    public Vector3 Normal
    {
        get
        {
            var normal = GetUnnormalizedNormal();

            var maxComponent = System.Math.Max(
                System.Math.Abs(normal.X),
                System.Math.Max(
                    System.Math.Abs(normal.Y),
                    System.Math.Abs(normal.Z)));

            if (maxComponent == 0.0)
                return Vector3.Zero;

            var x = normal.X / maxComponent;
            var y = normal.Y / maxComponent;
            var z = normal.Z / maxComponent;

            var length = System.Math.Sqrt(x * x + y * y + z * z);

            return new Vector3(
                (float)(x / length),
                (float)(y / length),
                (float)(z / length));
        }
    }

    public Vector3 Centroid => new(
        (float)(((double)A.X + B.X + C.X) / 3.0),
        (float)(((double)A.Y + B.Y + C.Y) / 3.0),
        (float)(((double)A.Z + B.Z + C.Z) / 3.0));

    public Bounds3 GetBounds()
    {
        if (!IsValid)
            throw new InvalidOperationException("Triangle is not initialized.");

        return new Bounds3(
            Vector3.Min(A, Vector3.Min(B, C)),
            Vector3.Max(A, Vector3.Max(B, C)));
    }

    public bool Contains(Vector3 point)
    {
        if (!IsValid || !point.IsFinite)
            return false;

        return GeometryPredicates.IsPointOnTriangle(
            point, A, B, C);
    }

    /// <summary>
    /// Calculates barycentric coordinates of the orthogonal
    /// projection of the point onto the triangle plane.
    /// </summary>
    public bool TryGetBarycentricCoordinates(
        Vector3 point,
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

    public Vector3 ClosestPoint(Vector3 point)
    {
        if (!IsValid)
            throw new InvalidOperationException("Triangle is not initialized.");

        if (!point.IsFinite)
            throw new ArgumentOutOfRangeException(nameof(point));

        if (Contains(point))
            return point;

        if (!IsDegenerate &&
            GeometryPredicates.IsProjectionInsideTriangle(
                point, A, B, C) &&
            GeometryPredicates.TryGetBarycentricCoordinates(
                point, A, B, C,
                out var weightA,
                out var weightB,
                out var weightC))
        {
            return new Vector3(
                (float)(A.X * weightA + B.X * weightB + C.X * weightC),
                (float)(A.Y * weightA + B.Y * weightB + C.Y * weightC),
                (float)(A.Z * weightA + B.Z * weightB + C.Z * weightC));
        }

        var edgeAB = new Segment3(A, B);
        var edgeBC = new Segment3(B, C);
        var edgeCA = new Segment3(C, A);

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

    public double DistanceSquaredTo(Vector3 point)
    {
        return DistanceSquared(point, ClosestPoint(point));
    }

    public double DistanceTo(Vector3 point)
    {
        return System.Math.Sqrt(DistanceSquaredTo(point));
    }

    private (double X, double Y, double Z) GetUnnormalizedNormal()
    {
        var ux = (double)B.X - A.X;
        var uy = (double)B.Y - A.Y;
        var uz = (double)B.Z - A.Z;

        var vx = (double)C.X - A.X;
        var vy = (double)C.Y - A.Y;
        var vz = (double)C.Z - A.Z;

        return (
            uy * vz - uz * vy,
            uz * vx - ux * vz,
            ux * vy - uy * vx);
    }

    private static double DistanceSquared(
        Vector3 left,
        Vector3 right)
    {
        var dx = (double)left.X - right.X;
        var dy = (double)left.Y - right.Y;
        var dz = (double)left.Z - right.Z;

        return dx * dx + dy * dy + dz * dz;
    }
}