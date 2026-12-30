using System.Numerics;
using Engine.Core.Math;

namespace Engine.Physics.Queries;

// All predicates operate on the actual Q16.16 geometry, without rounding
// intermediate positions to Fixed32. Widened products are exact.
internal static class ShapeCastMath2D
{
    internal const long TimeScale = 1L << 48;

    internal readonly record struct RawVector(long X, long Y)
    {
        public RawVector(FixedVector2 value) : this(value.X.RawValue, value.Y.RawValue) { }
        public static RawVector operator -(RawVector a, RawVector b) => new(a.X - b.X, a.Y - b.Y);
        public static RawVector operator -(RawVector a) => new(-a.X, -a.Y);
        public RawVector Outward => new(Y, -X);
        public Int128 Dot(RawVector b) => (Int128)X * b.X + (Int128)Y * b.Y;
        public Int128 Cross(RawVector b) => (Int128)X * b.Y - (Int128)Y * b.X;
    }

    internal readonly record struct TimeBracket(long Lower, long Upper);

    internal readonly record struct Rational(Int128 Numerator, Int128 Denominator)
    {
        public static Rational Zero => new(0, 1);
        public static Rational One => new(1, 1);
        public int CompareTo(Rational other)
        {
            try
            {
                return checked(Numerator * other.Denominator).CompareTo(
                    checked(other.Numerator * Denominator));
            }
            catch (OverflowException)
            {
                return ((BigInteger)Numerator * other.Denominator).CompareTo(
                    (BigInteger)other.Numerator * Denominator);
            }
        }

        public TimeBracket Bracket()
        {
            var scaled = Numerator * TimeScale;
            var lower = (long)(scaled / Denominator);
            return new(lower, lower + (scaled % Denominator == 0 ? 0 : 1));
        }
    }

    // Smallest quadratic root (N - sqrt(K)) / D, D > 0.
    internal readonly struct Root
    {
        private readonly Int128 _n;
        private readonly Int128 _d;
        private readonly UInt128 _k;
        private readonly Int128 _sqrt;
        private readonly bool _exact;

        public Root(Int128 n, Int128 d, UInt128 k)
        {
            _n = n;
            _d = d;
            _k = k;
            var sqrt = Sqrt(k);
            _sqrt = (Int128)sqrt;
            _exact = sqrt * sqrt == k;
        }

        public int CompareTo(Rational other)
        {
            // Compare N*q - D*p to sqrt(K)*q, before squaring.
            try
            {
                var e = checked(_n * other.Denominator - _d * other.Numerator);
                var low = checked(_sqrt * other.Denominator);
                if (_exact || e <= low)
                    return _exact ? e.CompareTo(low) : -1;
                if (e >= checked(low + other.Denominator))
                    return 1;

                return checked((UInt128)e * (UInt128)e).CompareTo(
                    checked(_k * (UInt128)other.Denominator * (UInt128)other.Denominator));
            }
            catch (OverflowException)
            {
                var e = (BigInteger)_n * other.Denominator - (BigInteger)_d * other.Numerator;
                if (e.Sign < 0)
                    return -1;
                var q = (BigInteger)other.Denominator;
                return (e * e).CompareTo((BigInteger)_k * q * q);
            }
        }

        public TimeBracket Bracket()
        {
            if (_exact)
                return new Rational(_n - _sqrt, _d).Bracket();

            // Integer square-root bounds substantially narrow the search.
            var low = (long)Int128.Max(0, (_n - _sqrt - 1) * TimeScale / _d);
            var high = (long)Int128.Min(TimeScale, ((_n - _sqrt) * TimeScale + _d - 1) / _d);
            while (low < high)
            {
                var mid = low + (high - low) / 2;
                if (CompareTo(new Rational(mid, TimeScale)) <= 0)
                    high = mid;
                else
                    low = mid + 1;
            }

            return new(low - 1, low);
        }
    }

    internal static UInt128 Sqrt(UInt128 value)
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
                result >>= 1;
            bit >>= 2;
        }

        return result;
    }

    internal static int CompareSquare(Int128 value, UInt128 square)
    {
        var absolute = (UInt128)Int128.Abs(value);
        if (absolute != 0 && absolute > square / absolute)
            return 1;
        return (absolute * absolute).CompareTo(square);
    }

    // Q48 circle contact vectors may be wider than a long. Preserve their
    // direction with at most 45 magnitude bits; this bounds the largest products
    // of a dot-product projection of any Fixed32 displacement below Int128.
    internal static RawVector MotionDirection(Int128 x, Int128 y)
    {
        var max = Int128.Max(Int128.Abs(x), Int128.Abs(y));
        var shift = max > ((Int128)1 << 44) ? (int)Int128.Log2(max) - 44 : 0;
        // Truncate magnitudes symmetrically, keeping the sign under reflections.
        static long Shift(Int128 value, int shift) =>
            (long)(value < 0 ? -(Int128.Abs(value) >> shift) : value >> shift);
        return new(Shift(x, shift), Shift(y, shift));
    }

    internal static FixedVector2 Normal(RawVector v) => Normal(v.X, v.Y);

    internal static FixedVector2 Normal(Int128 x, Int128 y)
    {
        if (x == 0)
            return new(Fixed32.Zero, Fixed32.FromInt(y.CompareTo(0)));
        if (y == 0)
            return new(Fixed32.FromInt(x.CompareTo(0)), Fixed32.Zero);

        var max = Int128.Max(Int128.Abs(x), Int128.Abs(y));

        // Normalize at high precision, including vectors shorter than one unit.
        while (max > ((Int128)1 << 60))
        {
            x >>= 1;
            y >>= 1;
            max >>= 1;
        }
        while (max < ((Int128)1 << 59))
        {
            x <<= 1;
            y <<= 1;
            max <<= 1;
        }

        var length = (Int128)Sqrt((UInt128)(x * x + y * y));
        return new FixedVector2(Fixed32.FromRaw(Round(x)), Fixed32.FromRaw(Round(y)));

        int Round(Int128 component)
        {
            var magnitude = (Int128.Abs(component) * 65536 + length / 2) / length;
            return (int)(component < 0 ? -magnitude : magnitude);
        }
    }
}
