
using Engine.Core.Math;

namespace Engine.Tests.Math;

public sealed class Ray3Tests
{
    [Fact]
    public void Constructor_NormalizesDirectionAndGetPointCalculatesPosition()
    {
        var ray = new Ray3(
            new Vector3(1, 2, 3),
            new Vector3(0, 0, 5));

        Assert.Equal(Vector3.UnitZ, ray.Direction);
        Assert.Equal(new Vector3(1, 2, 8), ray.GetPoint(5));
    }

    [Fact]
    public void Constructor_RejectsInvalidInput()
    {
        Assert.Throws<ArgumentException>(() =>
            new Ray3(Vector3.Zero, Vector3.Zero));

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new Ray3(
                new Vector3(0, float.PositiveInfinity, 0),
                Vector3.UnitZ));
    }

    [Fact]
    public void TryIntersect_ReturnsEntryDistanceAndHandlesInsideOrigin()
    {
        var bounds = new Bounds3(
            new Vector3(4, 1, 1),
            new Vector3(6, 3, 3));

        var ray = new Ray3(
            new Vector3(0, 2, 2),
            Vector3.UnitX);

        Assert.True(ray.TryIntersect(bounds, out var distance));
        Assert.Equal(4.0, distance);
        Assert.Equal(new Vector3(4, 2, 2), ray.GetPoint(distance));

        var insideRay = new Ray3(
            new Vector3(5, 2, 2),
            Vector3.UnitX);

        Assert.True(insideRay.TryIntersect(bounds, out distance));
        Assert.Equal(0.0, distance);
    }

    [Fact]
    public void TryIntersect_RejectsBehindAndParallelMisses()
    {
        var bounds = new Bounds3(
            new Vector3(4, 1, 1),
            new Vector3(6, 3, 3));

        var rayAway = new Ray3(
            new Vector3(0, 2, 2),
            -Vector3.UnitX);

        var parallelRay = new Ray3(
            new Vector3(0, 4, 2),
            Vector3.UnitX);

        Assert.False(rayAway.TryIntersect(bounds, out _));
        Assert.False(parallelRay.TryIntersect(bounds, out _));
    }
}
