using Engine.Core.Math;

namespace Engine.Tests.Math;

public sealed class Circle2Tests
{
    [Fact]
    public void ContainsAndIntersects_IncludeBoundary()
    {
        var circle = new Circle2(Vector2.Zero, 5);

        Assert.True(circle.Contains(new Vector2(3, 4)));
        Assert.False(circle.Contains(new Vector2(4, 4)));

        Assert.True(circle.Intersects(
            new Circle2(new Vector2(10, 0), 5)));

        Assert.False(circle.Intersects(
            new Circle2(new Vector2(10.1f, 0), 5)));
    }

    [Fact]
    public void ClosestPointAndBounds_ReturnExpectedResults()
    {
        var circle = new Circle2(new Vector2(1, 2), 5);

        Assert.Equal(
            new Vector2(6, 2),
            circle.ClosestPoint(new Vector2(10, 2)));

        Assert.Equal(
            new Vector2(1, 3),
            circle.ClosestPoint(new Vector2(1, 3)));

        var bounds = circle.GetBounds();

        Assert.Equal(new Vector2(-4, -3), bounds.Min);
        Assert.Equal(new Vector2(6, 7), bounds.Max);
    }

    [Fact]
    public void Constructor_RejectsInvalidParameters()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new Circle2(Vector2.Zero, -1));

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new Circle2(new Vector2(float.NaN, 0), 1));
    }
}