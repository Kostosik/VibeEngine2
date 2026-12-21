using Engine.Core.Math;

namespace Engine.Tests.Math;

public sealed class Triangle2Tests
{
    [Fact]
    public void MetricsAndBounds_RespectVertexWinding()
    {
        var triangle = new Triangle2(
            Vector2.Zero,
            new Vector2(4, 0),
            new Vector2(0, 4));

        Assert.Equal(8.0, triangle.SignedArea);
        Assert.Equal(8.0, triangle.Area);
        Assert.Equal(
            new Vector2(4f / 3f, 4f / 3f),
            triangle.Centroid);

        Assert.Equal(
            new Bounds2(Vector2.Zero, new Vector2(4, 4)),
            triangle.GetBounds());

        var reversed = new Triangle2(
            Vector2.Zero,
            new Vector2(0, 4),
            new Vector2(4, 0));

        Assert.Equal(-8.0, reversed.SignedArea);
        Assert.Equal(8.0, reversed.Area);
    }

    [Fact]
    public void Contains_HandlesInteriorBoundaryOutsideAndDegenerate()
    {
        var triangle = new Triangle2(
            Vector2.Zero,
            new Vector2(4, 0),
            new Vector2(0, 4));

        Assert.True(triangle.Contains(new Vector2(1, 1)));
        Assert.True(triangle.Contains(new Vector2(2, 0)));
        Assert.False(triangle.Contains(new Vector2(3, 3)));

        var reversed = new Triangle2(
            Vector2.Zero,
            new Vector2(0, 4),
            new Vector2(4, 0));

        Assert.True(reversed.Contains(new Vector2(1, 1)));

        var degenerate = new Triangle2(
            Vector2.Zero,
            new Vector2(4, 0),
            new Vector2(2, 0));

        Assert.True(degenerate.IsDegenerate);
        Assert.True(degenerate.Contains(new Vector2(3, 0)));
        Assert.False(degenerate.Contains(new Vector2(1, 1)));
    }

    [Fact]
    public void TryGetBarycentricCoordinates_ReturnsExpectedWeights()
    {
        var triangle = new Triangle2(
            Vector2.Zero,
            new Vector2(4, 0),
            new Vector2(0, 4));

        Assert.True(triangle.TryGetBarycentricCoordinates(
            new Vector2(1, 1),
            out var coordinates));

        Assert.Equal(
            new Vector3(0.5f, 0.25f, 0.25f),
            coordinates);

        var degenerate = new Triangle2(
            Vector2.Zero,
            new Vector2(4, 0),
            new Vector2(2, 0));

        Assert.False(degenerate.TryGetBarycentricCoordinates(
            new Vector2(1, 0),
            out _));
    }

    [Fact]
    public void ClosestPoint_HandlesInteriorOutsideAndDegenerate()
    {
        var triangle = new Triangle2(
            Vector2.Zero,
            new Vector2(4, 0),
            new Vector2(0, 4));

        Assert.Equal(
            new Vector2(1, 1),
            triangle.ClosestPoint(new Vector2(1, 1)));

        Assert.Equal(
            new Vector2(2, 2),
            triangle.ClosestPoint(new Vector2(3, 3)));

        Assert.Equal(
            2.0,
            triangle.DistanceSquaredTo(new Vector2(3, 3)));

        var degenerate = new Triangle2(
            Vector2.Zero,
            new Vector2(4, 0),
            new Vector2(2, 0));

        Assert.Equal(
            new Vector2(2, 0),
            degenerate.ClosestPoint(new Vector2(2, 3)));
    }
}