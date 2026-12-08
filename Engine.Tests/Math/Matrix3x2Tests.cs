
using Engine.Core.Math;

namespace Engine.Tests.Math;

public sealed class Matrix3x2Tests
{
    [Fact]
    public void Multiply_UsesDoubleIntermediatesForLargeCancellation()
    {
        var first = new Matrix3x2(
            float.MaxValue, float.MaxValue,
            0, 1,
            float.MaxValue, float.MaxValue);

        var second = new Matrix3x2(
            2, 0,
            -2, 0,
            10, 20);

        var result = first * second;

        Assert.Equal(
            new Matrix3x2(0, 0, -2, 0, 10, 20),
            result);
    }

    [Fact]
    public void TransformDirection_UsesDoubleIntermediatesForLargeCancellation()
    {
        var matrix = new Matrix3x2(
            float.MaxValue, 0,
            -float.MaxValue, 1,
            100, 200);

        var result = matrix.TransformDirection(
            new Vector2(2, 2));

        Assert.Equal(Vector2.UnitY * 2, result);
    }

    [Fact]
    public void TransformDirection_RejectsNonFiniteResults()
    {
        var matrix = Matrix3x2.CreateScale(float.MaxValue);

        Assert.Throws<InvalidOperationException>(() =>
            matrix.TransformDirection(new Vector2(2, 0)));
    }

    [Fact]
    public void TransformPoint_UsesDoubleIntermediatesForLargeCancellation()
    {
        var matrix = new Matrix3x2(
            float.MaxValue, 0,
            -float.MaxValue, 1,
            10, 20);

        var result = matrix.TransformPoint(
            new Vector2(2, 2));

        Assert.Equal(new Vector2(10, 22), result);
    }

    [Fact]
    public void TransformPoint_RejectsNonFiniteResults()
    {
        var matrix = Matrix3x2.CreateScale(float.MaxValue);

        Assert.Throws<InvalidOperationException>(() =>
            matrix.TransformPoint(new Vector2(2, 0)));
    }

    [Fact]
    public void TryInvert_HandlesLargeDeterminant()
    {
        var matrix = Matrix3x2.CreateScale(1e20f);

        Assert.True(matrix.TryInvert(out var inverse));

        Assert.Equal(1.0f, matrix.M11 * inverse.M11, 5);
        Assert.Equal(1.0f, matrix.M22 * inverse.M22, 5);
    }

    [Fact]
    public void TransformPoint_ComposesScaleRotationTranslation()
    {
        var matrix =
            Matrix3x2.CreateScale(new Vector2(2, 3)) *
            Matrix3x2.CreateRotation(MathF.PI / 2) *
            Matrix3x2.CreateTranslation(new Vector2(10, 20));

        var result = matrix.TransformPoint(Vector2.UnitX);

        Assert.Equal(10.0f, result.X, 5);
        Assert.Equal(22.0f, result.Y, 5);
    }

    [Fact]
    public void TryInvert_RestoresOriginalPoint()
    {
        var matrix =
            Matrix3x2.CreateScale(new Vector2(2, 3)) *
            Matrix3x2.CreateRotation(0.7f) *
            Matrix3x2.CreateTranslation(new Vector2(10, -4));

        var original = new Vector2(5, 8);

        Assert.True(matrix.TryInvert(out var inverse));

        var transformed = matrix.TransformPoint(original);
        var restored = inverse.TransformPoint(transformed);

        Assert.Equal(original.X, restored.X, 4);
        Assert.Equal(original.Y, restored.Y, 4);
    }

    [Fact]
    public void TryInvert_SingularMatrixReturnsFalse()
    {
        var matrix = Matrix3x2.CreateScale(
            new Vector2(0, 1));

        Assert.False(matrix.TryInvert(out _));
    }
}
