using Engine.Worlds.Spatial;

namespace Engine.Worlds.Chunks;

public readonly record struct ChunkStreamingInterest
{
    public ChunkStreamingInterest(
        ChunkPosition center)
    {
        Center = center;
        Policy = null;
    }

    public ChunkStreamingInterest(
        ChunkPosition center,
        ChunkInterestPolicy policy)
    {
        Center = center;
        Policy = policy;
    }

    public ChunkPosition Center { get; }

    public ChunkInterestPolicy? Policy { get; }
}