namespace Engine.Core.Math;

public readonly record struct Vector4(
    float X,
    float Y,
    float Z,
    float W)
{
    public static Vector4 Zero =>
        new(0.0f, 0.0f, 0.0f, 0.0f);

    public static Vector4 One =>
        new(1.0f, 1.0f, 1.0f, 1.0f);

    public static Vector4 UnitX =>
        new(1.0f, 0.0f, 0.0f, 0.0f);

    public static Vector4 UnitY =>
        new(0.0f, 1.0f, 0.0f, 0.0f);

    public static Vector4 UnitZ =>
        new(0.0f, 0.0f, 1.0f, 0.0f);

    public static Vector4 UnitW =>
        new(0.0f, 0.0f, 0.0f, 1.0f);

    public bool IsFinite =>
    float.IsFinite(X) &&
    float.IsFinite(Y) &&
    float.IsFinite(Z) &&
    float.IsFinite(W);

    public float LengthSquared()
    {
        return (float)(
            (double)X * X +
            (double)Y * Y +
            (double)Z * Z +
            (double)W * W);
    }

    public float Length()
    {
        return (float)System.Math.Sqrt(
            (double)X * X +
            (double)Y * Y +
            (double)Z * Z +
            (double)W * W);
    }

    public Vector4 Normalize()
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

    public bool TryNormalize(out Vector4 result)
    {
        result = Zero;

        if (!IsFinite)
            return false;

        var length = System.Math.Sqrt(
            (double)X * X +
            (double)Y * Y +
            (double)Z * Z +
            (double)W * W);

        if (length == 0.0)
            return false;

        result = new Vector4(
            (float)(X / length),
            (float)(Y / length),
            (float)(Z / length),
            (float)(W / length));

        return true;
    }

    public static float Dot(
        Vector4 left,
        Vector4 right)
    {
        return (float)(
            (double)left.X * right.X +
            (double)left.Y * right.Y +
            (double)left.Z * right.Z +
            (double)left.W * right.W);
    }

    public static float DistanceSquared(
        Vector4 left,
        Vector4 right)
    {
        var dx = (double)right.X - left.X;
        var dy = (double)right.Y - left.Y;
        var dz = (double)right.Z - left.Z;
        var dw = (double)right.W - left.W;

        return (float)(
            dx * dx +
            dy * dy +
            dz * dz +
            dw * dw);
    }

    public static float Distance(
        Vector4 left,
        Vector4 right)
    {
        var dx = (double)right.X - left.X;
        var dy = (double)right.Y - left.Y;
        var dz = (double)right.Z - left.Z;
        var dw = (double)right.W - left.W;

        return (float)System.Math.Sqrt(
            dx * dx +
            dy * dy +
            dz * dz +
            dw * dw);
    }

    public static Vector4 Lerp(
        Vector4 start,
        Vector4 end,
        float amount)
    {
        return new Vector4(
            (float)((double)start.X +
                ((double)end.X - start.X) * amount),

            (float)((double)start.Y +
                ((double)end.Y - start.Y) * amount),

            (float)((double)start.Z +
                ((double)end.Z - start.Z) * amount),

            (float)((double)start.W +
                ((double)end.W - start.W) * amount));
    }

    public static Vector4 Min(Vector4 left, Vector4 right)
    {
        return new Vector4(
            MathF.Min(left.X, right.X),
            MathF.Min(left.Y, right.Y),
            MathF.Min(left.Z, right.Z),
            MathF.Min(left.W, right.W));
    }

    public static Vector4 Max(Vector4 left, Vector4 right)
    {
        return new Vector4(
            MathF.Max(left.X, right.X),
            MathF.Max(left.Y, right.Y),
            MathF.Max(left.Z, right.Z),
            MathF.Max(left.W, right.W));
    }

    public static Vector4 Clamp(
        Vector4 value,
        Vector4 min,
        Vector4 max)
    {
        if (min.X > max.X ||
            min.Y > max.Y ||
            min.Z > max.Z ||
            min.W > max.W)
        {
            throw new ArgumentException(
                "Minimum components cannot exceed maximum components.");
        }

        return new Vector4(
            System.Math.Clamp(value.X, min.X, max.X),
            System.Math.Clamp(value.Y, min.Y, max.Y),
            System.Math.Clamp(value.Z, min.Z, max.Z),
            System.Math.Clamp(value.W, min.W, max.W));
    }

    public static Vector4 MultiplyComponents(
        Vector4 left,
        Vector4 right)
    {
        return new Vector4(
            left.X * right.X,
            left.Y * right.Y,
            left.Z * right.Z,
            left.W * right.W);
    }

    public static Vector4 DivideComponents(
        Vector4 left,
        Vector4 right)
    {
        if (right.X == 0 ||
            right.Y == 0 ||
            right.Z == 0 ||
            right.W == 0)
        {
            throw new DivideByZeroException();
        }

        return new Vector4(
            left.X / right.X,
            left.Y / right.Y,
            left.Z / right.Z,
            left.W / right.W);
    }

    public static Vector4 operator +(
        Vector4 left,
        Vector4 right)
    {
        return new Vector4(
            left.X + right.X,
            left.Y + right.Y,
            left.Z + right.Z,
            left.W + right.W);
    }

    public static Vector4 operator -(
        Vector4 left,
        Vector4 right)
    {
        return new Vector4(
            left.X - right.X,
            left.Y - right.Y,
            left.Z - right.Z,
            left.W - right.W);
    }

    public static Vector4 operator -(
        Vector4 value)
    {
        return new Vector4(
            -value.X,
            -value.Y,
            -value.Z,
            -value.W);
    }

    public static Vector4 operator *(
        Vector4 value,
        float scalar)
    {
        return new Vector4(
            value.X * scalar,
            value.Y * scalar,
            value.Z * scalar,
            value.W * scalar);
    }

    public static Vector4 operator *(
        float scalar,
        Vector4 value)
    {
        return value * scalar;
    }

    public static Vector4 operator /(
        Vector4 value,
        float scalar)
    {
        if (scalar == 0.0f)
            throw new DivideByZeroException();

        return new Vector4(
            value.X / scalar,
            value.Y / scalar,
            value.Z / scalar,
            value.W / scalar);
    }

    public static Vector4 operator *(
    Vector4 left,
    Vector4 right)
    {
        return MultiplyComponents(left, right);
    }
}