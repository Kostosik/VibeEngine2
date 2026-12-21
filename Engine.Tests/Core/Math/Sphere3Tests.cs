using Engine.Core.Math;

namespace Engine.Tests.Math;

public sealed class Sphere3Tests
{
    [Fact]
    public void ContainsAndIntersects_IncludeBoundary()
    {
        var sphere = new Sphere3(Vector3.Zero, 5);

        Assert.True(sphere.Contains(new Vector3(3, 4, 0)));
        Assert.False(sphere.Contains(new Vector3(4, 4, 0)));

        Assert.True(sphere.Intersects(
            new Sphere3(new Vector3(10, 0, 0), 5)));

        Assert.False(sphere.Intersects(
            new Sphere3(new Vector3(10.1f, 0, 0), 5)));
    }

    [Fact]
    public void ClosestPointAndBounds_ReturnExpectedResults()
    {
        var sphere = new Sphere3(new Vector3(1, 2, 3), 5);

        Assert.Equal(
            new Vector3(6, 2, 3),
            sphere.ClosestPoint(new Vector3(10, 2, 3)));

        Assert.Equal(
            new Vector3(1, 3, 3),
            sphere.ClosestPoint(new Vector3(1, 3, 3)));

        var bounds = sphere.GetBounds();

        Assert.Equal(new Vector3(-4, -3, -2), bounds.Min);
        Assert.Equal(new Vector3(6, 7, 8), bounds.Max);
    }

    [Fact]
    public void Constructor_RejectsInvalidParameters()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new Sphere3(Vector3.Zero, -1));

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new Sphere3(new Vector3(0, float.NaN, 0), 1));
    }
}