
using Engine.Core.Math;

namespace Engine.Tests.Math;

public sealed class Ray2Tests
{
    [Fact]
    public void Constructor_NormalizesDirectionAndGetPointCalculatesPosition()
    {
        var ray = new Ray2(
            new Vector2(1, 2),
            new Vector2(5, 0));

        Assert.Equal(Vector2.UnitX, ray.Direction);
        Assert.Equal(new Vector2(6, 2), ray.GetPoint(5));
    }

    [Fact]
    public void Constructor_RejectsInvalidInput()
    {
        Assert.Throws<ArgumentException>(() =>
            new Ray2(Vector2.Zero, Vector2.Zero));

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new Ray2(
                new Vector2(float.NaN, 0),
                Vector2.UnitX));
    }

    [Fact]
    public void TryIntersect_ReturnsEntryDistanceAndHandlesInsideOrigin()
    {
        var bounds = new Bounds2(
            new Vector2(4, 1),
            new Vector2(6, 3));

        var ray = new Ray2(
            new Vector2(0, 2),
            Vector2.UnitX);

        Assert.True(ray.TryIntersect(bounds, out var distance));
        Assert.Equal(4.0, distance);
        Assert.Equal(new Vector2(4, 2), ray.GetPoint(distance));

        var insideRay = new Ray2(
            new Vector2(5, 2),
            Vector2.UnitX);

        Assert.True(insideRay.TryIntersect(bounds, out distance));
        Assert.Equal(0.0, distance);
    }

    [Fact]
    public void TryIntersect_RejectsBehindAndParallelMisses()
    {
        var bounds = new Bounds2(
            new Vector2(4, 1),
            new Vector2(6, 3));

        var rayAway = new Ray2(
            new Vector2(0, 2),
            -Vector2.UnitX);

        var parallelRay = new Ray2(
            new Vector2(0, 4),
            Vector2.UnitX);

        Assert.False(rayAway.TryIntersect(bounds, out _));
        Assert.False(parallelRay.TryIntersect(bounds, out _));
    }
}
