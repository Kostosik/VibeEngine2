
namespace Engine.Core.Math;

public readonly record struct Circle2
{
    public Circle2(Vector2 center, float radius)
    {
        if (!center.IsFinite)
            throw new ArgumentOutOfRangeException(nameof(center));

        if (!float.IsFinite(radius) || radius < 0)
            throw new ArgumentOutOfRangeException(nameof(radius));

        ValidateBounds(center.X, radius);
        ValidateBounds(center.Y, radius);

        Center = center;
        Radius = radius;
    }

    public Vector2 Center { get; }

    public float Radius { get; }

    public bool IsValid =>
        Center.IsFinite &&
        float.IsFinite(Radius) &&
        Radius >= 0;

    public bool Contains(Vector2 point)
    {
        if (!IsValid || !point.IsFinite)
            return false;

        var dx = (double)point.X - Center.X;
        var dy = (double)point.Y - Center.Y;

        return dx * dx + dy * dy <=
               (double)Radius * Radius;
    }

    public bool Contains(Circle2 other)
    {
        if (!IsValid || !other.IsValid || Radius < other.Radius)
            return false;

        var dx = (double)other.Center.X - Center.X;
        var dy = (double)other.Center.Y - Center.Y;
        var radiusDifference = (double)Radius - other.Radius;

        return dx * dx + dy * dy <=
               radiusDifference * radiusDifference;
    }

    public bool Intersects(Circle2 other)
    {
        if (!IsValid || !other.IsValid)
            return false;

        var dx = (double)other.Center.X - Center.X;
        var dy = (double)other.Center.Y - Center.Y;
        var radiusSum = (double)Radius + other.Radius;

        return dx * dx + dy * dy <= radiusSum * radiusSum;
    }

    /// <summary>
    /// Returns the closest point on or inside the circle.
    /// </summary>
    public Vector2 ClosestPoint(Vector2 point)
    {
        if (!IsValid)
            throw new InvalidOperationException("Circle is not initialized.");

        if (!point.IsFinite)
            throw new ArgumentOutOfRangeException(nameof(point));

        var dx = (double)point.X - Center.X;
        var dy = (double)point.Y - Center.Y;

        var distanceSquared = dx * dx + dy * dy;
        var radiusSquared = (double)Radius * Radius;

        if (distanceSquared <= radiusSquared ||
            distanceSquared == 0.0)
        {
            return point;
        }

        var scale = Radius / System.Math.Sqrt(distanceSquared);

        return new Vector2(
            (float)(Center.X + dx * scale),
            (float)(Center.Y + dy * scale));
    }

    public Bounds2 GetBounds()
    {
        if (!IsValid)
            throw new InvalidOperationException("Circle is not initialized.");

        return Bounds2.FromCenterAndExtents(
            Center,
            new Vector2(Radius, Radius));
    }

    private static void ValidateBounds(float center, float radius)
    {
        if ((double)center - radius < -float.MaxValue ||
            (double)center + radius > float.MaxValue)
        {
            throw new ArgumentOutOfRangeException(
                nameof(radius),
                "Circle bounds must be representable by finite coordinates.");
        }
    }
}
