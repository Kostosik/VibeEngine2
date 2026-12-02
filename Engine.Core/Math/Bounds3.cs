namespace Engine.Core.Math;

public readonly record struct Bounds3
{
    public Bounds3(Vector3 min, Vector3 max)
    {
        if (!min.IsFinite)
            throw new ArgumentOutOfRangeException(nameof(min));

        if (!max.IsFinite)
            throw new ArgumentOutOfRangeException(nameof(max));

        if (max.X < min.X ||
            max.Y < min.Y ||
            max.Z < min.Z)
        {
            throw new ArgumentException(
                "Max cannot be less than Min.",
                nameof(max));
        }

        Min = min;
        Max = max;
    }

    public Vector3 Min { get; }

    public Vector3 Max { get; }

    public Vector3 Center => new(
        (float)(((double)Min.X + Max.X) * 0.5),
        (float)(((double)Min.Y + Max.Y) * 0.5),
        (float)(((double)Min.Z + Max.Z) * 0.5));

    public Vector3 Extents => new(
        (float)(((double)Max.X - Min.X) * 0.5),
        (float)(((double)Max.Y - Min.Y) * 0.5),
        (float)(((double)Max.Z - Min.Z) * 0.5));

    public bool Contains(Vector3 point)
    {
        return
            point.X >= Min.X && point.X <= Max.X &&
            point.Y >= Min.Y && point.Y <= Max.Y &&
            point.Z >= Min.Z && point.Z <= Max.Z;
    }

    public bool Contains(Bounds3 other)
    {
        return
            other.Min.X >= Min.X &&
            other.Max.X <= Max.X &&
            other.Min.Y >= Min.Y &&
            other.Max.Y <= Max.Y &&
            other.Min.Z >= Min.Z &&
            other.Max.Z <= Max.Z;
    }

    public bool Intersects(Bounds3 other)
    {
        return
            Min.X <= other.Max.X &&
            Max.X >= other.Min.X &&
            Min.Y <= other.Max.Y &&
            Max.Y >= other.Min.Y &&
            Min.Z <= other.Max.Z &&
            Max.Z >= other.Min.Z;
    }

    public Vector3 ClosestPoint(Vector3 point)
    {
        return Vector3.Clamp(point, Min, Max);
    }

    public Bounds3 Translate(Vector3 offset)
    {
        return new Bounds3(
            Min + offset,
            Max + offset);
    }

    public Bounds3 Expand(float amount)
    {
        if (!float.IsFinite(amount) || amount < 0)
            throw new ArgumentOutOfRangeException(nameof(amount));

        var expansion = new Vector3(
            amount,
            amount,
            amount);

        return new Bounds3(
            Min - expansion,
            Max + expansion);
    }

    public static Bounds3 FromCenterAndExtents(
    Vector3 center,
    Vector3 extents)
    {
        if (!center.IsFinite)
            throw new ArgumentOutOfRangeException(nameof(center));

        if (!extents.IsFinite ||
            extents.X < 0 ||
            extents.Y < 0 ||
            extents.Z < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(extents));
        }

        return new Bounds3(
            new Vector3(
                (float)((double)center.X - extents.X),
                (float)((double)center.Y - extents.Y),
                (float)((double)center.Z - extents.Z)),
            new Vector3(
                (float)((double)center.X + extents.X),
                (float)((double)center.Y + extents.Y),
                (float)((double)center.Z + extents.Z)));
    }

    public Bounds3 Union(Bounds3 other)
    {
        return new Bounds3(
            Vector3.Min(Min, other.Min),
            Vector3.Max(Max, other.Max));
    }

    public static Bounds3 FromPositionSize(
        Vector3 position,
        Vector3 size)
    {
        if (!position.IsFinite)
            throw new ArgumentOutOfRangeException(nameof(position));

        if (!size.IsFinite ||
            size.X < 0 ||
            size.Y < 0 ||
            size.Z < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(size));
        }

        return new Bounds3(
            position,
            position + size);
    }
}