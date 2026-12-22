using Engine.Core.Math;

namespace Engine.Tests.Math;

public sealed class FixedVector2Tests
{
    [Fact]
    public void Distance_PreservesSmallNonZeroDifference()
    {
        var first = FixedVector2.Zero;
        var second = new FixedVector2(
            Fixed32.FromRaw(1),
            Fixed32.Zero);

        Assert.Equal(
            Fixed32.FromRaw(1),
            FixedVector2.Distance(first, second));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1966080000)]
    [InlineData(int.MaxValue)]
    public void Normalize_HandlesExtremeMagnitudes(int raw)
    {
        var component = Fixed32.FromRaw(raw);
        var vector = new FixedVector2(component, component);

        var result = vector.Normalize();

        Assert.Equal(46341, result.X.RawValue);
        Assert.Equal(46341, result.Y.RawValue);

        Assert.True(Fixed32.NearlyEqual(
            result.Length(),
            Fixed32.One,
            Fixed32.Epsilon));
    }

    [Fact]
    public void Distance_DoesNotRequireRepresentableSquaredDistance()
    {
        var vector = new FixedVector2(
            Fixed32.FromInt(200),
            Fixed32.Zero);

        Assert.Equal(
            Fixed32.FromInt(200),
            FixedVector2.Distance(vector, FixedVector2.Zero));

        Assert.Throws<OverflowException>(
            () => FixedVector2.DistanceSquared(
                vector, FixedVector2.Zero));
    }

    [Fact]
    public void Dot_HandlesIntermediateOverflow()
    {
        var value = Fixed32.FromInt(200);

        var left = new FixedVector2(value, value);
        var right = new FixedVector2(value, -value);

        Assert.Equal(Fixed32.Zero, left.Dot(right));
    }

    [Fact]
    public void Lerp_HandlesExtremeValues()
    {
        var from = new FixedVector2(
            Fixed32.MinValue,
            Fixed32.MaxValue);

        var to = new FixedVector2(
            Fixed32.MaxValue,
            Fixed32.MinValue);

        var result = FixedVector2.Lerp(
            from, to, Fixed32.Half);

        Assert.Equal(-Fixed32.Epsilon, result.X);
        Assert.Equal(-Fixed32.Epsilon, result.Y);
    }

    [Fact]
    public void Normalize_PreservesSmallNonZeroVector()
    {
        var value = new FixedVector2(
            Fixed32.FromRaw(1),
            Fixed32.Zero);

        Assert.Equal(
            new FixedVector2(Fixed32.One, Fixed32.Zero),
            value.Normalize());
    }

    [Fact]
    public void Addition_IsCorrect()
    {
        var first =
            new FixedVector2(
                Fixed32.FromFloat(1.5f),
                Fixed32.FromFloat(2.0f));

        var second =
            new FixedVector2(
                Fixed32.FromFloat(2.5f),
                Fixed32.FromFloat(3.0f));

        var result =
            first + second;

        Assert.Equal(
            Fixed32.FromFloat(4.0f),
            result.X);

        Assert.Equal(
            Fixed32.FromFloat(5.0f),
            result.Y);
    }

    [Fact]
    public void Subtraction_IsCorrect()
    {
        var first =
            new FixedVector2(
                Fixed32.FromFloat(5.0f),
                Fixed32.FromFloat(4.0f));

        var second =
            new FixedVector2(
                Fixed32.FromFloat(2.0f),
                Fixed32.FromFloat(1.5f));

        var result =
            first - second;

        Assert.Equal(
            Fixed32.FromFloat(3.0f),
            result.X);

        Assert.Equal(
            Fixed32.FromFloat(2.5f),
            result.Y);
    }

    [Fact]
    public void ScalarMultiplication_IsCorrect()
    {
        var value =
            new FixedVector2(
                Fixed32.FromFloat(2.0f),
                Fixed32.FromFloat(3.0f));

        var result =
            value *
            Fixed32.FromFloat(2.0f);

        Assert.Equal(
            Fixed32.FromFloat(4.0f),
            result.X);

        Assert.Equal(
            Fixed32.FromFloat(6.0f),
            result.Y);
    }

    [Fact]
    public void Length_IsCorrect()
    {
        var value =
            new FixedVector2(
                Fixed32.FromInt(3),
                Fixed32.FromInt(4));

        Assert.Equal(
            Fixed32.FromInt(5),
            value.Length());
    }

    [Fact]
    public void Dot_IsCorrect()
    {
        var first =
            new FixedVector2(
                Fixed32.FromInt(2),
                Fixed32.FromInt(3));

        var second =
            new FixedVector2(
                Fixed32.FromInt(4),
                Fixed32.FromInt(5));

        Assert.Equal(
            Fixed32.FromInt(23),
            first.Dot(second));
    }

    [Fact]
    public void Normalize_IsCorrect()
    {
        var value =
            new FixedVector2(
                Fixed32.FromInt(3),
                Fixed32.FromInt(4));

        var normalized =
            value.Normalize();

        var tolerance =
            Fixed32.FromFloat(0.0001f);

        Assert.True(
            Fixed32.NearlyEqual(
                normalized.Length(),
                Fixed32.One,
                tolerance));
    }

    [Fact]
    public void Normalize_Zero_IsZero()
    {
        Assert.Equal(
            FixedVector2.Zero.Normalize(),
            FixedVector2.Zero);
    }

    [Fact]
    public void Distance_IsCorrect()
    {
        var first =
            new FixedVector2(
                Fixed32.FromInt(0),
                Fixed32.FromInt(0));

        var second =
            new FixedVector2(
                Fixed32.FromInt(3),
                Fixed32.FromInt(4));

        Assert.Equal(
            Fixed32.FromInt(5),
            FixedVector2.Distance(
                first,
                second));
    }

    [Fact]
    public void Lerp_IsCorrect()
    {
        var first =
            new FixedVector2(
                Fixed32.Zero,
                Fixed32.Zero);

        var second =
            new FixedVector2(
                Fixed32.FromInt(10),
                Fixed32.FromInt(20));

        var result =
            FixedVector2.Lerp(
                first,
                second,
                Fixed32.FromFloat(0.5f));

        Assert.Equal(
            Fixed32.FromInt(5),
            result.X);

        Assert.Equal(
            Fixed32.FromInt(10),
            result.Y);
    }
}