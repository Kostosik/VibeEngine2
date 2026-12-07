
using System.Numerics;

namespace Engine.Core.Math;

internal static class GeometryPredicates
{
    public static int Orient2D(Vector2 a, Vector2 b, Vector2 c)
    {
        return GetOrient2DValue(a, b, c).Sign;
    }

    public static double GetSignedArea2D(
        Vector2 a,
        Vector2 b,
        Vector2 c)
    {
        return System.Math.ScaleB(
            (double)GetOrient2DValue(a, b, c),
            -299);
    }

    public static bool TryGetBarycentricCoordinates(
    Vector2 point,
    Vector2 a,
    Vector2 b,
    Vector2 c,
    out double weightA,
    out double weightB,
    out double weightC)
    {
        weightA = 0.0;
        weightB = 0.0;
        weightC = 0.0;

        var ax = ToScaledInteger(a.X);
        var ay = ToScaledInteger(a.Y);

        var abx = ToScaledInteger(b.X) - ax;
        var aby = ToScaledInteger(b.Y) - ay;

        var acx = ToScaledInteger(c.X) - ax;
        var acy = ToScaledInteger(c.Y) - ay;

        var apx = ToScaledInteger(point.X) - ax;
        var apy = ToScaledInteger(point.Y) - ay;

        var denominator = Cross2(abx, aby, acx, acy);

        if (denominator.IsZero)
            return false;

        var numeratorB = Cross2(apx, apy, acx, acy);
        var numeratorC = Cross2(abx, aby, apx, apy);
        var numeratorA = denominator - numeratorB - numeratorC;

        if (denominator.Sign < 0)
        {
            denominator = -denominator;
            numeratorA = -numeratorA;
            numeratorB = -numeratorB;
            numeratorC = -numeratorC;
        }

        weightA = DivideToDoubleSigned(numeratorA, denominator);
        weightB = DivideToDoubleSigned(numeratorB, denominator);
        weightC = DivideToDoubleSigned(numeratorC, denominator);

        return
            double.IsFinite(weightA) &&
            double.IsFinite(weightB) &&
            double.IsFinite(weightC);
    }

    private static double DivideToDoubleSigned(
        BigInteger numerator,
        BigInteger denominator)
    {
        if (numerator.IsZero)
            return 0.0;

        var sign = numerator.Sign;
        var result = DivideToDouble(
            BigInteger.Abs(numerator),
            denominator);

        return sign < 0 ? -result : result;
    }

    private static BigInteger GetOrient2DValue(
        Vector2 a,
        Vector2 b,
        Vector2 c)
    {
        var ax = ToScaledInteger(a.X);
        var ay = ToScaledInteger(a.Y);
        var bx = ToScaledInteger(b.X);
        var by = ToScaledInteger(b.Y);
        var cx = ToScaledInteger(c.X);
        var cy = ToScaledInteger(c.Y);

        return
            (bx - ax) * (cy - ay) -
            (by - ay) * (cx - ax);
    }

    public static bool IsPointOnSegment(
        Vector2 point,
        Vector2 start,
        Vector2 end)
    {
        if (start == end)
            return point == start;

        if (Orient2D(start, end, point) != 0)
            return false;

        return
            point.X >= MathF.Min(start.X, end.X) &&
            point.X <= MathF.Max(start.X, end.X) &&
            point.Y >= MathF.Min(start.Y, end.Y) &&
            point.Y <= MathF.Max(start.Y, end.Y);
    }

    public static bool TryGetSegmentIntersectionParameters(
        Segment2 first,
        Segment2 second,
        out double firstAmount,
        out double secondAmount)
    {
        firstAmount = 0.0;
        secondAmount = 0.0;

        var px = ToScaledInteger(first.Start.X);
        var py = ToScaledInteger(first.Start.Y);

        var qx = ToScaledInteger(second.Start.X);
        var qy = ToScaledInteger(second.Start.Y);

        var rx = ToScaledInteger(first.End.X) - px;
        var ry = ToScaledInteger(first.End.Y) - py;

        var sx = ToScaledInteger(second.End.X) - qx;
        var sy = ToScaledInteger(second.End.Y) - qy;

        var qpx = qx - px;
        var qpy = qy - py;

        var denominator = Cross2(rx, ry, sx, sy);

        if (denominator.IsZero)
            return false;

        var firstNumerator = Cross2(qpx, qpy, sx, sy);
        var secondNumerator = Cross2(qpx, qpy, rx, ry);

        return
            TryGetUnitRatio(
                firstNumerator,
                denominator,
                out firstAmount) &&
            TryGetUnitRatio(
                secondNumerator,
                denominator,
                out secondAmount);
    }

    public static bool AreParallel(
        Segment3 first,
        Segment3 second)
    {
        var u = Difference(first.End, first.Start);
        var v = Difference(second.End, second.Start);

        var cross = Cross3(u, v);

        return
            cross.X.IsZero &&
            cross.Y.IsZero &&
            cross.Z.IsZero;
    }

    public static bool AreCollinear(
        Vector3 point,
        Segment3 segment)
    {
        var direction = Difference(segment.End, segment.Start);
        var offset = Difference(point, segment.Start);

        var cross = Cross3(offset, direction);

        return
            cross.X.IsZero &&
            cross.Y.IsZero &&
            cross.Z.IsZero;
    }

    public static bool IsPointOnSegment(
        Vector3 point,
        Segment3 segment)
    {
        if (segment.IsDegenerate)
            return point == segment.Start;

        if (!AreCollinear(point, segment))
            return false;

        return
            point.X >= MathF.Min(segment.Start.X, segment.End.X) &&
            point.X <= MathF.Max(segment.Start.X, segment.End.X) &&
            point.Y >= MathF.Min(segment.Start.Y, segment.End.Y) &&
            point.Y <= MathF.Max(segment.Start.Y, segment.End.Y) &&
            point.Z >= MathF.Min(segment.Start.Z, segment.End.Z) &&
            point.Z <= MathF.Max(segment.Start.Z, segment.End.Z);
    }

    public static bool TryGetSegmentIntersectionParameters(
        Segment3 first,
        Segment3 second,
        out double firstAmount,
        out double secondAmount)
    {
        firstAmount = 0.0;
        secondAmount = 0.0;

        var u = Difference(first.End, first.Start);
        var v = Difference(second.End, second.Start);
        var r = Difference(second.Start, first.Start);

        var normal = Cross3(u, v);
        var denominator = Dot3(normal, normal);

        if (denominator.IsZero)
            return false;

        // The segments must lie in the same plane.
        if (!Dot3(r, normal).IsZero)
            return false;

        var firstNumerator = Dot3(Cross3(r, v), normal);
        var secondNumerator = Dot3(Cross3(r, u), normal);

        return
            TryGetUnitRatio(
                firstNumerator,
                denominator,
                out firstAmount) &&
            TryGetUnitRatio(
                secondNumerator,
                denominator,
                out secondAmount);
    }

    public static bool AreCollinear(
    Vector3 a,
    Vector3 b,
    Vector3 c)
    {
        var ab = Difference(b, a);
        var ac = Difference(c, a);
        var cross = Cross3(ab, ac);

        return cross.X.IsZero &&
               cross.Y.IsZero &&
               cross.Z.IsZero;
    }

    public static bool IsPointOnTriangle(
        Vector3 point,
        Vector3 a,
        Vector3 b,
        Vector3 c)
    {
        var u = Difference(b, a);
        var v = Difference(c, a);
        var w = Difference(point, a);

        var normal = Cross3(u, v);

        if (normal.X.IsZero &&
            normal.Y.IsZero &&
            normal.Z.IsZero)
        {
            return
                IsPointOnSegment(point, new Segment3(a, b)) ||
                IsPointOnSegment(point, new Segment3(b, c)) ||
                IsPointOnSegment(point, new Segment3(c, a));
        }

        if (!Dot3(w, normal).IsZero)
            return false;

        GetBarycentricNumerators(
            u, v, w,
            out var denominator,
            out var numeratorA,
            out var numeratorB,
            out var numeratorC);

        return AreBarycentricNumeratorsInside(
            denominator,
            numeratorA,
            numeratorB,
            numeratorC);
    }

    public static bool IsProjectionInsideTriangle(
        Vector3 point,
        Vector3 a,
        Vector3 b,
        Vector3 c)
    {
        var u = Difference(b, a);
        var v = Difference(c, a);
        var w = Difference(point, a);

        GetBarycentricNumerators(
            u, v, w,
            out var denominator,
            out var numeratorA,
            out var numeratorB,
            out var numeratorC);

        return AreBarycentricNumeratorsInside(
            denominator,
            numeratorA,
            numeratorB,
            numeratorC);
    }

    public static bool TryGetBarycentricCoordinates(
        Vector3 point,
        Vector3 a,
        Vector3 b,
        Vector3 c,
        out double weightA,
        out double weightB,
        out double weightC)
    {
        weightA = 0.0;
        weightB = 0.0;
        weightC = 0.0;

        var u = Difference(b, a);
        var v = Difference(c, a);
        var w = Difference(point, a);

        GetBarycentricNumerators(
            u, v, w,
            out var denominator,
            out var numeratorA,
            out var numeratorB,
            out var numeratorC);

        if (denominator.IsZero)
            return false;

        if (denominator.Sign < 0)
        {
            denominator = -denominator;
            numeratorA = -numeratorA;
            numeratorB = -numeratorB;
            numeratorC = -numeratorC;
        }

        weightA = DivideSignedToDouble(numeratorA, denominator);
        weightB = DivideSignedToDouble(numeratorB, denominator);
        weightC = DivideSignedToDouble(numeratorC, denominator);

        return
            double.IsFinite(weightA) &&
            double.IsFinite(weightB) &&
            double.IsFinite(weightC);
    }

    private static void GetBarycentricNumerators(
        (BigInteger X, BigInteger Y, BigInteger Z) u,
        (BigInteger X, BigInteger Y, BigInteger Z) v,
        (BigInteger X, BigInteger Y, BigInteger Z) w,
        out BigInteger denominator,
        out BigInteger numeratorA,
        out BigInteger numeratorB,
        out BigInteger numeratorC)
    {
        var d00 = Dot3(u, u);
        var d01 = Dot3(u, v);
        var d11 = Dot3(v, v);
        var d20 = Dot3(w, u);
        var d21 = Dot3(w, v);

        denominator = d00 * d11 - d01 * d01;

        numeratorB = d11 * d20 - d01 * d21;
        numeratorC = d00 * d21 - d01 * d20;
        numeratorA = denominator - numeratorB - numeratorC;
    }

    private static bool AreBarycentricNumeratorsInside(
        BigInteger denominator,
        BigInteger numeratorA,
        BigInteger numeratorB,
        BigInteger numeratorC)
    {
        if (denominator.IsZero)
            return false;

        if (denominator.Sign < 0)
        {
            numeratorA = -numeratorA;
            numeratorB = -numeratorB;
            numeratorC = -numeratorC;
        }

        return
            numeratorA.Sign >= 0 &&
            numeratorB.Sign >= 0 &&
            numeratorC.Sign >= 0;
    }

    private static double DivideSignedToDouble(
        BigInteger numerator,
        BigInteger denominator)
    {
        if (numerator.IsZero)
            return 0.0;

        var result = DivideToDouble(
            BigInteger.Abs(numerator),
            denominator);

        return numerator.Sign < 0 ? -result : result;
    }

    public static bool TryGetSegmentClosestParameters(
    Segment3 first,
    Segment3 second,
    out double firstAmount,
    out double secondAmount)
    {
        firstAmount = 0.0;
        secondAmount = 0.0;

        var u = Difference(first.End, first.Start);
        var v = Difference(second.End, second.Start);
        var w = Difference(first.Start, second.Start);

        var a = Dot3(u, u);
        var b = Dot3(u, v);
        var c = Dot3(v, v);
        var d = Dot3(u, w);
        var e = Dot3(v, w);

        var denominator = a * c - b * b;

        // Parallel or degenerate segments have no unique
        // interior closest-point pair.
        if (denominator.Sign <= 0)
            return false;

        var firstNumerator = b * e - c * d;
        var secondNumerator = a * e - b * d;

        return
            TryGetUnitRatio(
                firstNumerator,
                denominator,
                out firstAmount) &&
            TryGetUnitRatio(
                secondNumerator,
                denominator,
                out secondAmount);
    }

    private static BigInteger Cross2(
        BigInteger ax,
        BigInteger ay,
        BigInteger bx,
        BigInteger by)
    {
        return ax * by - ay * bx;
    }

    private static (
        BigInteger X,
        BigInteger Y,
        BigInteger Z) Difference(Vector3 end, Vector3 start)
    {
        return (
            ToScaledInteger(end.X) - ToScaledInteger(start.X),
            ToScaledInteger(end.Y) - ToScaledInteger(start.Y),
            ToScaledInteger(end.Z) - ToScaledInteger(start.Z));
    }

    private static (
        BigInteger X,
        BigInteger Y,
        BigInteger Z) Cross3(
        (BigInteger X, BigInteger Y, BigInteger Z) a,
        (BigInteger X, BigInteger Y, BigInteger Z) b)
    {
        return (
            a.Y * b.Z - a.Z * b.Y,
            a.Z * b.X - a.X * b.Z,
            a.X * b.Y - a.Y * b.X);
    }

    private static BigInteger Dot3(
        (BigInteger X, BigInteger Y, BigInteger Z) a,
        (BigInteger X, BigInteger Y, BigInteger Z) b)
    {
        return a.X * b.X + a.Y * b.Y + a.Z * b.Z;
    }

    private static bool TryGetUnitRatio(
        BigInteger numerator,
        BigInteger denominator,
        out double result)
    {
        result = 0.0;

        if (denominator.IsZero)
            return false;

        if (denominator.Sign < 0)
        {
            numerator = -numerator;
            denominator = -denominator;
        }

        if (numerator.Sign < 0 || numerator > denominator)
            return false;

        result = DivideToDouble(numerator, denominator);
        return true;
    }

    private static double DivideToDouble(
        BigInteger numerator,
        BigInteger denominator)
    {
        if (numerator.IsZero)
            return 0.0;

        var numeratorShift = (int)System.Math.Max(
            0L,
            numerator.GetBitLength() - 53);

        var denominatorShift = (int)System.Math.Max(
            0L,
            denominator.GetBitLength() - 53);

        var scaledNumerator =
            (double)(numerator >> numeratorShift);

        var scaledDenominator =
            (double)(denominator >> denominatorShift);

        return System.Math.ScaleB(
            scaledNumerator / scaledDenominator,
            numeratorShift - denominatorShift);
    }

    private static BigInteger ToScaledInteger(float value)
    {
        if (!float.IsFinite(value))
            throw new ArgumentOutOfRangeException(nameof(value));

        var bits = BitConverter.SingleToInt32Bits(value);
        var exponent = (bits >> 23) & 0xFF;
        var fraction = bits & 0x7FFFFF;

        BigInteger significand;
        var shift = 0;

        if (exponent == 0)
        {
            // Subnormal: value = fraction * 2^-149.
            significand = fraction;
        }
        else
        {
            // Normal: value = significand * 2^(exponent - 150).
            significand = fraction | (1 << 23);
            shift = exponent - 1;
        }

        var scaled = significand << shift;

        return (bits & int.MinValue) != 0
            ? -scaled
            : scaled;
    }
}
