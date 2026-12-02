
namespace Engine.Core.Math;

public readonly record struct Ray2
{
    public Ray2(Vector2 origin, Vector2 direction)
    {
        if (!origin.IsFinite)
            throw new ArgumentOutOfRangeException(nameof(origin));

        if (!direction.IsFinite)
            throw new ArgumentOutOfRangeException(nameof(direction));

        if (!direction.TryNormalize(out var normalized))
        {
            throw new ArgumentException(
                "Ray direction must not be zero.",
                nameof(direction));
        }

        Origin = origin;
        Direction = normalized;
    }

    public Vector2 Origin { get; }

    public Vector2 Direction { get; }

    public bool IsValid =>
        Origin.IsFinite &&
        Direction.IsFinite &&
        (Direction.X != 0.0f || Direction.Y != 0.0f);

    public Vector2 GetPoint(double distance)
    {
        if (!IsValid)
            throw new InvalidOperationException("Ray is not initialized.");

        if (!double.IsFinite(distance) || distance < 0.0)
            throw new ArgumentOutOfRangeException(nameof(distance));

        var result = new Vector2(
            (float)((double)Origin.X + Direction.X * distance),
            (float)((double)Origin.Y + Direction.Y * distance));

        if (!result.IsFinite)
        {
            throw new InvalidOperationException(
                "Ray point calculation produced non-finite coordinates.");
        }

        return result;
    }

    /// <summary>
    /// Returns the nearest non-negative intersection distance.
    /// Returns zero when the origin is inside the bounds.
    /// </summary>
    public bool TryIntersect(
        Bounds2 bounds,
        out double distance)
    {
        distance = 0.0;

        if (!IsValid)
            return false;

        var entry = 0.0;
        var exit = double.PositiveInfinity;

        if (!ClipAxis(
                Origin.X,
                Direction.X,
                bounds.Min.X,
                bounds.Max.X,
                ref entry,
                ref exit))
        {
            return false;
        }

        if (!ClipAxis(
                Origin.Y,
                Direction.Y,
                bounds.Min.Y,
                bounds.Max.Y,
                ref entry,
                ref exit))
        {
            return false;
        }

        distance = entry;
        return true;
    }


    /// <summary>
    /// Returns the nearest non-negative intersection distance.
    /// Returns zero when the origin is inside or on the circle.
    /// </summary>
    public bool TryIntersect(
        Circle2 circle,
        out double distance)
    {
        distance = 0.0;

        if (!IsValid || !circle.IsValid)
            return false;

        var mx = (double)Origin.X - circle.Center.X;
        var my = (double)Origin.Y - circle.Center.Y;

        var dx = (double)Direction.X;
        var dy = (double)Direction.Y;

        var a = dx * dx + dy * dy;
        var b = mx * dx + my * dy;
        var c = mx * mx + my * my -
                (double)circle.Radius * circle.Radius;

        if (c <= 0.0)
            return true;

        var discriminant = b * b - a * c;

        if (discriminant < 0.0)
            return false;

        var sqrt = System.Math.Sqrt(discriminant);

        // Stable quadratic solution.
        var q = -b - (b >= 0.0 ? sqrt : -sqrt);

        var first = q / a;
        var second = c / q;

        if (first > second)
            (first, second) = (second, first);

        if (second < 0.0)
            return false;

        distance = System.Math.Max(0.0, first);
        return true;
    }


    private static bool ClipAxis(
        float origin,
        float direction,
        float minimum,
        float maximum,
        ref double entry,
        ref double exit)
    {
        if (direction == 0.0f)
        {
            return origin >= minimum &&
                   origin <= maximum;
        }

        var first =
            ((double)minimum - origin) / direction;

        var second =
            ((double)maximum - origin) / direction;

        if (first > second)
            (first, second) = (second, first);

        entry = System.Math.Max(entry, first);
        exit = System.Math.Min(exit, second);

        return entry <= exit;
    }
}
