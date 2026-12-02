
namespace Engine.Core.Math;

public readonly record struct Sphere3
{
    public Sphere3(Vector3 center, float radius)
    {
        if (!center.IsFinite)
            throw new ArgumentOutOfRangeException(nameof(center));

        if (!float.IsFinite(radius) || radius < 0)
            throw new ArgumentOutOfRangeException(nameof(radius));

        ValidateBounds(center.X, radius);
        ValidateBounds(center.Y, radius);
        ValidateBounds(center.Z, radius);

        Center = center;
        Radius = radius;
    }

    public Vector3 Center { get; }

    public float Radius { get; }

    public bool IsValid =>
        Center.IsFinite &&
        float.IsFinite(Radius) &&
        Radius >= 0;

    public bool Contains(Vector3 point)
    {
        if (!IsValid || !point.IsFinite)
            return false;

        var dx = (double)point.X - Center.X;
        var dy = (double)point.Y - Center.Y;
        var dz = (double)point.Z - Center.Z;

        return
            dx * dx + dy * dy + dz * dz <=
            (double)Radius * Radius;
    }

    public bool Contains(Sphere3 other)
    {
        if (!IsValid || !other.IsValid || Radius < other.Radius)
            return false;

        var dx = (double)other.Center.X - Center.X;
        var dy = (double)other.Center.Y - Center.Y;
        var dz = (double)other.Center.Z - Center.Z;
        var radiusDifference = (double)Radius - other.Radius;

        return
            dx * dx + dy * dy + dz * dz <=
            radiusDifference * radiusDifference;
    }

    public bool Intersects(Sphere3 other)
    {
        if (!IsValid || !other.IsValid)
            return false;

        var dx = (double)other.Center.X - Center.X;
        var dy = (double)other.Center.Y - Center.Y;
        var dz = (double)other.Center.Z - Center.Z;
        var radiusSum = (double)Radius + other.Radius;

        return
            dx * dx + dy * dy + dz * dz <=
            radiusSum * radiusSum;
    }

    /// <summary>
    /// Returns the closest point on or inside the sphere.
    /// </summary>
    public Vector3 ClosestPoint(Vector3 point)
    {
        if (!IsValid)
            throw new InvalidOperationException("Sphere is not initialized.");

        if (!point.IsFinite)
            throw new ArgumentOutOfRangeException(nameof(point));

        var dx = (double)point.X - Center.X;
        var dy = (double)point.Y - Center.Y;
        var dz = (double)point.Z - Center.Z;

        var distanceSquared = dx * dx + dy * dy + dz * dz;
        var radiusSquared = (double)Radius * Radius;

        if (distanceSquared <= radiusSquared ||
            distanceSquared == 0.0)
        {
            return point;
        }

        var scale = Radius / System.Math.Sqrt(distanceSquared);

        return new Vector3(
            (float)(Center.X + dx * scale),
            (float)(Center.Y + dy * scale),
            (float)(Center.Z + dz * scale));
    }

    public Bounds3 GetBounds()
    {
        if (!IsValid)
            throw new InvalidOperationException("Sphere is not initialized.");

        return Bounds3.FromCenterAndExtents(
            Center,
            new Vector3(Radius, Radius, Radius));
    }

    private static void ValidateBounds(float center, float radius)
    {
        if ((double)center - radius < -float.MaxValue ||
            (double)center + radius > float.MaxValue)
        {
            throw new ArgumentOutOfRangeException(
                nameof(radius),
                "Sphere bounds must be representable by finite coordinates.");
        }
    }
}
