
namespace Engine.Core.Math;

public readonly record struct Segment3
{
    public Segment3(Vector3 start, Vector3 end)
    {
        if (!start.IsFinite)
            throw new ArgumentOutOfRangeException(nameof(start));

        if (!end.IsFinite)
            throw new ArgumentOutOfRangeException(nameof(end));

        Start = start;
        End = end;
    }

    public Vector3 Start { get; }

    public Vector3 End { get; }

    public bool IsValid =>
        Start.IsFinite && End.IsFinite;

    public bool IsDegenerate => Start == End;

    public double LengthSquared
    {
        get
        {
            var dx = (double)End.X - Start.X;
            var dy = (double)End.Y - Start.Y;
            var dz = (double)End.Z - Start.Z;

            return dx * dx + dy * dy + dz * dz;
        }
    }

    public double Length => System.Math.Sqrt(LengthSquared);

    public Vector3 Midpoint => new(
        (float)(((double)Start.X + End.X) * 0.5),
        (float)(((double)Start.Y + End.Y) * 0.5),
        (float)(((double)Start.Z + End.Z) * 0.5));

    /// <summary>
    /// Returns a point along the segment.
    /// Amount must be in the range [0, 1].
    /// </summary>
    public Vector3 GetPoint(double amount)
    {
        if (!double.IsFinite(amount) || amount < 0.0 || amount > 1.0)
            throw new ArgumentOutOfRangeException(nameof(amount));

        return new Vector3(
            (float)((double)Start.X +
                ((double)End.X - Start.X) * amount),

            (float)((double)Start.Y +
                ((double)End.Y - Start.Y) * amount),

            (float)((double)Start.Z +
                ((double)End.Z - Start.Z) * amount));
    }

    public Vector3 ClosestPoint(Vector3 point)
    {
        if (!IsValid)
            throw new InvalidOperationException("Segment is not initialized.");

        if (!point.IsFinite)
            throw new ArgumentOutOfRangeException(nameof(point));

        return GetPoint(GetClosestAmount(point));
    }


    public double DistanceSquaredTo(Vector3 point)
    {
        if (!IsValid)
            throw new InvalidOperationException("Segment is not initialized.");

        if (!point.IsFinite)
            throw new ArgumentOutOfRangeException(nameof(point));

        var amount = GetClosestAmount(point);

        var closestX =
            (double)Start.X + ((double)End.X - Start.X) * amount;

        var closestY =
            (double)Start.Y + ((double)End.Y - Start.Y) * amount;

        var closestZ =
            (double)Start.Z + ((double)End.Z - Start.Z) * amount;

        var dx = (double)point.X - closestX;
        var dy = (double)point.Y - closestY;
        var dz = (double)point.Z - closestZ;

        return dx * dx + dy * dy + dz * dz;
    }

    public double DistanceTo(Vector3 point)
    {
        return System.Math.Sqrt(DistanceSquaredTo(point));
    }

    /// <summary>
    /// Returns true when the segment intersects or touches the sphere.
    /// </summary>
    public bool Intersects(Sphere3 sphere)
    {
        if (!IsValid)
            throw new InvalidOperationException("Segment is not initialized.");

        if (!sphere.IsValid)
            return false;

        return DistanceSquaredTo(sphere.Center) <=
               (double)sphere.Radius * sphere.Radius;
    }


    public Bounds3 GetBounds()
    {
        if (!IsValid)
            throw new InvalidOperationException("Segment is not initialized.");

        return new Bounds3(
            Vector3.Min(Start, End),
            Vector3.Max(Start, End));
    }

    public Segment3 Translate(Vector3 offset)
    {
        if (!offset.IsFinite)
            throw new ArgumentOutOfRangeException(nameof(offset));

        return new Segment3(
            TranslatePoint(Start, offset),
            TranslatePoint(End, offset));
    }

    private double GetClosestAmount(Vector3 point)
    {
        var dx = (double)End.X - Start.X;
        var dy = (double)End.Y - Start.Y;
        var dz = (double)End.Z - Start.Z;

        var lengthSquared =
            dx * dx + dy * dy + dz * dz;

        if (lengthSquared == 0.0)
            return 0.0;

        var px = (double)point.X - Start.X;
        var py = (double)point.Y - Start.Y;
        var pz = (double)point.Z - Start.Z;

        var amount =
            (px * dx + py * dy + pz * dz) / lengthSquared;

        return System.Math.Clamp(amount, 0.0, 1.0);
    }

    private static Vector3 TranslatePoint(
        Vector3 point,
        Vector3 offset)
    {
        var result = new Vector3(
            (float)((double)point.X + offset.X),
            (float)((double)point.Y + offset.Y),
            (float)((double)point.Z + offset.Z));

        if (!result.IsFinite)
        {
            throw new InvalidOperationException(
                "Segment translation produced non-finite coordinates.");
        }

        return result;
    }
}
