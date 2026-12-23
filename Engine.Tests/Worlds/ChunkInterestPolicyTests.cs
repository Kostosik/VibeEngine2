using Engine.Worlds.Chunks;
using Engine.Worlds.Spatial;
using Xunit;

namespace Engine.Tests.Worlds;

public sealed class ChunkInterestPolicyTests
{
    [Fact]
    public void Evaluate_MultipleInterests_CombinesRegions()
    {
        var policy = new ChunkStreamingPolicy(1, 0);

        var request = policy.Evaluate(new[]
        {
            new ChunkStreamingInterest(
                new ChunkPosition(0, 0)),

            new ChunkStreamingInterest(
                new ChunkPosition(1, 0))
        });

        Assert.Equal(12, request.ResidentChunks.Count);
        Assert.Equal(12, request.SimulationChunks.Count);
        Assert.Equal(2, request.PresentationChunks.Count);

        Assert.Equal(
            request.ResidentChunks.Count,
            request.ResidentChunks.Distinct().Count());
    }

    [Fact]
    public void Evaluate_UsesIndividualPolicy()
    {
        var policy = new ChunkStreamingPolicy(5, 5);

        var interest = new ChunkStreamingInterest(
            new ChunkPosition(-2, -3),
            new ChunkInterestPolicy(
                residency: new ChunkInterestRange(2),
                simulation: new ChunkInterestRange(1),
                presentation: ChunkInterestRange.Disabled));

        var request = policy.Evaluate(interest);

        Assert.Equal(25, request.ResidentChunks.Count);
        Assert.Equal(9, request.SimulationChunks.Count);
        Assert.Empty(request.PresentationChunks);

        Assert.Contains(
            new ChunkPosition(-4, -5),
            request.ResidentChunks);
    }

    [Fact]
    public void Evaluate_EmptyInterests_ReturnsEmptyRegions()
    {
        var policy = new ChunkStreamingPolicy(2, 1);

        var request = policy.Evaluate(
            Array.Empty<ChunkStreamingInterest>());

        Assert.Empty(request.ResidentChunks);
        Assert.Empty(request.SimulationChunks);
        Assert.Empty(request.PresentationChunks);
    }

    [Fact]
    public void Evaluate_SourceOrder_DoesNotAffectResult()
    {
        var policy = new ChunkStreamingPolicy(1, 0);

        var first = new ChunkStreamingInterest(
            new ChunkPosition(-1, 0));

        var second = new ChunkStreamingInterest(
            new ChunkPosition(1, 0));

        var forward = policy.Evaluate(
            new[] { first, second });

        var reverse = policy.Evaluate(
            new[] { second, first });

        Assert.Equal(
            forward.ResidentChunks.ToArray(),
            reverse.ResidentChunks.ToArray());

        Assert.Equal(
            forward.SimulationChunks.ToArray(),
            reverse.SimulationChunks.ToArray());

        Assert.Equal(
            forward.PresentationChunks.ToArray(),
            reverse.PresentationChunks.ToArray());
    }
}