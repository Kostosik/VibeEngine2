using Engine.Core.Math;

namespace Engine.Tests.Math;

public sealed class Triangle3Tests
{
    [Fact]
    public void MetricsAndBounds_ReturnExpectedValues()
    {
        var triangle = new Triangle3(
            Vector3.Zero,
            new Vector3(4, 0, 0),
            new Vector3(0, 4, 0));

        Assert.Equal(8.0, triangle.Area);
        Assert.Equal(Vector3.UnitZ, triangle.Normal);

        Assert.Equal(
            new Vector3(4f / 3f, 4f / 3f, 0),
            triangle.Centroid);

        Assert.Equal(
            new Bounds3(
                Vector3.Zero,
                new Vector3(4, 4, 0)),
            triangle.GetBounds());
    }

    [Fact]
    public void Contains_RequiresPointOnTrianglePlane()
    {
        var triangle = new Triangle3(
            Vector3.Zero,
            new Vector3(4, 0, 0),
            new Vector3(0, 4, 0));

        Assert.True(triangle.Contains(new Vector3(1, 1, 0)));
        Assert.True(triangle.Contains(new Vector3(2, 0, 0)));
        Assert.False(triangle.Contains(new Vector3(3, 3, 0)));
        Assert.False(triangle.Contains(new Vector3(1, 1, 1)));

        var reversed = new Triangle3(
            Vector3.Zero,
            new Vector3(0, 4, 0),
            new Vector3(4, 0, 0));

        Assert.True(reversed.Contains(new Vector3(1, 1, 0)));
        Assert.Equal(-triangle.Normal, reversed.Normal);
    }

    [Fact]
    public void TryGetBarycentricCoordinates_ReturnsExpectedWeights()
    {
        var triangle = new Triangle3(
            Vector3.Zero,
            new Vector3(4, 0, 0),
            new Vector3(0, 4, 0));

        Assert.True(triangle.TryGetBarycentricCoordinates(
            new Vector3(1, 1, 5),
            out var coordinates));

        Assert.Equal(
            new Vector3(0.5f, 0.25f, 0.25f),
            coordinates);

        var degenerate = new Triangle3(
            Vector3.Zero,
            new Vector3(4, 0, 0),
            new Vector3(2, 0, 0));

        Assert.False(degenerate.TryGetBarycentricCoordinates(
            new Vector3(1, 0, 0),
            out _));
    }

    [Fact]
    public void ClosestPoint_HandlesFaceEdgeAndDegenerateCases()
    {
        var triangle = new Triangle3(
            Vector3.Zero,
            new Vector3(4, 0, 0),
            new Vector3(0, 4, 0));

        Assert.Equal(
            new Vector3(1, 1, 0),
            triangle.ClosestPoint(new Vector3(1, 1, 3)));

        Assert.Equal(
            new Vector3(2, 2, 0),
            triangle.ClosestPoint(new Vector3(3, 3, 0)));

        Assert.Equal(
            9.0,
            triangle.DistanceSquaredTo(new Vector3(1, 1, 3)));

        var degenerate = new Triangle3(
            Vector3.Zero,
            new Vector3(4, 0, 0),
            new Vector3(2, 0, 0));

        Assert.True(degenerate.IsDegenerate);

        Assert.Equal(
            new Vector3(2, 0, 0),
            degenerate.ClosestPoint(new Vector3(2, 3, 0)));
    }
}