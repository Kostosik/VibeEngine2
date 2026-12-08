using Engine.Core.Math;

namespace Engine.Tests.Math;

public sealed class Matrix4x4Tests
{
    [Fact]
    public void Multiply_UsesDoubleIntermediatesForLargeCancellation()
    {
        var first = new Matrix4x4(
            float.MaxValue, float.MaxValue, 0, 0,
            0, 1, 0, 0,
            0, 0, 1, 0,
            float.MaxValue, float.MaxValue, 0, 1);

        var second = new Matrix4x4(
            2, 0, 0, 0,
            -2, 1, 0, 0,
            0, 0, 1, 0,
            10, 20, 30, 1);

        var result = first * second;

        var expected = new Matrix4x4(
            0, float.MaxValue, 0, 0,
            -2, 1, 0, 0,
            0, 0, 1, 0,
            10, float.MaxValue, 30, 1);

        Assert.Equal(expected, result);
    }

    [Fact]
    public void TransformDirection_UsesDoubleIntermediatesForLargeCancellation()
    {
        var matrix = new Matrix4x4(
            float.MaxValue, 0, 0, 0,
            -float.MaxValue, 1, 0, 0,
            0, 0, 1, 0,
            100, 200, 300, 1);

        var result = matrix.TransformDirection(
            new Vector3(2, 2, 3));

        Assert.Equal(new Vector3(0, 2, 3), result);
    }

    [Fact]
    public void TransformDirection_RejectsNonFiniteResults()
    {
        var matrix = Matrix4x4.CreateScale(float.MaxValue);

        Assert.Throws<InvalidOperationException>(() =>
            matrix.TransformDirection(new Vector3(2, 0, 0)));
    }

    [Fact]
    public void ProjectionFactories_UseDoubleIntermediatesForLargeClipPlanes()
    {
        var perspective =
            Matrix4x4.CreatePerspectiveFieldOfView(
                1.0f,
                1.0f,
                1e30f,
                2e30f);

        Assert.True(perspective.IsFinite);
        Assert.Equal(-4e30f, perspective.M43);

        var orthographic =
            Matrix4x4.CreateOrthographic(
                10.0f,
                10.0f,
                2e38f,
                2.5e38f);

        Assert.True(orthographic.IsFinite);
        Assert.Equal(-9.0f, orthographic.M43, 5);
    }

    [Fact]
    public void PerspectiveProjection_RejectsNonFiniteParameters()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Matrix4x4.CreatePerspectiveFieldOfView(
                float.NaN, 1, 1, 100));

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Matrix4x4.CreatePerspectiveFieldOfView(
                1, float.PositiveInfinity, 1, 100));
    }

    [Fact]
    public void TransformPoint_RejectsNonFiniteResults()
    {
        var matrix = Matrix4x4.CreateScale(float.MaxValue);

        Assert.Throws<InvalidOperationException>(() =>
            matrix.TransformPoint(new Vector3(2, 0, 0)));
    }

    [Fact]
    public void Invert_RestoresOriginalPoint()
    {
        var matrix =
            Matrix4x4.CreateScale(new Vector3(2, 3, 4)) *
            Matrix4x4.CreateRotation(
                Quaternion.CreateFromAxisAngle(
                    Vector3.UnitZ,
                    0.7f)) *
            Matrix4x4.CreateTranslation(new Vector3(10, -4, 5));

        var point = new Vector3(5, 8, 2);

        Assert.True(matrix.TryInvert(out var inverse));

        var transformed = matrix.TransformPoint(point);
        var restored = inverse.TransformPoint(transformed);

        Assert.Equal(point.X, restored.X, 4);
        Assert.Equal(point.Y, restored.Y, 4);
        Assert.Equal(point.Z, restored.Z, 4);

        Assert.Equal(matrix, matrix.Transpose().Transpose());
    }

    [Fact]
    public void TransformNormal_UsesInverseTransposeForNonUniformScale()
    {
        var tangent = new Vector3(1, 1, 0);
        var normal = new Vector3(1, -1, 0);

        var transform =
            Matrix4x4.CreateScale(new Vector3(2, 1, 1)) *
            Matrix4x4.CreateTranslation(new Vector3(10, 20, 30));

        var transformedTangent =
            transform.TransformDirection(tangent);

        var transformedNormal =
            transform.TransformNormal(normal);

        Assert.Equal(
            0.0f,
            Vector3.Dot(transformedTangent, transformedNormal),
            5);

        Assert.Equal(
            new Vector3(0.5f, -1, 0),
            transformedNormal);
    }

    [Fact]
    public void TryInvert_RejectsInvalidMatrices()
    {
        var singular = Matrix4x4.CreateScale(
            new Vector3(1, 0, 1));

        Assert.False(singular.TryInvert(out _));

        var invalid = new Matrix4x4(
            float.NaN, 0, 0, 0,
            0, 1, 0, 0,
            0, 0, 1, 0,
            0, 0, 0, 1);

        Assert.False(invalid.IsFinite);
        Assert.False(invalid.TryInvert(out _));
    }

    [Fact]
    public void LookAt_DefaultCameraOrientation_ProducesIdentity()
    {
        var result = Matrix4x4.CreateLookAt(
            Vector3.Zero,
            -Vector3.UnitZ,
            Vector3.UnitY);

        Assert.Equal(Matrix4x4.Identity, result);
    }

    [Fact]
    public void LookAt_TransformsCameraPositionToOrigin()
    {
        var cameraPosition = new Vector3(1, 2, 5);
        var cameraTarget = new Vector3(1, 2, 4);

        var view = Matrix4x4.CreateLookAt(
            cameraPosition,
            cameraTarget,
            Vector3.UnitY);

        var result = view.TransformPoint(cameraPosition);

        Assert.Equal(Vector3.Zero, result);
    }

    [Fact]
    public void LookAt_TransformsForwardDirectionCorrectly()
    {
        var view = Matrix4x4.CreateLookAt(
            Vector3.Zero,
            Vector3.UnitX,
            Vector3.UnitY);

        var result = view.TransformPoint(
            Vector3.UnitX);

        Assert.Equal(
            new Vector3(0, 0, -1),
            result);
    }

    [Fact]
    public void LookAt_RejectsInvalidDirections()
    {
        Assert.Throws<ArgumentException>(() =>
            Matrix4x4.CreateLookAt(
                Vector3.Zero,
                Vector3.Zero,
                Vector3.UnitY));

        Assert.Throws<ArgumentException>(() =>
            Matrix4x4.CreateLookAt(
                Vector3.Zero,
                -Vector3.UnitZ,
                Vector3.Zero));

        Assert.Throws<ArgumentException>(() =>
            Matrix4x4.CreateLookAt(
                Vector3.Zero,
                -Vector3.UnitZ,
                -Vector3.UnitZ));
    }


    [Fact]
    public void Identity_DoesNotChangePoint()
    {
        var point = new Vector3(1, 2, 3);

        var result = Matrix4x4.Identity.TransformPoint(point);

        Assert.Equal(point, result);
    }

    [Fact]
    public void Translation_MovesPoint()
    {
        var matrix = Matrix4x4.CreateTranslation(
            new Vector3(10, 20, 30));

        var result = matrix.TransformPoint(
            new Vector3(1, 2, 3));

        Assert.Equal(new Vector3(11, 22, 33), result);
    }

    [Fact]
    public void Scale_ScalesPoint()
    {
        var matrix = Matrix4x4.CreateScale(
            new Vector3(2, 3, 4));

        var result = matrix.TransformPoint(
            new Vector3(1, 2, 3));

        Assert.Equal(new Vector3(2, 6, 12), result);
    }

    [Fact]
    public void Rotation_RotatesPoint()
    {
        var rotation = Quaternion.CreateFromAxisAngle(
            Vector3.UnitZ,
            MathF.PI / 2.0f);

        var matrix = Matrix4x4.CreateRotation(rotation);

        var result = matrix.TransformPoint(Vector3.UnitX);

        Assert.Equal(0.0f, result.X, 5);
        Assert.Equal(1.0f, result.Y, 5);
        Assert.Equal(0.0f, result.Z, 5);
    }

    [Fact]
    public void TransformDirection_DoesNotApplyTranslation()
    {
        var matrix = Matrix4x4.CreateTranslation(
            new Vector3(10, 20, 30));

        var result = matrix.TransformDirection(Vector3.UnitX);

        Assert.Equal(Vector3.UnitX, result);
    }

    [Fact]
    public void MatrixMultiplication_ComposesTransforms()
    {
        var scale = Matrix4x4.CreateScale(2);

        var translation = Matrix4x4.CreateTranslation(
            new Vector3(10, 0, 0));

        var matrix = scale * translation;

        var result = matrix.TransformPoint(Vector3.UnitX);

        Assert.Equal(new Vector3(12, 0, 0), result);
    }

    [Fact]
    public void PerspectiveProjection_MapsNearPlaneToMinusOne()
    {
        var matrix = Matrix4x4.CreatePerspectiveFieldOfView(
            MathF.PI / 2.0f,
            1.0f,
            1.0f,
            100.0f);

        var result = matrix.TransformPoint(
            new Vector3(0, 0, -1));

        Assert.Equal(-1.0f, result.Z, 5);
    }

    [Fact]
    public void PerspectiveProjection_MapsFarPlaneToOne()
    {
        var matrix = Matrix4x4.CreatePerspectiveFieldOfView(
            MathF.PI / 2.0f,
            1.0f,
            1.0f,
            100.0f);

        var result = matrix.TransformPoint(
            new Vector3(0, 0, -100));

        Assert.Equal(1.0f, result.Z, 5);
    }

    [Fact]
    public void OrthographicProjection_MapsNearPlaneToMinusOne()
    {
        var matrix = Matrix4x4.CreateOrthographic(
            10, 10, 1, 100);

        var result = matrix.TransformPoint(
            new Vector3(0, 0, -1));

        Assert.Equal(-1.0f, result.Z, 5);
    }

    [Fact]
    public void OrthographicProjection_MapsFarPlaneToOne()
    {
        var matrix = Matrix4x4.CreateOrthographic(
            10, 10, 1, 100);

        var result = matrix.TransformPoint(
            new Vector3(0, 0, -100));

        Assert.Equal(1.0f, result.Z, 5);
    }

    [Fact]
    public void PerspectiveProjection_InvalidParametersThrow()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Matrix4x4.CreatePerspectiveFieldOfView(
                MathF.PI,
                1,
                1,
                100));

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Matrix4x4.CreatePerspectiveFieldOfView(
                1,
                0,
                1,
                100));
    }

    [Fact]
    public void OrthographicProjection_InvalidParametersThrow()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Matrix4x4.CreateOrthographic(
                0, 10, 1, 100));

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Matrix4x4.CreateOrthographic(
                10, 10, 100, 1));
    }
}