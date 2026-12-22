using Engine.Core.Math;

namespace Engine.Tests.Math;

public sealed class Fixed32Tests
{
    [Theory]
    [InlineData(1, 1)]
    [InlineData(-1, -1)]
    [InlineData(3, 2)]
    [InlineData(-3, -2)]
    public void FromFloat_MidpointRoundsAwayFromZero(
    int halfRawUnits,
    int expectedRaw)
    {
        var value = halfRawUnits / 131072f;

        Assert.Equal(
            expectedRaw,
            Fixed32.FromFloat(value).RawValue);
    }

    [Fact]
    public void NearlyEqual_HandlesExtremeValues()
    {
        Assert.False(Fixed32.NearlyEqual(
            Fixed32.MinValue,
            Fixed32.MaxValue,
            Fixed32.MaxValue));

        Assert.True(Fixed32.NearlyEqual(
            Fixed32.MinValue,
            Fixed32.MinValue + Fixed32.Epsilon,
            Fixed32.Epsilon));
    }

    [Fact]
    public void NearlyEqual_RejectsNegativeTolerance()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => Fixed32.NearlyEqual(
                Fixed32.Zero,
                Fixed32.Zero,
                -Fixed32.Epsilon));
    }

    [Fact]
    public void ArithmeticOverflow_Throws()
    {
        Assert.Throws<OverflowException>(
            () => Fixed32.MaxValue + Fixed32.Epsilon);

        Assert.Throws<OverflowException>(
            () => Fixed32.MinValue - Fixed32.Epsilon);

        Assert.Throws<OverflowException>(
            () => Fixed32.MaxValue * Fixed32.FromInt(2));

        Assert.Throws<OverflowException>(
            () => Fixed32.One / Fixed32.Epsilon);

        Assert.Throws<OverflowException>(
            () => -Fixed32.MinValue);

        Assert.Throws<OverflowException>(
            () => Fixed32.Abs(Fixed32.MinValue));
    }

    [Fact]
    public void FromDouble_HandlesBoundaries()
    {
        Assert.Equal(
            Fixed32.MinValue,
            Fixed32.FromDouble(-32768d));

        Assert.Equal(
            Fixed32.MaxValue,
            Fixed32.FromDouble(Fixed32.MaxValue.ToDouble()));

        Assert.Throws<OverflowException>(
            () => Fixed32.FromDouble(32768d));

        Assert.Throws<ArgumentOutOfRangeException>(
            () => Fixed32.FromDouble(double.NaN));

        Assert.Throws<ArgumentOutOfRangeException>(
            () => Fixed32.FromDouble(double.PositiveInfinity));
    }

    [Fact]
    public void Trigonometry_HasBoundedError()
    {
        const double tolerance = 0.001;

        var maxSinError = 0d;
        var maxCosError = 0d;

        for (var raw = -Fixed32.Pi.RawValue;
             raw <= Fixed32.Pi.RawValue;
             raw += 64)
        {
            var angle = Fixed32.FromRaw(raw);
            var radians = angle.ToDouble();

            var sinError = System.Math.Abs(
                Fixed32.Sin(angle).ToDouble() -
                System.Math.Sin(radians));

            var cosError = System.Math.Abs(
                Fixed32.Cos(angle).ToDouble() -
                System.Math.Cos(radians));

            maxSinError = System.Math.Max(
                maxSinError, sinError);

            maxCosError = System.Math.Max(
                maxCosError, cosError);
        }

        Assert.True(
            maxSinError <= tolerance,
            $"Maximum Sin error: {maxSinError:R}");

        Assert.True(
            maxCosError <= tolerance,
            $"Maximum Cos error: {maxCosError:R}");
    }

    [Theory]
    [InlineData(1.75, 1, 2, 2)]
    [InlineData(-1.75, -2, -1, -2)]
    [InlineData(1.5, 1, 2, 2)]
    [InlineData(-1.5, -2, -1, -2)]
    public void IntegerRounding_IsConsistent(
        double input,
        int floor,
        int ceiling,
        int rounded)
    {
        var value = Fixed32.FromDouble(input);

        Assert.Equal(floor, value.FloorToInt());
        Assert.Equal(ceiling, value.CeilingToInt());
        Assert.Equal(rounded, value.RoundToInt());
    }

    [Theory]
    [InlineData(1, 3, 21845)]
    [InlineData(-1, 3, -21845)]
    [InlineData(2, 3, 43691)]
    [InlineData(-2, 3, -43691)]
    [InlineData(1, 131072, 1)]
    [InlineData(-1, 131072, -1)]
    public void FromRatio_RoundsToNearest(
    int numerator,
    int denominator,
    int expectedRaw)
    {
        var result =
            Fixed32.FromRatio(numerator, denominator);

        Assert.Equal(expectedRaw, result.RawValue);
    }

    [Theory]
    [InlineData(1, 131072, 1)]
    [InlineData(-1, 131072, -1)]
    [InlineData(1, -131072, -1)]
    [InlineData(-1, -131072, 1)]
    [InlineData(1, 262144, 0)]
    [InlineData(-1, 262144, 0)]
    [InlineData(2, 196608, 1)]
    [InlineData(-2, 196608, -1)]
    public void Division_RoundsToNearest(
    int leftRaw,
    int rightRaw,
    int expectedRaw)
    {
        var result =
            Fixed32.FromRaw(leftRaw) /
            Fixed32.FromRaw(rightRaw);

        Assert.Equal(expectedRaw, result.RawValue);
    }

    [Theory]
    [InlineData(1, 32768, 1)]
    [InlineData(-1, 32768, -1)]
    [InlineData(1, -32768, -1)]
    [InlineData(-1, -32768, 1)]
    [InlineData(1, 16384, 0)]
    [InlineData(-1, 16384, 0)]
    [InlineData(1, 49152, 1)]
    [InlineData(-1, 49152, -1)]
    public void Multiplication_RoundsToNearest(
    int leftRaw,
    int rightRaw,
    int expectedRaw)
    {
        var result =
            Fixed32.FromRaw(leftRaw) *
            Fixed32.FromRaw(rightRaw);

        Assert.Equal(expectedRaw, result.RawValue);
    }

    [Fact]
    public void Addition_IsCorrect()
    {
        var a =
            Fixed32.FromFloat(1.5f);

        var b =
            Fixed32.FromFloat(2.25f);

        var result =
            a + b;

        Assert.Equal(
            3.75f,
            result.ToFloat());
    }

    [Fact]
    public void FloorToInt_IntMinValue_IsCorrect()
    {
        var value =
            Fixed32.FromFloat(
                -32768.0f);

        Assert.Equal(
            -32768,
            value.FloorToInt());
    }

    [Fact]
    public void Multiplication_IsCorrect()
    {
        var a =
            Fixed32.FromFloat(1.5f);

        var b =
            Fixed32.FromFloat(2.0f);

        var result =
            a * b;

        Assert.Equal(
            3.0f,
            result.ToFloat());
    }

    [Fact]
    public void Division_IsCorrect()
    {
        var a =
            Fixed32.FromFloat(3.0f);

        var b =
            Fixed32.FromFloat(2.0f);

        var result =
            a / b;

        Assert.Equal(
            1.5f,
            result.ToFloat());
    }

    [Fact]
    public void SameValues_AreEqual()
    {
        var a =
            Fixed32.FromInt(10);

        var b =
            Fixed32.FromInt(10);

        Assert.Equal(a, b);
    }

    [Fact]
    public void DivisionByZero_Throws()
    {
        var value =
            Fixed32.FromInt(10);

        Assert.Throws<DivideByZeroException>(
            () => value / Fixed32.Zero);
    }

    [Fact]
    public void Sqrt_IsCorrect()
    {
        var value =
            Fixed32.FromInt(9);

        var result =
            Fixed32.Sqrt(value);

        Assert.Equal(
            Fixed32.FromInt(3),
            result);
    }

    [Fact]
    public void Sqrt_HandlesFraction()
    {
        var value =
            Fixed32.FromFloat(2.25f);

        var result =
            Fixed32.Sqrt(value);

        Assert.Equal(
            Fixed32.FromFloat(1.5f),
            result);
    }

    [Fact]
    public void Sqrt_Zero_IsZero()
    {
        Assert.Equal(
            Fixed32.Zero,
            Fixed32.Sqrt(Fixed32.Zero));
    }

    [Fact]
    public void Sqrt_Negative_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => Fixed32.Sqrt(
                Fixed32.FromInt(-1)));
    }

    [Fact]
    public void Trigonometry_CardinalAnglesAreAccurate()
    {
        var tolerance = Fixed32.FromRatio(1, 1000);

        Assert.Equal(
            Fixed32.Zero,
            Fixed32.Sin(Fixed32.Zero));

        Assert.Equal(
            Fixed32.One,
            Fixed32.Cos(Fixed32.Zero));

        Assert.True(Fixed32.NearlyEqual(
            Fixed32.Sin(Fixed32.HalfPi),
            Fixed32.One,
            tolerance));

        Assert.True(Fixed32.NearlyEqual(
            Fixed32.Cos(Fixed32.HalfPi),
            Fixed32.Zero,
            tolerance));

        Assert.Equal(
            Fixed32.Zero,
            Fixed32.Sin(Fixed32.Pi));

        Assert.Equal(
            -Fixed32.One,
            Fixed32.Cos(Fixed32.Pi));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(32768)]
    [InlineData(65536)]
    [InlineData(102943)]
    [InlineData(102944)]
    [InlineData(205887)]
    public void Trigonometry_PreservesSymmetryAndPeriodicity(
    int raw)
    {
        var angle = Fixed32.FromRaw(raw);

        Assert.Equal(
            Fixed32.Sin(angle),
            -Fixed32.Sin(-angle));

        Assert.Equal(
            Fixed32.Cos(angle),
            Fixed32.Cos(-angle));

        Assert.Equal(
            Fixed32.Sin(angle),
            Fixed32.Sin(angle + Fixed32.TwoPi));

        Assert.Equal(
            Fixed32.Cos(angle),
            Fixed32.Cos(angle + Fixed32.TwoPi));
    }
}