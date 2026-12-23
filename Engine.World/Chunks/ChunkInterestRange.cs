namespace Engine.Worlds.Chunks;

public readonly record struct ChunkInterestRange
{
    public ChunkInterestRange(int radius)
        : this(radius, radius)
    {
    }

    public ChunkInterestRange(
        int enterRadius,
        int retainRadius)
    {
        if (enterRadius < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(enterRadius));
        }

        if (retainRadius < enterRadius)
        {
            throw new ArgumentOutOfRangeException(
                nameof(retainRadius));
        }

        EnterRadius = enterRadius;
        RetainRadius = retainRadius;
        IsEnabled = true;
    }

    public bool IsEnabled { get; }

    public int EnterRadius { get; }

    public int RetainRadius { get; }

    public static ChunkInterestRange Disabled => default;
}