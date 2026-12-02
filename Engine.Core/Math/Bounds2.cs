namespace Engine.Core.Math;

public readonly record struct Bounds2
{
    public Bounds2(Vector2 min, Vector2 max)
    {
        if (!min.IsFinite)
            throw new ArgumentOutOfRangeException(nameof(min));

        if (!max.IsFinite)
            throw new ArgumentOutOfRangeException(nameof(max));

        if (max.X < min.X || max.Y < min.Y)
        {
            throw new ArgumentException(
                "Max cannot be less than Min.",
                nameof(max));
        }

        Min = min;
        Max = max;
    }

    public Vector2 Min { get; }

    public Vector2 Max { get; }

    public Vector2 Center => new(
        (float)(((double)Min.X + Max.X) * 0.5),
        (float)(((double)Min.Y + Max.Y) * 0.5));

    public Vector2 Extents => new(
        (float)(((double)Max.X - Min.X) * 0.5),
        (float)(((double)Max.Y - Min.Y) * 0.5));

    public bool Contains(Vector2 point)
    {
        return
            point.X >= Min.X && point.X <= Max.X &&
            point.Y >= Min.Y && point.Y <= Max.Y;
    }

    public bool Contains(Bounds2 other)
    {
        return
            other.Min.X >= Min.X &&
            other.Max.X <= Max.X &&
            other.Min.Y >= Min.Y &&
            other.Max.Y <= Max.Y;
    }

    public bool Intersects(Bounds2 other)
    {
        return
            Min.X <= other.Max.X &&
            Max.X >= other.Min.X &&
            Min.Y <= other.Max.Y &&
            Max.Y >= other.Min.Y;
    }

    public Vector2 ClosestPoint(Vector2 point)
    {
        return Vector2.Clamp(point, Min, Max);
    }

    public Bounds2 Translate(Vector2 offset)
    {
        return new Bounds2(
            Min + offset,
            Max + offset);
    }

    public Bounds2 Expand(float amount)
    {
        if (!float.IsFinite(amount) || amount < 0)
            throw new ArgumentOutOfRangeException(nameof(amount));

        var expansion = new Vector2(amount, amount);

        return new Bounds2(
            Min - expansion,
            Max + expansion);
    }

    public static Bounds2 FromCenterAndExtents(
    Vector2 center,
    Vector2 extents)
    {
        if (!center.IsFinite)
            throw new ArgumentOutOfRangeException(nameof(center));

        if (!extents.IsFinite ||
            extents.X < 0 ||
            extents.Y < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(extents));
        }

        return new Bounds2(
            new Vector2(
                (float)((double)center.X - extents.X),
                (float)((double)center.Y - extents.Y)),
            new Vector2(
                (float)((double)center.X + extents.X),
                (float)((double)center.Y + extents.Y)));
    }

    public Bounds2 Union(Bounds2 other)
    {
        return new Bounds2(
            Vector2.Min(Min, other.Min),
            Vector2.Max(Max, other.Max));
    }

    public static Bounds2 FromPositionSize(
        Vector2 position,
        Vector2 size)
    {
        if (!position.IsFinite)
            throw new ArgumentOutOfRangeException(nameof(position));

        if (!size.IsFinite || size.X < 0 || size.Y < 0)
            throw new ArgumentOutOfRangeException(nameof(size));

        return new Bounds2(position, position + size);
    }
}