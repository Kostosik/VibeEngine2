
namespace Engine.Core.Math;

public readonly record struct Vector3(
    float X,
    float Y,
    float Z)
{
    public static Vector3 Zero =>
        new(0.0f, 0.0f, 0.0f);

    public static Vector3 One =>
        new(1.0f, 1.0f, 1.0f);

    public static Vector3 UnitX =>
        new(1.0f, 0.0f, 0.0f);

    public static Vector3 UnitY =>
        new(0.0f, 1.0f, 0.0f);

    public static Vector3 UnitZ =>
        new(0.0f, 0.0f, 1.0f);

    public bool IsFinite =>
    float.IsFinite(X) &&
    float.IsFinite(Y) &&
    float.IsFinite(Z);

    public float LengthSquared()
    {
        return (float)(
            (double)X * X +
            (double)Y * Y +
            (double)Z * Z);
    }

    public float Length()
    {
        return (float)System.Math.Sqrt(
            (double)X * X +
            (double)Y * Y +
            (double)Z * Z);
    }

    public Vector3 Normalize()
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

    public bool TryNormalize(out Vector3 result)
    {
        result = Zero;

        if (!IsFinite)
            return false;

        var length = System.Math.Sqrt(
            (double)X * X +
            (double)Y * Y +
            (double)Z * Z);

        if (length == 0.0)
            return false;

        result = new Vector3(
            (float)(X / length),
            (float)(Y / length),
            (float)(Z / length));

        return true;
    }

    public static float Dot(
        Vector3 left,
        Vector3 right)
    {
        return (float)(
            (double)left.X * right.X +
            (double)left.Y * right.Y +
            (double)left.Z * right.Z);
    }

    public static Vector3 Cross(
        Vector3 left,
        Vector3 right)
    {
        return new Vector3(
            (float)((double)left.Y * right.Z -
                    (double)left.Z * right.Y),

            (float)((double)left.Z * right.X -
                    (double)left.X * right.Z),

            (float)((double)left.X * right.Y -
                    (double)left.Y * right.X));
    }

    public static float DistanceSquared(
        Vector3 left,
        Vector3 right)
    {
        var dx = (double)right.X - left.X;
        var dy = (double)right.Y - left.Y;
        var dz = (double)right.Z - left.Z;

        return (float)(
            dx * dx +
            dy * dy +
            dz * dz);
    }

    public static float Distance(
        Vector3 left,
        Vector3 right)
    {
        var dx = (double)right.X - left.X;
        var dy = (double)right.Y - left.Y;
        var dz = (double)right.Z - left.Z;

        return (float)System.Math.Sqrt(
            dx * dx +
            dy * dy +
            dz * dz);
    }

    public static Vector3 Lerp(
        Vector3 start,
        Vector3 end,
        float amount)
    {
        return new Vector3(
            (float)((double)start.X +
                ((double)end.X - start.X) * amount),

            (float)((double)start.Y +
                ((double)end.Y - start.Y) * amount),

            (float)((double)start.Z +
                ((double)end.Z - start.Z) * amount));
    }

    public static Vector3 Min(Vector3 left, Vector3 right)
    {
        return new Vector3(
            MathF.Min(left.X, right.X),
            MathF.Min(left.Y, right.Y),
            MathF.Min(left.Z, right.Z));
    }

    public static Vector3 Max(Vector3 left, Vector3 right)
    {
        return new Vector3(
            MathF.Max(left.X, right.X),
            MathF.Max(left.Y, right.Y),
            MathF.Max(left.Z, right.Z));
    }

    public static Vector3 Clamp(
        Vector3 value,
        Vector3 min,
        Vector3 max)
    {
        if (min.X > max.X ||
            min.Y > max.Y ||
            min.Z > max.Z)
        {
            throw new ArgumentException(
                "Minimum components cannot exceed maximum components.");
        }

        return new Vector3(
            System.Math.Clamp(value.X, min.X, max.X),
            System.Math.Clamp(value.Y, min.Y, max.Y),
            System.Math.Clamp(value.Z, min.Z, max.Z));
    }

    public static Vector3 MultiplyComponents(
        Vector3 left,
        Vector3 right)
    {
        return new Vector3(
            left.X * right.X,
            left.Y * right.Y,
            left.Z * right.Z);
    }

    public static Vector3 DivideComponents(
        Vector3 left,
        Vector3 right)
    {
        if (right.X == 0 ||
            right.Y == 0 ||
            right.Z == 0)
        {
            throw new DivideByZeroException();
        }

        return new Vector3(
            left.X / right.X,
            left.Y / right.Y,
            left.Z / right.Z);
    }

    public static Vector3 operator +(
        Vector3 left,
        Vector3 right)
    {
        return new Vector3(
            left.X + right.X,
            left.Y + right.Y,
            left.Z + right.Z);
    }

    public static Vector3 operator -(
        Vector3 left,
        Vector3 right)
    {
        return new Vector3(
            left.X - right.X,
            left.Y - right.Y,
            left.Z - right.Z);
    }

    public static Vector3 operator -(
        Vector3 value)
    {
        return new Vector3(
            -value.X,
            -value.Y,
            -value.Z);
    }

    public static Vector3 operator *(
        Vector3 value,
        float scalar)
    {
        return new Vector3(
            value.X * scalar,
            value.Y * scalar,
            value.Z * scalar);
    }

    public static Vector3 operator *(
    Vector3 left,
    Vector3 right)
    {
        return MultiplyComponents(left, right);
    }

    public static Vector3 operator *(
        float scalar,
        Vector3 value)
    {
        return value * scalar;
    }

    public static Vector3 operator /(
        Vector3 value,
        float scalar)
    {
        if (scalar == 0.0f)
        {
            throw new DivideByZeroException();
        }

        return new Vector3(
            value.X / scalar,
            value.Y / scalar,
            value.Z / scalar);
    }
}
