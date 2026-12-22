
using Engine.Core.Math;

namespace Engine.Tests.Math;

public sealed class FixedQuaternionTests
{
    private static readonly Fixed32 Tolerance =
        Fixed32.FromFloat(0.002f);

    [Theory]
    [InlineData(1)]
    [InlineData(int.MaxValue)]
    [InlineData(int.MinValue)]
    public void Normalize_HandlesExtremeMagnitudes(int raw)
    {
        var component = Fixed32.FromRaw(raw);

        var value = new FixedQuaternion(
            component,
            component,
            component,
            component);

        var result = value.Normalize();

        var expected = raw < 0
            ? -Fixed32.Half
            : Fixed32.Half;

        Assert.Equal(expected, result.X);
        Assert.Equal(expected, result.Y);
        Assert.Equal(expected, result.Z);
        Assert.Equal(expected, result.W);

        Assert.Equal(Fixed32.One, result.Length());
    }

    [Fact]
    public void Dot_HandlesIntermediateOverflow()
    {
        var value = Fixed32.FromInt(200);

        var left = new FixedQuaternion(
            value, value, value, value);

        var right = new FixedQuaternion(
            value, -value, value, -value);

        Assert.Equal(Fixed32.Zero, left.Dot(right));
    }

    [Fact]
    public void Multiplication_HandlesIntermediateOverflow()
    {
        var value = Fixed32.FromInt(200);

        var left = new FixedQuaternion(
            value, value, Fixed32.Zero, Fixed32.Zero);

        var right = new FixedQuaternion(
            value, -value, Fixed32.Zero, Fixed32.Zero);

        // Z is -80000, so the final result
        // cannot be represented by Fixed32.
        Assert.Throws<OverflowException>(
            () => left * right);
    }

    [Fact]
    public void Multiplication_RoundsAfterSummation()
    {
        var left = new FixedQuaternion(
            Fixed32.Epsilon,
            Fixed32.Zero,
            Fixed32.Zero,
            Fixed32.Epsilon);

        var right = new FixedQuaternion(
            Fixed32.Half,
            Fixed32.Zero,
            Fixed32.Zero,
            Fixed32.Half);

        var result = left * right;

        Assert.Equal(Fixed32.Epsilon, result.X);
        Assert.Equal(Fixed32.Zero, result.W);
    }

    [Fact]
    public void Rotation_RepeatedCompositionHasBoundedError()
    {
        const int steps = 360;

        var angle =
            Fixed32.TwoPi / Fixed32.FromInt(steps);

        var increment =
            FixedQuaternion.CreateFromAxisAngle(
                FixedVector3.UnitZ,
                angle);

        var rotation = FixedQuaternion.Identity;

        for (var i = 0; i < steps; i++)
        {
            rotation =
                (rotation * increment).Normalize();
        }

        var result =
            rotation.Transform(FixedVector3.UnitX);

        var tolerance = Fixed32.FromRatio(1, 100);

        Assert.True(
            Fixed32.NearlyEqual(
                result.X,
                Fixed32.One,
                tolerance),
            $"X: {result.X.ToDouble():R}");

        Assert.True(
            Fixed32.NearlyEqual(
                result.Y,
                Fixed32.Zero,
                tolerance),
            $"Y: {result.Y.ToDouble():R}");

        Assert.True(
            Fixed32.NearlyEqual(
                result.Z,
                Fixed32.Zero,
                tolerance));

        Assert.True(
            Fixed32.NearlyEqual(
                rotation.Length(),
                Fixed32.One,
                Fixed32.FromRaw(2)));
    }

    [Fact]
    public void Transform_HandlesIntermediateOverflow()
    {
        var rotation = new FixedQuaternion(
            Fixed32.Zero,
            Fixed32.Zero,
            Fixed32.One,
            Fixed32.Zero);

        var vector = new FixedVector3(
            Fixed32.FromInt(20000),
            Fixed32.Zero,
            Fixed32.Zero);

        var result = rotation.Transform(vector);

        Assert.Equal(
            new FixedVector3(
                Fixed32.FromInt(-20000),
                Fixed32.Zero,
                Fixed32.Zero),
            result);
    }

    [Fact]
    public void Transform_IdentityPreservesExtremeValues()
    {
        var vector = new FixedVector3(
            Fixed32.MinValue,
            Fixed32.MaxValue,
            Fixed32.Epsilon);

        Assert.Equal(
            vector,
            FixedQuaternion.Identity.Transform(vector));
    }

    [Fact]
    public void Inverse_RoundsToNearest()
    {
        var value = new FixedQuaternion(
            Fixed32.Zero,
            Fixed32.Zero,
            Fixed32.Zero,
            Fixed32.FromRaw(6));

        Assert.Equal(
            715827883,
            value.Inverse().W.RawValue);
    }

    [Fact]
    public void Inverse_PreservesSmallNonZeroQuaternion()
    {
        var value = new FixedQuaternion(
            Fixed32.FromRaw(3),
            Fixed32.Zero,
            Fixed32.Zero,
            Fixed32.Zero);

        var inverse = value.Inverse();

        Assert.Equal(
            Fixed32.FromRaw(-1_431_655_765),
            inverse.X);

        Assert.Equal(
            FixedQuaternion.Identity,
            value * inverse);
    }

    [Fact]
    public void Identity_IsCorrect()
    {
        var value = FixedQuaternion.Identity;

        Assert.Equal(Fixed32.Zero, value.X);
        Assert.Equal(Fixed32.Zero, value.Y);
        Assert.Equal(Fixed32.Zero, value.Z);
        Assert.Equal(Fixed32.One, value.W);
    }

    [Fact]
    public void Normalize_ReturnsUnitQuaternion()
    {
        var value = new FixedQuaternion(
            Fixed32.FromInt(1),
            Fixed32.FromInt(2),
            Fixed32.FromInt(3),
            Fixed32.FromInt(4));

        var normalized = value.Normalize();

        Assert.True(
            Fixed32.NearlyEqual(
                normalized.Length(),
                Fixed32.One,
                Tolerance));
    }

    [Fact]
    public void Normalize_ZeroReturnsIdentity()
    {
        var value = new FixedQuaternion(
            Fixed32.Zero,
            Fixed32.Zero,
            Fixed32.Zero,
            Fixed32.Zero);

        Assert.Equal(
            FixedQuaternion.Identity,
            value.Normalize());
    }

    [Fact]
    public void Conjugate_NegatesVectorPart()
    {
        var value = new FixedQuaternion(
            Fixed32.FromInt(1),
            Fixed32.FromInt(2),
            Fixed32.FromInt(3),
            Fixed32.FromInt(4));

        var result = value.Conjugate();

        Assert.Equal(Fixed32.FromInt(-1), result.X);
        Assert.Equal(Fixed32.FromInt(-2), result.Y);
        Assert.Equal(Fixed32.FromInt(-3), result.Z);
        Assert.Equal(Fixed32.FromInt(4), result.W);
    }

    [Fact]
    public void Multiplication_ComposesRotations()
    {
        var first = FixedQuaternion.CreateFromAxisAngle(
            FixedVector3.UnitZ,
            Fixed32.HalfPi);

        var second = FixedQuaternion.CreateFromAxisAngle(
            FixedVector3.UnitX,
            Fixed32.HalfPi);

        var result = (first * second).Normalize();

        Assert.True(
            Fixed32.NearlyEqual(
                result.Length(),
                Fixed32.One,
                Tolerance));
    }

    [Fact]
    public void CreateFromAxisAngle_RotatesAroundZ()
    {
        var rotation = FixedQuaternion.CreateFromAxisAngle(
            FixedVector3.UnitZ,
            Fixed32.HalfPi);

        var result = rotation.Transform(FixedVector3.UnitX);

        Assert.True(
            Fixed32.NearlyEqual(
                result.X,
                Fixed32.Zero,
                Tolerance));

        Assert.True(
            Fixed32.NearlyEqual(
                result.Y,
                Fixed32.One,
                Tolerance));

        Assert.True(
            Fixed32.NearlyEqual(
                result.Z,
                Fixed32.Zero,
                Tolerance));
    }

    [Fact]
    public void CreateFromAxisAngle_ZeroAxisReturnsIdentity()
    {
        var result = FixedQuaternion.CreateFromAxisAngle(
            FixedVector3.Zero,
            Fixed32.HalfPi);

        Assert.Equal(FixedQuaternion.Identity, result);
    }

    [Fact]
    public void Transform_IdentityPreservesVector()
    {
        var vector = new FixedVector3(
            Fixed32.FromInt(2),
            Fixed32.FromInt(3),
            Fixed32.FromInt(4));

        var result = FixedQuaternion.Identity.Transform(vector);

        Assert.Equal(vector, result);
    }

    [Fact]
    public void Inverse_ComposedWithOriginalReturnsIdentity()
    {
        var rotation = FixedQuaternion.CreateFromAxisAngle(
            FixedVector3.UnitY,
            Fixed32.HalfPi);

        var result = (rotation * rotation.Inverse()).Normalize();

        Assert.True(
            Fixed32.NearlyEqual(
                result.X,
                Fixed32.Zero,
                Tolerance));

        Assert.True(
            Fixed32.NearlyEqual(
                result.Y,
                Fixed32.Zero,
                Tolerance));

        Assert.True(
            Fixed32.NearlyEqual(
                result.Z,
                Fixed32.Zero,
                Tolerance));

        Assert.True(
            Fixed32.NearlyEqual(
                result.W,
                Fixed32.One,
                Tolerance));
    }

    [Fact]
    public void Dot_IsCorrect()
    {
        var first = new FixedQuaternion(
            Fixed32.FromInt(1),
            Fixed32.FromInt(2),
            Fixed32.FromInt(3),
            Fixed32.FromInt(4));

        var second = new FixedQuaternion(
            Fixed32.FromInt(5),
            Fixed32.FromInt(6),
            Fixed32.FromInt(7),
            Fixed32.FromInt(8));

        Assert.Equal(
            Fixed32.FromInt(70),
            first.Dot(second));
    }
}
