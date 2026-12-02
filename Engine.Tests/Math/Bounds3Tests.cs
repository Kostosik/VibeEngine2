using Engine.Core.Math;

namespace Engine.Tests.Math;

public sealed class Bounds3Tests
{
    [Fact]
    public void Contains_IncludesBoundaryPoints()
    {
        var bounds = new Bounds3(
            Vector3.Zero,
            new Vector3(10, 20, 30));

        Assert.True(bounds.Contains(Vector3.Zero));
        Assert.True(bounds.Contains(new Vector3(10, 20, 30)));
        Assert.False(bounds.Contains(new Vector3(11, 10, 10)));
    }

    [Fact]
    public void Intersects_TreatsTouchingCornersAsIntersection()
    {
        var first = new Bounds3(
            Vector3.Zero,
            new Vector3(10, 10, 10));

        var second = new Bounds3(
            new Vector3(10, 10, 10),
            new Vector3(20, 20, 20));

        Assert.True(first.Intersects(second));
    }

    [Fact]
    public void CenterExtentsAndClosestPoint_ReturnExpectedValues()
    {
        var bounds = new Bounds3(
            new Vector3(1, 2, 3),
            new Vector3(5, 8, 11));

        Assert.Equal(new Vector3(3, 5, 7), bounds.Center);
        Assert.Equal(new Vector3(2, 3, 4), bounds.Extents);

        Assert.Equal(
            new Vector3(5, 2, 5),
            bounds.ClosestPoint(new Vector3(7, 0, 5)));
    }

    [Fact]
    public void FromCenterAndExtents_CreatesExpectedBounds()
    {
        var bounds = Bounds3.FromCenterAndExtents(
            new Vector3(5, 6, 7),
            new Vector3(2, 3, 4));

        Assert.Equal(new Vector3(3, 3, 3), bounds.Min);
        Assert.Equal(new Vector3(7, 9, 11), bounds.Max);
    }

    [Fact]
    public void Union_CombinesBounds()
    {
        var first = new Bounds3(
            new Vector3(3, 3, 3),
            new Vector3(7, 9, 11));

        var second = new Bounds3(
            new Vector3(10, -1, 2),
            new Vector3(12, 2, 14));

        var result = first.Union(second);

        Assert.Equal(new Vector3(3, -1, 2), result.Min);
        Assert.Equal(new Vector3(12, 9, 14), result.Max);
    }

    [Fact]
    public void TranslateAndExpand_ReturnExpectedBounds()
    {
        var bounds = new Bounds3(
            new Vector3(1, 2, 3),
            new Vector3(4, 5, 6));

        var translated = bounds.Translate(new Vector3(2, -1, 3));

        Assert.Equal(new Vector3(3, 1, 6), translated.Min);
        Assert.Equal(new Vector3(6, 4, 9), translated.Max);

        var expanded = bounds.Expand(1);

        Assert.Equal(new Vector3(0, 1, 2), expanded.Min);
        Assert.Equal(new Vector3(5, 6, 7), expanded.Max);
    }
}