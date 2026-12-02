
namespace Engine.Core.Math;

public readonly record struct Vector2(
    float X,
    float Y)
{
    public static Vector2 Zero =>
        new(0.0f, 0.0f);

    public static Vector2 One =>
        new(1.0f, 1.0f);

    public static Vector2 UnitX =>
        new(1.0f, 0.0f);

    public static Vector2 UnitY =>
        new(0.0f, 1.0f);

    public bool IsFinite =>
        float.IsFinite(X) &&
        float.IsFinite(Y);

    public float LengthSquared()
    {
        return (float)(
            (double)X * X +
            (double)Y * Y);
    }

    public float Length()
    {
        return (float)System.Math.Sqrt(
            (double)X * X +
            (double)Y * Y);
    }

    public Vector2 Normalize()
    {
        if (TryNormalize(out var normalized))
            return normalized;

        if (!IsFinite)
        {
            throw new InvalidOperationException(
                "Cannot normalize a non-finite vector.");
        }

        return Zero;
    }

    public bool TryNormalize(out Vector2 result)
    {
        result = Zero;

        if (!IsFinite)
            return false;

        var length = System.Math.Sqrt(
            (double)X * X +
            (double)Y * Y);

        if (length == 0.0)
            return false;

        result = new Vector2(
            (float)(X / length),
            (float)(Y / length));

        return true;
    }

    public static float Dot(Vector2 left, Vector2 right)
    {
        return (float)(
            (double)left.X * right.X +
            (double)left.Y * right.Y);
    }

    public static float Cross(Vector2 left, Vector2 right)
    {
        return (float)(
            (double)left.X * right.Y -
            (double)left.Y * right.X);
    }

    public static float DistanceSquared(
        Vector2 left,
        Vector2 right)
    {
        var dx = (double)right.X - left.X;
        var dy = (double)right.Y - left.Y;

        return (float)(dx * dx + dy * dy);
    }

    public static float Distance(
        Vector2 left,
        Vector2 right)
    {
        var dx = (double)right.X - left.X;
        var dy = (double)right.Y - left.Y;

        return (float)System.Math.Sqrt(
            dx * dx + dy * dy);
    }

    /// <summary>
    /// Linear interpolation.
    /// Amount is not clamped to [0, 1].
    /// </summary>
    public static Vector2 Lerp(
        Vector2 start,
        Vector2 end,
        float amount)
    {
        return new Vector2(
            (float)((double)start.X +
                ((double)end.X - start.X) * amount),

            (float)((double)start.Y +
                ((double)end.Y - start.Y) * amount));
    }

    public static Vector2 Min(
        Vector2 left,
        Vector2 right)
    {
        return new Vector2(
            MathF.Min(left.X, right.X),
            MathF.Min(left.Y, right.Y));
    }

    public static Vector2 Max(
        Vector2 left,
        Vector2 right)
    {
        return new Vector2(
            MathF.Max(left.X, right.X),
            MathF.Max(left.Y, right.Y));
    }

    public static Vector2 Clamp(
        Vector2 value,
        Vector2 min,
        Vector2 max)
    {
        if (min.X > max.X || min.Y > max.Y)
        {
            throw new ArgumentException(
                "Minimum components cannot exceed maximum components.");
        }

        return new Vector2(
            System.Math.Clamp(value.X, min.X, max.X),
            System.Math.Clamp(value.Y, min.Y, max.Y));
    }

    public static Vector2 MultiplyComponents(
        Vector2 left,
        Vector2 right)
    {
        return new Vector2(
            left.X * right.X,
            left.Y * right.Y);
    }

    public static Vector2 DivideComponents(
        Vector2 left,
        Vector2 right)
    {
        if (right.X == 0.0f || right.Y == 0.0f)
            throw new DivideByZeroException();

        return new Vector2(
            left.X / right.X,
            left.Y / right.Y);
    }

    /// <summary>
    /// Returns a vector rotated 90 degrees counter-clockwise.
    /// </summary>
    public Vector2 Perpendicular()
    {
        return new Vector2(-Y, X);
    }

    /// <summary>
    /// Rotates the vector counter-clockwise.
    /// Angle is specified in radians.
    /// </summary>
    public Vector2 Rotated(float radians)
    {
        var cosine = MathF.Cos(radians);
        var sine = MathF.Sin(radians);

        return new Vector2(
            X * cosine - Y * sine,
            X * sine + Y * cosine);
    }

    public static Vector2 operator +(
        Vector2 left,
        Vector2 right)
    {
        return new Vector2(
            left.X + right.X,
            left.Y + right.Y);
    }

    public static Vector2 operator -(
        Vector2 left,
        Vector2 right)
    {
        return new Vector2(
            left.X - right.X,
            left.Y - right.Y);
    }

    public static Vector2 operator -(
        Vector2 value)
    {
        return new Vector2(
            -value.X,
            -value.Y);
    }

    public static Vector2 operator *(
        Vector2 value,
        float scalar)
    {
        return new Vector2(
            value.X * scalar,
            value.Y * scalar);
    }

    public static Vector2 operator *(
        float scalar,
        Vector2 value)
    {
        return value * scalar;
    }

    public static Vector2 operator /(
        Vector2 value,
        float scalar)
    {
        if (scalar == 0.0f)
            throw new DivideByZeroException();

        return new Vector2(
            value.X / scalar,
            value.Y / scalar);
    }

    public static Vector2 operator *(
    Vector2 left,
    Vector2 right)
    {
        return MultiplyComponents(left, right);
    }
}
