using Engine.Worlds.Spatial;

namespace Engine.Worlds.Chunks;

public sealed class ChunkStreamingPolicy
{
    public ChunkStreamingPolicy(
        int preloadRadius,
        int presentationRadius)
    {
        if (preloadRadius < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(preloadRadius));
        }

        if (presentationRadius < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(presentationRadius));
        }

        if (presentationRadius >
            preloadRadius)
        {
            throw new ArgumentException(
                "Presentation radius cannot exceed preload radius.",
                nameof(presentationRadius));
        }

        PreloadRadius =
            preloadRadius;

        PresentationRadius =
            presentationRadius;
    }

    public int PreloadRadius { get; }

    public int PresentationRadius { get; }

    public ChunkStreamingRequest Evaluate(
    ChunkStreamingInterest interest)
    {
        return Evaluate(new[] { interest });
    }

    public ChunkStreamingRequest Evaluate(
    IEnumerable<ChunkStreamingInterest> interests)
    {
        return Evaluate(
            interests,
            Array.Empty<ChunkPosition>());
    }

    public ChunkStreamingRequest Evaluate(
    IEnumerable<ChunkStreamingInterest> interests,
    IEnumerable<ChunkPosition> pinnedChunks)
    {
        return Evaluate(
            interests,
            pinnedChunks,
            previousRequest: null);
    }

    public ChunkStreamingRequest Evaluate(
        IEnumerable<ChunkStreamingInterest> interests,
        IEnumerable<ChunkPosition> pinnedChunks,
        ChunkStreamingRequest? previousRequest)
    {
        ArgumentNullException.ThrowIfNull(interests);
        ArgumentNullException.ThrowIfNull(pinnedChunks);

        var resident = new HashSet<ChunkPosition>();
        var simulation = new HashSet<ChunkPosition>();
        var presentation = new HashSet<ChunkPosition>();

        foreach (var interest in interests)
        {
            var policy = interest.Policy ?? GetDefaultPolicy();

            AddRegion(
                resident,
                interest.Center,
                policy.Residency);

            AddRegion(
                simulation,
                interest.Center,
                policy.Simulation);

            AddRegion(
                presentation,
                interest.Center,
                policy.Presentation);

            if (previousRequest is null)
            {
                continue;
            }

            RetainRegion(
                resident,
                previousRequest.ResidentChunks,
                interest.Center,
                policy.Residency);

            RetainRegion(
                simulation,
                previousRequest.SimulationChunks,
                interest.Center,
                policy.Simulation);

            RetainRegion(
                presentation,
                previousRequest.PresentationChunks,
                interest.Center,
                policy.Presentation);
        }

        resident.UnionWith(pinnedChunks);

        return new ChunkStreamingRequest(
            ToOrderedArray(resident),
            ToOrderedArray(simulation),
            ToOrderedArray(presentation));
    }

    private ChunkInterestPolicy GetDefaultPolicy()
    {
        return new ChunkInterestPolicy(
            residency: new ChunkInterestRange(PreloadRadius),
            simulation: new ChunkInterestRange(PreloadRadius),
            presentation: new ChunkInterestRange(PresentationRadius));
    }

    private static void RetainRegion(
    HashSet<ChunkPosition> destination,
    IReadOnlyList<ChunkPosition> previous,
    ChunkPosition center,
    ChunkInterestRange range)
    {
        if (!range.IsEnabled ||
            range.RetainRadius == range.EnterRadius)
        {
            return;
        }

        foreach (var position in previous)
        {
            var distanceX = Math.Abs(
                (long)position.X - center.X);

            var distanceY = Math.Abs(
                (long)position.Y - center.Y);

            if (distanceX <= range.RetainRadius &&
                distanceY <= range.RetainRadius)
            {
                destination.Add(position);
            }
        }
    }

    private static void AddRegion(
        HashSet<ChunkPosition> destination,
        ChunkPosition center,
        ChunkInterestRange range)
    {
        if (!range.IsEnabled)
        {
            return;
        }

        var radius = range.EnterRadius;

        var size = checked(radius * 2 + 1);

        _ = checked(size * size);

        var minX = checked(center.X - radius);
        var maxX = checked(center.X + radius);

        var minY = checked(center.Y - radius);
        var maxY = checked(center.Y + radius);

        for (long y = minY; y <= maxY; y++)
        {
            for (long x = minX; x <= maxX; x++)
            {
                destination.Add(
                    new ChunkPosition((int)x, (int)y));
            }
        }
    }

    private static ChunkPosition[] ToOrderedArray(
        HashSet<ChunkPosition> positions)
    {
        return positions
            .OrderBy(position => position.Y)
            .ThenBy(position => position.X)
            .ToArray();
    }
}