using Engine.Core.Math;

namespace Engine.Tests.Math;

public sealed class Vector4Tests
{
    [Fact]
    public void TryNormalize_HandlesExtremeAndInvalidValues()
    {
        Assert.True(
            new Vector4(
                float.MaxValue,
                float.MaxValue,
                float.MaxValue,
                float.MaxValue)
                .TryNormalize(out var large));

        Assert.Equal(1.0f, large.Length(), 5);

        Assert.True(
            new Vector4(
                float.Epsilon,
                float.Epsilon,
                float.Epsilon,
                float.Epsilon)
                .TryNormalize(out var small));

        Assert.Equal(1.0f, small.Length(), 5);

        Assert.False(Vector4.Zero.TryNormalize(out _));

        var invalid = new Vector4(float.NaN, 1, 2, 3);

        Assert.False(invalid.TryNormalize(out _));

        Assert.Throws<InvalidOperationException>(
            () => invalid.Normalize());
    }
}