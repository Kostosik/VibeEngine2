using Engine.Worlds.Chunks;
using Engine.Worlds.Spatial;

namespace Engine.Tests.Worlds.Chunks;

public sealed class ChunkStreamingPolicyTests
{
    [Fact]
    public void Evaluate_PinnedChunks_OnlyAffectResidency()
    {
        var policy = new ChunkStreamingPolicy(1, 0);

        var position = new ChunkPosition(10, 20);

        var request = policy.Evaluate(
            Array.Empty<ChunkStreamingInterest>(),
            new[] { position, position });

        Assert.Single(request.ResidentChunks);
        Assert.Contains(position, request.ResidentChunks);

        Assert.Empty(request.SimulationChunks);
        Assert.Empty(request.PresentationChunks);
    }

    [Fact]
    public void Evaluate_Hysteresis_RetainsPreviousChunks()
    {
        var policy = new ChunkStreamingPolicy(1, 0);

        var interestPolicy = new ChunkInterestPolicy(
            residency: new ChunkInterestRange(1, 2),
            simulation: ChunkInterestRange.Disabled,
            presentation: ChunkInterestRange.Disabled);

        var previous = policy.Evaluate(
            new ChunkStreamingInterest(
                new ChunkPosition(0, 0),
                interestPolicy));

        var retained = policy.Evaluate(
            new[]
            {
            new ChunkStreamingInterest(
                new ChunkPosition(1, 0),
                interestPolicy)
            },
            Array.Empty<ChunkPosition>(),
            previous);

        var position = new ChunkPosition(-1, 0);

        Assert.Contains(position, retained.ResidentChunks);
        Assert.Equal(12, retained.ResidentChunks.Count);

        var released = policy.Evaluate(
            new[]
            {
            new ChunkStreamingInterest(
                new ChunkPosition(2, 0),
                interestPolicy)
            },
            Array.Empty<ChunkPosition>(),
            retained);

        Assert.DoesNotContain(position, released.ResidentChunks);
    }

    [Fact]
    public void Evaluate_Hysteresis_AppliesIndependentRanges()
    {
        var policy = new ChunkStreamingPolicy(1, 0);

        var interestPolicy = new ChunkInterestPolicy(
            residency: new ChunkInterestRange(2, 3),
            simulation: new ChunkInterestRange(1, 2),
            presentation: new ChunkInterestRange(1));

        var previous = policy.Evaluate(
            new ChunkStreamingInterest(
                new ChunkPosition(0, 0),
                interestPolicy));

        var request = policy.Evaluate(
            new[]
            {
            new ChunkStreamingInterest(
                new ChunkPosition(1, 0),
                interestPolicy)
            },
            Array.Empty<ChunkPosition>(),
            previous);

        var position = new ChunkPosition(-1, 0);

        Assert.Contains(position, request.ResidentChunks);
        Assert.Contains(position, request.SimulationChunks);
        Assert.DoesNotContain(position, request.PresentationChunks);

        Assert.Equal(30, request.ResidentChunks.Count);
        Assert.Equal(12, request.SimulationChunks.Count);
        Assert.Equal(9, request.PresentationChunks.Count);
    }

    [Fact]
    public void Evaluate_Hysteresis_WithoutSources_ReleasesRegions()
    {
        var policy = new ChunkStreamingPolicy(1, 0);

        var interestPolicy = new ChunkInterestPolicy(
            residency: new ChunkInterestRange(2, 3),
            simulation: new ChunkInterestRange(1, 2),
            presentation: new ChunkInterestRange(0, 1));

        var previous = policy.Evaluate(
            new ChunkStreamingInterest(
                new ChunkPosition(0, 0),
                interestPolicy));

        var request = policy.Evaluate(
            Array.Empty<ChunkStreamingInterest>(),
            Array.Empty<ChunkPosition>(),
            previous);

        Assert.Empty(request.ResidentChunks);
        Assert.Empty(request.SimulationChunks);
        Assert.Empty(request.PresentationChunks);
    }

    [Fact]
    public void Evaluate_PinnedChunks_CombineWithInterests()
    {
        var policy = new ChunkStreamingPolicy(1, 0);

        var center = new ChunkPosition(0, 0);
        var remote = new ChunkPosition(10, 10);

        var interests = new[]
        {
        new ChunkStreamingInterest(center)
    };

        var request = policy.Evaluate(
            interests,
            new[] { center, remote });

        Assert.Equal(10, request.ResidentChunks.Count);
        Assert.Equal(9, request.SimulationChunks.Count);

        Assert.Single(request.PresentationChunks);

        Assert.Contains(remote, request.ResidentChunks);
        Assert.DoesNotContain(remote, request.SimulationChunks);
        Assert.DoesNotContain(remote, request.PresentationChunks);

        var unpinned = policy.Evaluate(interests);

        Assert.DoesNotContain(remote, unpinned.ResidentChunks);
    }

    [Fact]
    public void Evaluate_CreatesIndependentResidencyAndPresentationRegions()
    {
        var interest =
            new ChunkStreamingInterest(
                new ChunkPosition(
                    10,
                    20));

        var policy =
            new ChunkStreamingPolicy(
                preloadRadius: 2,
                presentationRadius: 1);

        var request =
            policy.Evaluate(
                interest);

        Assert.Equal(
            25,
            request.ResidentChunks.Count);

        Assert.Equal(
            9,
            request.PresentationChunks.Count);

        Assert.Contains(
            new ChunkPosition(
                10,
                20),
            request.ResidentChunks);

        Assert.Contains(
            new ChunkPosition(
                10,
                20),
            request.PresentationChunks);

        foreach (var position
                 in request.PresentationChunks)
        {
            Assert.Contains(
                position,
                request.ResidentChunks);
        }
    }

    [Fact]
    public void Evaluate_DoesNotDefineSimulationState()
    {
        var policy =
            new ChunkStreamingPolicy(
                preloadRadius: 3,
                presentationRadius: 1);

        var request =
            policy.Evaluate(
                new ChunkStreamingInterest(
                    new ChunkPosition(
                        0,
                        0)));

        Assert.NotEmpty(
            request.ResidentChunks);

        Assert.NotEmpty(
            request.PresentationChunks);
    }
}