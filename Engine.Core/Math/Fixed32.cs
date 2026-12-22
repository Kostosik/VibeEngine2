namespace Engine.Core.Math;
/// <summary>
/// Deterministic Q16.16 fixed-point number.
/// Arithmetic uses integer operations only.
/// Multiplication, division and ratios round to nearest,
/// with midpoint values rounded away from zero.
/// </summary>
/// <remarks>
/// Overflow of the result throws
/// <see cref="OverflowException"/>.
/// Square root rounds down.
/// Floating-point conversions are intended for
/// presentation and external API boundaries.
/// </remarks>
public readonly struct Fixed32 :
    IEquatable<Fixed32>,
    IComparable<Fixed32>
{
    private const int FractionBits = 16;
    private const long Scale = 1L << FractionBits;

    public int RawValue =>
    _raw;
    private readonly int _raw;

    public static bool NearlyEqual(
        Fixed32 left,
        Fixed32 right,
        Fixed32 tolerance)
    {
        if (tolerance._raw < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(tolerance));
        }

        var difference =
            (long)left._raw - right._raw;

        return System.Math.Abs(difference) <= tolerance._raw;
    }

    internal static Fixed32 FromScaledProduct(Int128 value)
    {
        var quotient = value / Scale;
        var remainder = value % Scale;

        if (System.Math.Abs((long)remainder) * 2 >= Scale)
        {
            quotient += value < 0 ? -1 : 1;
        }

        return FromRaw(checked((int)quotient));
    }

    internal static Fixed32 FromDoubleScaledProduct(
    Int128 value)
    {
        const long scaleSquared = Scale * Scale;

        var quotient = value / scaleSquared;
        var remainder = value % scaleSquared;

        if (Int128.Abs(remainder) * 2 >= scaleSquared)
        {
            quotient += value < 0 ? -1 : 1;
        }

        return FromRaw(
            checked((int)quotient));
    }

    internal static UInt128 GetNormalizationLength(
    Fixed32 x,
    Fixed32 y,
    Fixed32 z = default,
    Fixed32 w = default)
    {
        var squaredSum =
            SquareRaw(x._raw) +
            SquareRaw(y._raw) +
            SquareRaw(z._raw) +
            SquareRaw(w._raw);

        return IntegerSqrtWide(
            squaredSum << (FractionBits * 2));
    }
    internal static Fixed32 DistanceFromRawDifferences(
    long x,
    long y,
    long z = 0)
    {
        var squaredSum =
            (Int128)x * x +
            (Int128)y * y +
            (Int128)z * z;

        var result =
            IntegerSqrtWide((UInt128)squaredSum);

        return FromRaw(checked((int)result));
    }

    internal static Fixed32 DistanceSquaredFromRawDifferences(
        long x,
        long y,
        long z = 0)
    {
        return FromScaledProduct(
            (Int128)x * x +
            (Int128)y * y +
            (Int128)z * z);
    }

    internal static Fixed32 NormalizeComponent(
        Fixed32 value,
        UInt128 scaledLength)
    {
        if (scaledLength == 0)
            return Zero;

        var numerator =
            (Int128)value._raw * Scale * Scale;

        var denominator = (Int128)scaledLength;

        var quotient = numerator / denominator;
        var remainder = numerator % denominator;

        if (Int128.Abs(remainder) * 2 >= denominator)
        {
            quotient += numerator < 0 ? -1 : 1;
        }

        return FromRaw(checked((int)quotient));
    }

    internal static Fixed32 LerpComponent(
        Fixed32 from,
        Fixed32 to,
        Fixed32 amount)
    {
        var difference =
            (long)to._raw - from._raw;

        var numerator =
            (Int128)from._raw * Scale +
            (Int128)difference * amount._raw;

        return FromScaledProduct(numerator);
    }

    private Fixed32(int raw)
    {
        _raw = raw;
    }

    public static Fixed32 FromRaw(int rawValue)
    {
        return new Fixed32(rawValue);
    }

    public static Fixed32 Zero =>
        new(0);

    public static Fixed32 One =>
        new((int)Scale);
    public static Fixed32 Half => new((int)(Scale / 2));

    public static Fixed32 Epsilon => new(1);

    public static Fixed32 MinValue => new(int.MinValue);

    public static Fixed32 MaxValue => new(int.MaxValue);

    public bool IsZero => _raw == 0;
    public static Fixed32 Pi =>
    new(205887);

    public static Fixed32 HalfPi =>
        new(102943);

    public static Fixed32 TwoPi =>
        new(411774);

    public static Fixed32 Sin(
    Fixed32 angle)
    {
        var raw =
            angle._raw %
            TwoPi._raw;

        if (raw > Pi._raw)
            raw -= TwoPi._raw;
        else if (raw < -Pi._raw)
            raw += TwoPi._raw;

        if (raw > HalfPi._raw)
        {
            raw =
                Pi._raw -
                raw;
        }
        else if (raw < -HalfPi._raw)
        {
            raw =
                -Pi._raw -
                raw;
        }

        var x =
            new Fixed32(raw);

        var x2 =
            x * x;

        var x3 =
            x2 * x;

        var x5 =
            x3 * x2;

        var x7 =
            x5 * x2;

        return
            x
            - x3 * FromRatio(1, 6)
            + x5 * FromRatio(1, 120)
            - x7 * FromRatio(1, 5040);
    }

    public static Fixed32 Cos(
        Fixed32 angle)
    {
        var raw =
            angle._raw %
            TwoPi._raw;

        if (raw > Pi._raw)
            raw -= TwoPi._raw;
        else if (raw < -Pi._raw)
            raw += TwoPi._raw;

        var sign = 1;

        if (raw > HalfPi._raw)
        {
            raw =
                Pi._raw -
                raw;

            sign = -1;
        }
        else if (raw < -HalfPi._raw)
        {
            raw =
                -Pi._raw -
                raw;

            sign = -1;
        }

        var x =
            new Fixed32(raw);

        var x2 =
            x * x;

        var x4 =
            x2 * x2;

        var x6 =
            x4 * x2;

        var x8 =
            x4 * x4;

        var result =
            One
            - x2 * FromRatio(1, 2)
            + x4 * FromRatio(1, 24)
            - x6 * FromRatio(1, 720)
            + x8 * FromRatio(1, 40320);

        return sign > 0
            ? result
            : -result;
    }

    public static Fixed32 FromInt(
        int value)
    {
        return new(
            checked(value * (int)Scale));
    }

    public static Fixed32 FromFloat(float value)
    {
        return FromDouble(value);
    }

    public static Fixed32 FromDouble(double value)
    {
        if (!double.IsFinite(value))
            throw new ArgumentOutOfRangeException(nameof(value));

        var scaled = value * Scale;

        var rounded = System.Math.Round(
            scaled,
            MidpointRounding.AwayFromZero);

        if (rounded < int.MinValue ||
            rounded > int.MaxValue)
        {
            throw new OverflowException();
        }

        return new Fixed32(
            checked((int)rounded));
    }

    public int ToInt()
    {
        return _raw / (int)Scale;
    }

    public float ToFloat()
    {
        return _raw / (float)Scale;
    }
    public double ToDouble()
    {
        return _raw / (double)Scale;
    }
    public static Fixed32 operator +(
        Fixed32 left,
        Fixed32 right)
    {
        return new(
            checked(left._raw + right._raw));
    }

    public static Fixed32 operator -(
        Fixed32 left,
        Fixed32 right)
    {
        return new(
            checked(left._raw - right._raw));
    }

    public static Fixed32 operator *(
        Fixed32 left,
        Fixed32 right)
    {
        var product =
            (long)left._raw * right._raw;

        return new Fixed32(
            checked((int)DivideRounded(product, Scale)));
    }

    public static Fixed32 operator /(
        Fixed32 left,
        Fixed32 right)
    {
        if (right._raw == 0)
            throw new DivideByZeroException();

        var numerator =
            (long)left._raw << FractionBits;

        return new Fixed32(
            checked((int)DivideRounded(
                numerator,
                right._raw)));
    }

    public static Fixed32 operator -(
        Fixed32 value)
    {
        return new(
            checked(-value._raw));
    }

    public static bool operator ==(
        Fixed32 left,
        Fixed32 right)
    {
        return left._raw == right._raw;
    }

    public static bool operator !=(
        Fixed32 left,
        Fixed32 right)
    {
        return left._raw != right._raw;
    }

    public static bool operator <(
        Fixed32 left,
        Fixed32 right)
    {
        return left._raw < right._raw;
    }

    public static bool operator >(
        Fixed32 left,
        Fixed32 right)
    {
        return left._raw > right._raw;
    }

    public static bool operator <=(
        Fixed32 left,
        Fixed32 right)
    {
        return left._raw <= right._raw;
    }

    public static bool operator >=(
        Fixed32 left,
        Fixed32 right)
    {
        return left._raw >= right._raw;
    }

    public bool Equals(
        Fixed32 other)
    {
        return _raw == other._raw;
    }

    public override bool Equals(
        object? obj)
    {
        return obj is Fixed32 other &&
               Equals(other);
    }

    public override int GetHashCode()
    {
        return _raw;
    }

    public int CompareTo(
        Fixed32 other)
    {
        return _raw.CompareTo(
            other._raw);
    }

    public override string ToString()
    {
        return ToFloat().ToString(
            System.Globalization.CultureInfo.InvariantCulture);
    }

    public static Fixed32 Abs(
    Fixed32 value)
    {
        return new(
            System.Math.Abs(value._raw));
    }

    public static Fixed32 Min(
        Fixed32 left,
        Fixed32 right)
    {
        return left._raw < right._raw
            ? left
            : right;
    }

    public static Fixed32 Max(
        Fixed32 left,
        Fixed32 right)
    {
        return left._raw > right._raw
            ? left
            : right;
    }

    public static Fixed32 Sqrt(
        Fixed32 value)
    {
        if (value._raw < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(value),
                "Cannot calculate square root of a negative value.");
        }

        if (value._raw == 0)
            return Zero;

        var scaled =
            ((long)value._raw) << FractionBits;

        var result =
            IntegerSqrt(scaled);

        return new(
            checked((int)result));
    }

    private static long IntegerSqrt(
        long value)
    {
        long result = 0;
        long bit = 1L << 62;

        while (bit > value)
        {
            bit >>= 2;
        }

        while (bit != 0)
        {
            if (value >= result + bit)
            {
                value -= result + bit;

                result =
                    (result >> 1) + bit;
            }
            else
            {
                result >>= 1;
            }

            bit >>= 2;
        }

        return result;
    }

    public static Fixed32 Clamp(
    Fixed32 value,
    Fixed32 min,
    Fixed32 max)
    {
        if (min > max)
        {
            throw new ArgumentException(
                "Minimum value cannot be greater than maximum value.");
        }

        if (value < min)
            return min;

        if (value > max)
            return max;

        return value;
    }

    private static long DivideRounded(
    long numerator,
    long denominator)
    {
        if (denominator == 0)
            throw new DivideByZeroException();

        var negative =
            (numerator < 0) != (denominator < 0);

        var absoluteNumerator =
            numerator < 0 ? -numerator : numerator;

        var absoluteDenominator =
            denominator < 0 ? -denominator : denominator;

        var quotient =
            absoluteNumerator / absoluteDenominator;

        var remainder =
            absoluteNumerator % absoluteDenominator;

        if (remainder * 2 >= absoluteDenominator)
            quotient++;

        return negative ? -quotient : quotient;
    }

    internal static Fixed32 SqrtSumSquares(
    Fixed32 x,
    Fixed32 y,
    Fixed32 z = default,
    Fixed32 w = default)
    {
        var squaredSum =
            SquareRaw(x._raw) +
            SquareRaw(y._raw) +
            SquareRaw(z._raw) +
            SquareRaw(w._raw);

        var result = IntegerSqrtWide(squaredSum);

        return new Fixed32(
            checked((int)result));
    }

    private static UInt128 SquareRaw(int raw)
    {
        var absolute = (ulong)(
            raw < 0
                ? -(long)raw
                : raw);

        return (UInt128)absolute * absolute;
    }

    private static UInt128 IntegerSqrtWide(UInt128 value)
    {
        UInt128 result = 0;
        UInt128 bit = (UInt128)1 << 126;

        while (bit > value)
            bit >>= 2;

        while (bit != 0)
        {
            if (value >= result + bit)
            {
                value -= result + bit;
                result = (result >> 1) + bit;
            }
            else
            {
                result >>= 1;
            }

            bit >>= 2;
        }

        return result;
    }

    public static Fixed32 FromRatio(
        int numerator,
        int denominator)
    {
        if (denominator == 0)
            throw new DivideByZeroException();

        var scaledNumerator =
            (long)numerator * Scale;

        return new Fixed32(
            checked((int)DivideRounded(
                scaledNumerator,
                denominator)));
    }

    public int CeilingToInt()
    {
        var result = _raw / Scale;

        if (_raw > 0 && _raw % Scale != 0)
            result++;

        return checked((int)result);
    }

    public int RoundToInt()
    {
        return checked((int)DivideRounded(
            _raw,
            Scale));
    }

    public static int Sign(Fixed32 value)
    {
        return value._raw.CompareTo(0);
    }

    public int FloorToInt()
    {
        const long scale =
            1L << 16;

        var raw =
            (long)_raw;

        if (raw >= 0)
        {
            return (int)(raw / scale);
        }

        return (int)(
            -(
                (-raw + scale - 1) /
                scale));
    }
}