using Engine.Core.Math;

namespace Engine.Tests.Math;

public sealed class Bounds2Tests
{
    [Fact]
    public void Contains_IncludesBoundaryPoints()
    {
        var bounds = new Bounds2(
            new Vector2(0, 0),
            new Vector2(10, 10));

        Assert.True(bounds.Contains(Vector2.Zero));
        Assert.True(bounds.Contains(new Vector2(10, 10)));
        Assert.False(bounds.Contains(new Vector2(11, 5)));
    }

    [Fact]
    public void Intersects_TreatsTouchingEdgesAsIntersection()
    {
        var first = new Bounds2(
            new Vector2(0, 0),
            new Vector2(10, 10));

        var second = new Bounds2(
            new Vector2(10, 5),
            new Vector2(20, 15));

        Assert.True(first.Intersects(second));
    }

    [Fact]
    public void TransformOperations_ReturnExpectedBounds()
    {
        var bounds = new Bounds2(
            new Vector2(1, 2),
            new Vector2(4, 6));

        var translated = bounds.Translate(new Vector2(3, -1));
        var expanded = bounds.Expand(1);

        Assert.Equal(new Vector2(4, 1), translated.Min);
        Assert.Equal(new Vector2(7, 5), translated.Max);

        Assert.Equal(new Vector2(0, 1), expanded.Min);
        Assert.Equal(new Vector2(5, 7), expanded.Max);
    }

    [Fact]
    public void FromCenterAndExtents_CreatesExpectedBounds()
    {
        var bounds = Bounds2.FromCenterAndExtents(
            new Vector2(5, 6),
            new Vector2(2, 3));

        Assert.Equal(new Vector2(3, 3), bounds.Min);
        Assert.Equal(new Vector2(7, 9), bounds.Max);
    }

    [Fact]
    public void Union_CombinesBounds()
    {
        var first = new Bounds2(
            new Vector2(3, 3),
            new Vector2(7, 9));

        var second = new Bounds2(
            new Vector2(10, -1),
            new Vector2(12, 2));

        var result = first.Union(second);

        Assert.Equal(new Vector2(3, -1), result.Min);
        Assert.Equal(new Vector2(12, 9), result.Max);
    }

    [Fact]
    public void Constructor_RejectsInvalidBounds()
    {
        Assert.Throws<ArgumentException>(() =>
            new Bounds2(
                new Vector2(10, 0),
                new Vector2(0, 10)));

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new Bounds2(
                new Vector2(float.NaN, 0),
                new Vector2(10, 10)));
    }
}