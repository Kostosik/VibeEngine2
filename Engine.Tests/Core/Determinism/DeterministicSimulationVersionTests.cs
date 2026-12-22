using Engine.Core.Determinism;

namespace Engine.Tests.Core.Determinism;

public sealed class DeterministicSimulationVersionTests
{
    [Fact]
    public void CurrentVersion_IsCompatible()
    {
        Assert.True(
            DeterministicSimulationVersion.IsCompatible(
                DeterministicSimulationVersion.Current));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public void UnsupportedVersion_IsIncompatible(int version)
    {
        Assert.False(
            DeterministicSimulationVersion.IsCompatible(version));
    }
}