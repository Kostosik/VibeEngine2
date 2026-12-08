
namespace Engine.Core.Math;

public readonly record struct Matrix3x2(
    float M11,
    float M12,
    float M21,
    float M22,
    float M31,
    float M32)
{
    private double DeterminantDouble =>
    (double)M11 * M22 - (double)M12 * M21;

    public float Determinant => (float)DeterminantDouble;

    public static Matrix3x2 Identity =>
        new(
            1, 0,
            0, 1,
            0, 0);

    public bool IsIdentity => this == Identity;

    public bool IsFinite =>
        float.IsFinite(M11) &&
        float.IsFinite(M12) &&
        float.IsFinite(M21) &&
        float.IsFinite(M22) &&
        float.IsFinite(M31) &&
        float.IsFinite(M32);

    public Vector2 Translation =>
        new(M31, M32);

    public static Matrix3x2 CreateTranslation(
        Vector2 position)
    {
        return new Matrix3x2(
            1, 0,
            0, 1,
            position.X, position.Y);
    }

    public static Matrix3x2 CreateScale(Vector2 scale)
    {
        return new Matrix3x2(
            scale.X, 0,
            0, scale.Y,
            0, 0);
    }

    public static Matrix3x2 CreateScale(float scale)
    {
        return CreateScale(new Vector2(scale, scale));
    }

    /// <summary>
    /// Creates a counter-clockwise rotation matrix.
    /// Angle is specified in radians.
    /// Uses row-vector convention.
    /// </summary>
    public static Matrix3x2 CreateRotation(float radians)
    {
        if (!float.IsFinite(radians))
        {
            throw new ArgumentOutOfRangeException(
                nameof(radians),
                "Rotation angle must be finite.");
        }

        var cosine = MathF.Cos(radians);
        var sine = MathF.Sin(radians);

        return new Matrix3x2(
            cosine, sine,
            -sine, cosine,
            0, 0);
    }

    public Vector2 TransformPoint(Vector2 point)
    {
        var x =
            (double)point.X * M11 +
            (double)point.Y * M21 +
            M31;

        var y =
            (double)point.X * M12 +
            (double)point.Y * M22 +
            M32;

        var result = new Vector2(
            (float)x,
            (float)y);

        if (!result.IsFinite)
        {
            throw new InvalidOperationException(
                "Point transformation produced non-finite coordinates.");
        }

        return result;
    }

    public Vector2 TransformDirection(Vector2 direction)
    {
        var x =
            (double)direction.X * M11 +
            (double)direction.Y * M21;

        var y =
            (double)direction.X * M12 +
            (double)direction.Y * M22;

        var result = new Vector2(
            (float)x,
            (float)y);

        if (!result.IsFinite)
        {
            throw new InvalidOperationException(
                "Direction transformation produced non-finite coordinates.");
        }

        return result;
    }

    /// <summary>
    /// Attempts to calculate the inverse matrix.
    /// Returns false for singular or non-finite results.
    /// </summary>
    public bool TryInvert(out Matrix3x2 inverse)
    {
        inverse = default;

        if (!IsFinite)
            return false;

        var determinant = DeterminantDouble;

        if (!double.IsFinite(determinant) || determinant == 0.0)
            return false;

        var inverseDeterminant = 1.0 / determinant;

        var m11 = M22 * inverseDeterminant;
        var m12 = -M12 * inverseDeterminant;
        var m21 = -M21 * inverseDeterminant;
        var m22 = M11 * inverseDeterminant;

        var m31 = -((double)M31 * m11 + (double)M32 * m21);
        var m32 = -((double)M31 * m12 + (double)M32 * m22);

        var result = new Matrix3x2(
            (float)m11, (float)m12,
            (float)m21, (float)m22,
            (float)m31, (float)m32);

        if (!result.IsFinite)
            return false;

        inverse = result;
        return true;
    }

    public static Matrix3x2 operator *(
        Matrix3x2 a,
        Matrix3x2 b)
    {
        var m11 =
            (double)a.M11 * b.M11 +
            (double)a.M12 * b.M21;

        var m12 =
            (double)a.M11 * b.M12 +
            (double)a.M12 * b.M22;

        var m21 =
            (double)a.M21 * b.M11 +
            (double)a.M22 * b.M21;

        var m22 =
            (double)a.M21 * b.M12 +
            (double)a.M22 * b.M22;

        var m31 =
            (double)a.M31 * b.M11 +
            (double)a.M32 * b.M21 +
            b.M31;

        var m32 =
            (double)a.M31 * b.M12 +
            (double)a.M32 * b.M22 +
            b.M32;

        return new Matrix3x2(
            (float)m11, (float)m12,
            (float)m21, (float)m22,
            (float)m31, (float)m32);
    }
}
