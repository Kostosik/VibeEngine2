
namespace Engine.Core.Math;

public enum PlaneSide
{
    Negative,
    OnPlane,
    Positive
}

public readonly record struct Plane3
{
    public Plane3(Vector3 normal, double distance)
    {
        if (!normal.IsFinite)
            throw new ArgumentOutOfRangeException(nameof(normal));

        if (!double.IsFinite(distance))
            throw new ArgumentOutOfRangeException(nameof(distance));

        var maxComponent = System.Math.Max(
            System.Math.Abs((double)normal.X),
            System.Math.Max(
                System.Math.Abs((double)normal.Y),
                System.Math.Abs((double)normal.Z)));

        if (maxComponent == 0.0)
        {
            throw new ArgumentException(
                "Plane normal must not be zero.",
                nameof(normal));
        }

        // Стабильная нормализация без переполнения LengthSquared.
        var x = normal.X / maxComponent;
        var y = normal.Y / maxComponent;
        var z = normal.Z / maxComponent;

        var scaledLength = System.Math.Sqrt(
            x * x + y * y + z * z);

        var length = maxComponent * scaledLength;
        var normalizedDistance = distance / length;

        if (!double.IsFinite(normalizedDistance))
        {
            throw new ArgumentOutOfRangeException(
                nameof(distance),
                "Normalized plane distance must be finite.");
        }

        Normal = new Vector3(
            (float)(x / scaledLength),
            (float)(y / scaledLength),
            (float)(z / scaledLength));

        Distance = normalizedDistance;
    }

    public Vector3 Normal { get; }

    public double Distance { get; }

    public bool IsValid =>
        Normal.IsFinite &&
        (Normal.X != 0.0f ||
         Normal.Y != 0.0f ||
         Normal.Z != 0.0f) &&
        double.IsFinite(Distance);

    public static Plane3 FromPointNormal(
        Vector3 point,
        Vector3 normal)
    {
        if (!point.IsFinite)
            throw new ArgumentOutOfRangeException(nameof(point));

        var normalized = new Plane3(normal, 0.0);

        var distance =
            Dot(normalized.Normal, point);

        return new Plane3(
            normalized.Normal,
            distance);
    }

    public double SignedDistanceTo(Vector3 point)
    {
        if (!IsValid)
            throw new InvalidOperationException("Plane is not initialized.");

        if (!point.IsFinite)
            throw new ArgumentOutOfRangeException(nameof(point));

        return Dot(Normal, point) - Distance;
    }

    public PlaneSide GetSide(
        Vector3 point,
        double tolerance = 0.0)
    {
        if (!double.IsFinite(tolerance) || tolerance < 0.0)
            throw new ArgumentOutOfRangeException(nameof(tolerance));

        var distance = SignedDistanceTo(point);

        if (distance > tolerance)
            return PlaneSide.Positive;

        if (distance < -tolerance)
            return PlaneSide.Negative;

        return PlaneSide.OnPlane;
    }

    /// <summary>
    /// Returns the nearest non-negative intersection distance.
    /// Returns false for parallel or coplanar rays.
    /// </summary>
    public bool TryIntersect(
        Ray3 ray,
        out double distance)
    {
        distance = 0.0;

        if (!IsValid || !ray.IsValid)
            return false;

        var denominator = Dot(Normal, ray.Direction);

        // Parallel ray: there is no unique intersection.
        if (denominator == 0.0)
            return false;

        var numerator =
            Distance - Dot(Normal, ray.Origin);

        var result = numerator / denominator;

        if (!double.IsFinite(result) || result < 0.0)
            return false;

        distance = result;
        return true;
    }

    private static double Dot(Vector3 left, Vector3 right)
    {
        return
            (double)left.X * right.X +
            (double)left.Y * right.Y +
            (double)left.Z * right.Z;
    }
}
