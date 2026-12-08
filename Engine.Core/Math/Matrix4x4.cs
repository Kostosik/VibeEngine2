namespace Engine.Core.Math;

public readonly record struct Matrix4x4(
    float M11, float M12, float M13, float M14,
    float M21, float M22, float M23, float M24,
    float M31, float M32, float M33, float M34,
    float M41, float M42, float M43, float M44)
{
    public static Matrix4x4 Identity => new(
        1, 0, 0, 0,
        0, 1, 0, 0,
        0, 0, 1, 0,
        0, 0, 0, 1);

    public bool IsIdentity => this == Identity;

    public bool IsFinite =>
    float.IsFinite(M11) && float.IsFinite(M12) &&
    float.IsFinite(M13) && float.IsFinite(M14) &&
    float.IsFinite(M21) && float.IsFinite(M22) &&
    float.IsFinite(M23) && float.IsFinite(M24) &&
    float.IsFinite(M31) && float.IsFinite(M32) &&
    float.IsFinite(M33) && float.IsFinite(M34) &&
    float.IsFinite(M41) && float.IsFinite(M42) &&
    float.IsFinite(M43) && float.IsFinite(M44);

    public Vector3 Translation =>
        new(M41, M42, M43);

    public static Matrix4x4 CreateTranslation(Vector3 position)
    {
        return new Matrix4x4(
            1, 0, 0, 0,
            0, 1, 0, 0,
            0, 0, 1, 0,
            position.X, position.Y, position.Z, 1);
    }

    public static Matrix4x4 CreateScale(Vector3 scale)
    {
        return new Matrix4x4(
            scale.X, 0, 0, 0,
            0, scale.Y, 0, 0,
            0, 0, scale.Z, 0,
            0, 0, 0, 1);
    }

    public static Matrix4x4 CreateScale(float scale)
    {
        return CreateScale(new Vector3(scale, scale, scale));
    }

    public static Matrix4x4 CreateRotation(Quaternion rotation)
    {
        var q = rotation.Normalize();

        var xx = q.X * q.X;
        var yy = q.Y * q.Y;
        var zz = q.Z * q.Z;

        var xy = q.X * q.Y;
        var xz = q.X * q.Z;
        var yz = q.Y * q.Z;

        var xw = q.X * q.W;
        var yw = q.Y * q.W;
        var zw = q.Z * q.W;

        return new Matrix4x4(
            1 - 2 * (yy + zz),
            2 * (xy + zw),
            2 * (xz - yw),
            0,

            2 * (xy - zw),
            1 - 2 * (xx + zz),
            2 * (yz + xw),
            0,

            2 * (xz + yw),
            2 * (yz - xw),
            1 - 2 * (xx + yy),
            0,

            0, 0, 0, 1);
    }


    /// <summary>
    /// Creates a right-handed view matrix for a camera
    /// looking from cameraPosition towards cameraTarget.
    ///
    /// Uses row-vector convention:
    /// world * view * projection.
    /// </summary>
    public static Matrix4x4 CreateLookAt(
        Vector3 cameraPosition,
        Vector3 cameraTarget,
        Vector3 cameraUpVector)
    {
        ValidateFiniteVector(
            cameraPosition,
            nameof(cameraPosition));

        ValidateFiniteVector(
            cameraTarget,
            nameof(cameraTarget));

        ValidateFiniteVector(
            cameraUpVector,
            nameof(cameraUpVector));

        var forward = NormalizeLookAtVector(
            (double)cameraTarget.X - cameraPosition.X,
            (double)cameraTarget.Y - cameraPosition.Y,
            (double)cameraTarget.Z - cameraPosition.Z,
            nameof(cameraTarget),
            "Camera position and target must not be equal.");

        var backward = -forward;

        var referenceUp = NormalizeLookAtVector(
            cameraUpVector.X,
            cameraUpVector.Y,
            cameraUpVector.Z,
            nameof(cameraUpVector),
            "Camera up vector must not be zero.");

        var right = Vector3.Cross(
            referenceUp,
            backward);

        if (right.LengthSquared() <= 1e-12f)
        {
            throw new ArgumentException(
                "Camera up vector must not be parallel to the viewing direction.",
                nameof(cameraUpVector));
        }

        right = NormalizeLookAtVector(
            right.X,
            right.Y,
            right.Z,
            nameof(cameraUpVector),
            "Cannot calculate camera right direction.");

        var up = Vector3.Cross(
            backward,
            right);

        return new Matrix4x4(
            right.X, up.X, backward.X, 0,
            right.Y, up.Y, backward.Y, 0,
            right.Z, up.Z, backward.Z, 0,

            GetNegatedDot(right, cameraPosition, nameof(cameraPosition)),
            GetNegatedDot(up, cameraPosition, nameof(cameraPosition)),
            GetNegatedDot(backward, cameraPosition, nameof(cameraPosition)),
            1);
    }

    public Matrix4x4 Transpose()
    {
        return new Matrix4x4(
            M11, M21, M31, M41,
            M12, M22, M32, M42,
            M13, M23, M33, M43,
            M14, M24, M34, M44);
    }

    public bool TryInvert(out Matrix4x4 inverse)
    {
        inverse = default;

        if (!IsFinite)
            return false;

        Span<double> values = stackalloc double[32];
        values.Clear();

        // Исходная матрица слева.
        values[0] = M11;
        values[1] = M12;
        values[2] = M13;
        values[3] = M14;

        values[8] = M21;
        values[9] = M22;
        values[10] = M23;
        values[11] = M24;

        values[16] = M31;
        values[17] = M32;
        values[18] = M33;
        values[19] = M34;

        values[24] = M41;
        values[25] = M42;
        values[26] = M43;
        values[27] = M44;

        // Единичная матрица справа.
        values[4] = 1.0;
        values[13] = 1.0;
        values[22] = 1.0;
        values[31] = 1.0;

        for (var pivotColumn = 0; pivotColumn < 4; pivotColumn++)
        {
            var pivotRow = pivotColumn;
            var largestPivot = System.Math.Abs(
                values[pivotRow * 8 + pivotColumn]);

            // Выбираем строку с максимальным элементом.
            for (var row = pivotColumn + 1; row < 4; row++)
            {
                var candidate = System.Math.Abs(
                    values[row * 8 + pivotColumn]);

                if (candidate > largestPivot)
                {
                    largestPivot = candidate;
                    pivotRow = row;
                }
            }

            if (largestPivot == 0.0 ||
                !double.IsFinite(largestPivot))
            {
                return false;
            }

            // Переставляем строки.
            if (pivotRow != pivotColumn)
            {
                for (var column = 0; column < 8; column++)
                {
                    var first = pivotColumn * 8 + column;
                    var second = pivotRow * 8 + column;

                    (values[first], values[second]) =
                        (values[second], values[first]);
                }
            }

            var pivotIndex = pivotColumn * 8 + pivotColumn;
            var pivot = values[pivotIndex];

            // Нормализуем опорную строку.
            for (var column = 0; column < 8; column++)
            {
                values[pivotColumn * 8 + column] /= pivot;
            }

            // Обнуляем остальные элементы столбца.
            for (var row = 0; row < 4; row++)
            {
                if (row == pivotColumn)
                    continue;

                var factor = values[row * 8 + pivotColumn];

                if (factor == 0.0)
                    continue;

                for (var column = 0; column < 8; column++)
                {
                    values[row * 8 + column] -=
                        factor * values[pivotColumn * 8 + column];
                }
            }
        }

        // Правая половина содержит обратную матрицу.
        var result = new Matrix4x4(
            (float)values[4], (float)values[5],
            (float)values[6], (float)values[7],

            (float)values[12], (float)values[13],
            (float)values[14], (float)values[15],

            (float)values[20], (float)values[21],
            (float)values[22], (float)values[23],

            (float)values[28], (float)values[29],
            (float)values[30], (float)values[31]);

        if (!result.IsFinite)
            return false;

        inverse = result;
        return true;
    }

    public Matrix4x4 Invert()
    {
        if (!TryInvert(out var inverse))
        {
            throw new InvalidOperationException(
                "Matrix is singular or cannot be inverted.");
        }

        return inverse;
    }

    private static Vector3 NormalizeLookAtVector(
        double x,
        double y,
        double z,
        string paramName,
        string errorMessage)
    {
        if (!double.IsFinite(x) ||
            !double.IsFinite(y) ||
            !double.IsFinite(z))
        {
            throw new ArgumentException(
                errorMessage,
                paramName);
        }

        var maxComponent = System.Math.Max(
            System.Math.Abs(x),
            System.Math.Max(
                System.Math.Abs(y),
                System.Math.Abs(z)));

        if (maxComponent <= 0.0)
        {
            throw new ArgumentException(
                errorMessage,
                paramName);
        }

        x /= maxComponent;
        y /= maxComponent;
        z /= maxComponent;

        var length = System.Math.Sqrt(
            x * x + y * y + z * z);

        return new Vector3(
            (float)(x / length),
            (float)(y / length),
            (float)(z / length));
    }

    private static float GetNegatedDot(
        Vector3 direction,
        Vector3 position,
        string paramName)
    {
        var value = -(
            (double)direction.X * position.X +
            (double)direction.Y * position.Y +
            (double)direction.Z * position.Z);

        var result = (float)value;

        if (!float.IsFinite(result))
        {
            throw new ArgumentOutOfRangeException(
                paramName,
                "Camera position produces a non-finite view matrix.");
        }

        return result;
    }

    private static void ValidateFiniteVector(
        Vector3 value,
        string paramName)
    {
        if (!float.IsFinite(value.X) ||
            !float.IsFinite(value.Y) ||
            !float.IsFinite(value.Z))
        {
            throw new ArgumentOutOfRangeException(
                paramName,
                "Vector components must be finite.");
        }
    }


    public static Matrix4x4 CreatePerspectiveFieldOfView(
     float fieldOfView,
     float aspectRatio,
     float nearPlane,
     float farPlane)
    {
        if (!float.IsFinite(fieldOfView) ||
            fieldOfView <= 0 ||
            fieldOfView >= MathF.PI)
        {
            throw new ArgumentOutOfRangeException(nameof(fieldOfView));
        }

        if (!float.IsFinite(aspectRatio) || aspectRatio <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(aspectRatio));
        }

        ValidateClipPlanes(nearPlane, farPlane);

        var yScale =
            1.0 / System.Math.Tan((double)fieldOfView * 0.5);

        var xScale =
            yScale / aspectRatio;

        var depthRange =
            (double)farPlane - nearPlane;

        var depthScale =
            -((double)farPlane + nearPlane) / depthRange;

        var depthTranslation =
            -(2.0 * farPlane * nearPlane) / depthRange;

        var result = new Matrix4x4(
            (float)xScale, 0, 0, 0,
            0, (float)yScale, 0, 0,
            0, 0, (float)depthScale, -1,
            0, 0, (float)depthTranslation, 0);

        if (!result.IsFinite ||
            result.M11 <= 0 ||
            result.M22 <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(aspectRatio),
                "Projection parameters produce unrepresentable coefficients.");
        }

        return result;
    }

    public static Matrix4x4 CreateOrthographic(
    float width,
    float height,
    float nearPlane,
    float farPlane)
    {
        if (!float.IsFinite(width) || width <= 0)
            throw new ArgumentOutOfRangeException(nameof(width));

        if (!float.IsFinite(height) || height <= 0)
            throw new ArgumentOutOfRangeException(nameof(height));

        ValidateClipPlanes(nearPlane, farPlane);

        var depthRange =
            (double)farPlane - nearPlane;

        var result = new Matrix4x4(
            (float)(2.0 / width), 0, 0, 0,
            0, (float)(2.0 / height), 0, 0,
            0, 0, (float)(-2.0 / depthRange), 0,
            0, 0,
            (float)(-((double)farPlane + nearPlane) / depthRange),
            1);

        if (!result.IsFinite)
        {
            throw new ArgumentOutOfRangeException(
                nameof(farPlane),
                "Projection parameters produce unrepresentable coefficients.");
        }

        return result;
    }

    public Vector3 TransformPoint(Vector3 point)
    {
        var x =
            (double)point.X * M11 +
            (double)point.Y * M21 +
            (double)point.Z * M31 +
            M41;

        var y =
            (double)point.X * M12 +
            (double)point.Y * M22 +
            (double)point.Z * M32 +
            M42;

        var z =
            (double)point.X * M13 +
            (double)point.Y * M23 +
            (double)point.Z * M33 +
            M43;

        var w =
            (double)point.X * M14 +
            (double)point.Y * M24 +
            (double)point.Z * M34 +
            M44;

        if (!double.IsFinite(x) ||
            !double.IsFinite(y) ||
            !double.IsFinite(z) ||
            !double.IsFinite(w) ||
            w == 0.0)
        {
            throw new InvalidOperationException(
                "Cannot transform point using invalid homogeneous coordinates.");
        }

        if (w != 1.0)
        {
            x /= w;
            y /= w;
            z /= w;
        }

        var result = new Vector3(
            (float)x,
            (float)y,
            (float)z);

        if (!result.IsFinite)
        {
            throw new InvalidOperationException(
                "Point transformation produced non-finite coordinates.");
        }

        return result;
    }

    public Vector3 TransformDirection(Vector3 direction)
    {
        var x =
            (double)direction.X * M11 +
            (double)direction.Y * M21 +
            (double)direction.Z * M31;

        var y =
            (double)direction.X * M12 +
            (double)direction.Y * M22 +
            (double)direction.Z * M32;

        var z =
            (double)direction.X * M13 +
            (double)direction.Y * M23 +
            (double)direction.Z * M33;

        var result = new Vector3(
            (float)x,
            (float)y,
            (float)z);

        if (!result.IsFinite)
        {
            throw new InvalidOperationException(
                "Direction transformation produced non-finite coordinates.");
        }

        return result;
    }

    /// <summary>
    /// Transforms a normal using the inverse-transpose matrix.
    /// Intended for affine transformation matrices.
    /// The returned vector is not normalized.
    /// </summary>
    public Vector3 TransformNormal(Vector3 normal)
    {
        if (!TryInvert(out var inverse))
        {
            throw new InvalidOperationException(
                "Cannot transform normal using a singular matrix.");
        }

        return inverse.Transpose().TransformDirection(normal);
    }

    private static void ValidateClipPlanes(
        float nearPlane,
        float farPlane)
    {
        if (!float.IsFinite(nearPlane) || nearPlane <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(nearPlane));
        }

        if (!float.IsFinite(farPlane) || farPlane <= nearPlane)
        {
            throw new ArgumentOutOfRangeException(nameof(farPlane));
        }
    }

    public static Matrix4x4 operator *(
        Matrix4x4 a,
        Matrix4x4 b)
    {
        return new Matrix4x4(
            (float)((double)a.M11 * b.M11 + (double)a.M12 * b.M21 + (double)a.M13 * b.M31 + (double)a.M14 * b.M41),
            (float)((double)a.M11 * b.M12 + (double)a.M12 * b.M22 + (double)a.M13 * b.M32 + (double)a.M14 * b.M42),
            (float)((double)a.M11 * b.M13 + (double)a.M12 * b.M23 + (double)a.M13 * b.M33 + (double)a.M14 * b.M43),
            (float)((double)a.M11 * b.M14 + (double)a.M12 * b.M24 + (double)a.M13 * b.M34 + (double)a.M14 * b.M44),

            (float)((double)a.M21 * b.M11 + (double)a.M22 * b.M21 + (double)a.M23 * b.M31 + (double)a.M24 * b.M41),
            (float)((double)a.M21 * b.M12 + (double)a.M22 * b.M22 + (double)a.M23 * b.M32 + (double)a.M24 * b.M42),
            (float)((double)a.M21 * b.M13 + (double)a.M22 * b.M23 + (double)a.M23 * b.M33 + (double)a.M24 * b.M43),
            (float)((double)a.M21 * b.M14 + (double)a.M22 * b.M24 + (double)a.M23 * b.M34 + (double)a.M24 * b.M44),

            (float)((double)a.M31 * b.M11 + (double)a.M32 * b.M21 + (double)a.M33 * b.M31 + (double)a.M34 * b.M41),
            (float)((double)a.M31 * b.M12 + (double)a.M32 * b.M22 + (double)a.M33 * b.M32 + (double)a.M34 * b.M42),
            (float)((double)a.M31 * b.M13 + (double)a.M32 * b.M23 + (double)a.M33 * b.M33 + (double)a.M34 * b.M43),
            (float)((double)a.M31 * b.M14 + (double)a.M32 * b.M24 + (double)a.M33 * b.M34 + (double)a.M34 * b.M44),

            (float)((double)a.M41 * b.M11 + (double)a.M42 * b.M21 + (double)a.M43 * b.M31 + (double)a.M44 * b.M41),
            (float)((double)a.M41 * b.M12 + (double)a.M42 * b.M22 + (double)a.M43 * b.M32 + (double)a.M44 * b.M42),
            (float)((double)a.M41 * b.M13 + (double)a.M42 * b.M23 + (double)a.M43 * b.M33 + (double)a.M44 * b.M43),
            (float)((double)a.M41 * b.M14 + (double)a.M42 * b.M24 + (double)a.M43 * b.M34 + (double)a.M44 * b.M44));
    }
}