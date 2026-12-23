using Engine.Worlds.Spatial;

namespace Engine.Worlds.Chunks;

public sealed class ChunkStreamingRequest
{
    internal ChunkStreamingRequest(
        ChunkPosition[] residentChunks,
        ChunkPosition[] simulationChunks,
        ChunkPosition[] presentationChunks)
    {
        ResidentChunks = Array.AsReadOnly(residentChunks);

        SimulationChunks = Array.AsReadOnly(simulationChunks);

        PresentationChunks = Array.AsReadOnly(presentationChunks);
    }

    public IReadOnlyList<ChunkPosition> ResidentChunks { get; }

    public IReadOnlyList<ChunkPosition> SimulationChunks { get; }

    public IReadOnlyList<ChunkPosition> PresentationChunks { get; }
}