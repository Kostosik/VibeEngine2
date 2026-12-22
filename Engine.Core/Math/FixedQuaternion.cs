
namespace Engine.Core.Math;

public readonly struct FixedQuaternion :
    IEquatable<FixedQuaternion>
{
    public FixedQuaternion(
        Fixed32 x,
        Fixed32 y,
        Fixed32 z,
        Fixed32 w)
    {
        X = x;
        Y = y;
        Z = z;
        W = w;
    }

    public Fixed32 X { get; }
    public Fixed32 Y { get; }
    public Fixed32 Z { get; }
    public Fixed32 W { get; }

    public static FixedQuaternion Identity =>
        new(
            Fixed32.Zero,
            Fixed32.Zero,
            Fixed32.Zero,
            Fixed32.One);

    public static FixedQuaternion operator -(
        FixedQuaternion value)
    {
        return new(
            -value.X,
            -value.Y,
            -value.Z,
            -value.W);
    }

    public static FixedQuaternion operator *(
        FixedQuaternion left,
        FixedQuaternion right)
    {
        return new FixedQuaternion(
            Fixed32.FromScaledProduct(
                (Int128)left.W.RawValue * right.X.RawValue +
                (Int128)left.X.RawValue * right.W.RawValue +
                (Int128)left.Y.RawValue * right.Z.RawValue -
                (Int128)left.Z.RawValue * right.Y.RawValue),

            Fixed32.FromScaledProduct(
                (Int128)left.W.RawValue * right.Y.RawValue -
                (Int128)left.X.RawValue * right.Z.RawValue +
                (Int128)left.Y.RawValue * right.W.RawValue +
                (Int128)left.Z.RawValue * right.X.RawValue),

            Fixed32.FromScaledProduct(
                (Int128)left.W.RawValue * right.Z.RawValue +
                (Int128)left.X.RawValue * right.Y.RawValue -
                (Int128)left.Y.RawValue * right.X.RawValue +
                (Int128)left.Z.RawValue * right.W.RawValue),

            Fixed32.FromScaledProduct(
                (Int128)left.W.RawValue * right.W.RawValue -
                (Int128)left.X.RawValue * right.X.RawValue -
                (Int128)left.Y.RawValue * right.Y.RawValue -
                (Int128)left.Z.RawValue * right.Z.RawValue));
    }

    public static FixedQuaternion operator *(
        FixedQuaternion value,
        Fixed32 scalar)
    {
        return new FixedQuaternion(
            value.X * scalar,
            value.Y * scalar,
            value.Z * scalar,
            value.W * scalar);
    }

    public static FixedQuaternion operator /(
        FixedQuaternion value,
        Fixed32 scalar)
    {
        return new FixedQuaternion(
            value.X / scalar,
            value.Y / scalar,
            value.Z / scalar,
            value.W / scalar);
    }

    public Fixed32 LengthSquared()
    {
        return Dot(this);
    }

    public Fixed32 Dot(FixedQuaternion other)
    {
        return Fixed32.FromScaledProduct(
            (Int128)X.RawValue * other.X.RawValue +
            (Int128)Y.RawValue * other.Y.RawValue +
            (Int128)Z.RawValue * other.Z.RawValue +
            (Int128)W.RawValue * other.W.RawValue);
    }

    public Fixed32 Length()
    {
        return Fixed32.SqrtSumSquares(X, Y, Z, W);
    }

    public FixedQuaternion Normalize()
    {
        var length =
            Fixed32.GetNormalizationLength(X, Y, Z, W);

        if (length == 0)
            return Identity;

        return new FixedQuaternion(
            Fixed32.NormalizeComponent(X, length),
            Fixed32.NormalizeComponent(Y, length),
            Fixed32.NormalizeComponent(Z, length),
            Fixed32.NormalizeComponent(W, length));
    }

    public FixedQuaternion Conjugate()
    {
        return new FixedQuaternion(-X, -Y, -Z, W);
    }

    public FixedQuaternion Inverse()
    {
        var squaredMagnitude =
            (Int128)X.RawValue * X.RawValue +
            (Int128)Y.RawValue * Y.RawValue +
            (Int128)Z.RawValue * Z.RawValue +
            (Int128)W.RawValue * W.RawValue;

        if (squaredMagnitude == 0)
            return Identity;

        return new FixedQuaternion(
            GetInverseComponent(X.RawValue, true, squaredMagnitude),
            GetInverseComponent(Y.RawValue, true, squaredMagnitude),
            GetInverseComponent(Z.RawValue, true, squaredMagnitude),
            GetInverseComponent(W.RawValue, false, squaredMagnitude));
    }

    private static Fixed32 GetInverseComponent(
        int componentRaw,
        bool negate,
        Int128 squaredMagnitude)
    {
        const long scaleSquared = 1L << 32;

        var component = (Int128)componentRaw;

        if (negate)
            component = -component;

        var numerator = component * scaleSquared;

        var quotient = numerator / squaredMagnitude;
        var remainder = numerator % squaredMagnitude;

        if (Int128.Abs(remainder) * 2 >= squaredMagnitude)
        {
            quotient += numerator < 0 ? -1 : 1;
        }

        return Fixed32.FromRaw(
            checked((int)quotient));
    }

    public FixedVector3 Transform(FixedVector3 vector)
    {
        // Оптимизированное вращение:
        // v' = v + w * t + cross(q.xyz, t)
        // t = 2 * cross(q.xyz, v)
        //
        // Quaternion должен быть нормализован.

        var q = new FixedVector3(X, Y, Z);

        var two = Fixed32.FromInt(2);
        var t = q.Cross(vector) * two;

        return vector +
               t * W +
               q.Cross(t);
    }

    public static FixedQuaternion CreateFromAxisAngle(
        FixedVector3 axis,
        Fixed32 angle)
    {
        var normalizedAxis = axis.Normalize();

        if (normalizedAxis == FixedVector3.Zero)
            return Identity;

        var halfAngle = angle / Fixed32.FromInt(2);

        var sine = Fixed32.Sin(halfAngle);
        var cosine = Fixed32.Cos(halfAngle);

        return new FixedQuaternion(
            normalizedAxis.X * sine,
            normalizedAxis.Y * sine,
            normalizedAxis.Z * sine,
            cosine).Normalize();
    }

    public bool Equals(FixedQuaternion other)
    {
        return X == other.X &&
               Y == other.Y &&
               Z == other.Z &&
               W == other.W;
    }

    public override bool Equals(object? obj)
    {
        return obj is FixedQuaternion other && Equals(other);
    }

    public override int GetHashCode()
    {
        return HashCode.Combine(X, Y, Z, W);
    }

    public static bool operator ==(
        FixedQuaternion left,
        FixedQuaternion right)
    {
        return left.Equals(right);
    }

    public static bool operator !=(
        FixedQuaternion left,
        FixedQuaternion right)
    {
        return !left.Equals(right);
    }
}
