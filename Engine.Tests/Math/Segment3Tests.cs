
using Engine.Core.Math;

namespace Engine.Tests.Math;

public sealed class Segment3Tests
{
    [Fact]
    public void LengthMidpointAndBounds_ReturnExpectedValues()
    {
        var segment = new Segment3(
            new Vector3(1, 2, 3),
            new Vector3(4, 6, 3));

        Assert.Equal(5.0, segment.Length);
        Assert.Equal(25.0, segment.LengthSquared);
        Assert.Equal(new Vector3(2.5f, 4, 3), segment.Midpoint);
        Assert.Equal(
            new Bounds3(
                new Vector3(1, 2, 3),
                new Vector3(4, 6, 3)),
            segment.GetBounds());
    }

    [Fact]
    public void GetPointAndClosestPoint_ReturnExpectedValues()
    {
        var segment = new Segment3(
            new Vector3(1, 2, 3),
            new Vector3(4, 6, 3));

        Assert.Equal(
            new Vector3(2.5f, 4, 3),
            segment.GetPoint(0.5));

        Assert.Equal(
            new Vector3(2.5f, 4, 3),
            segment.ClosestPoint(new Vector3(-1.5f, 7, 3)));

        Assert.Equal(
            5.0,
            segment.DistanceTo(new Vector3(-1.5f, 7, 3)));
    }


    [Fact]
    public void Intersects_SphereHandlesTangencyAndMisses()
    {
        var segment = new Segment3(
            Vector3.Zero,
            new Vector3(4, 0, 0));

        var tangentSphere = new Sphere3(new Vector3(2, 1, 0), 1);
        var missSphere = new Sphere3(new Vector3(2, 1.1f, 0), 1);
        var endpointSphere = new Sphere3(new Vector3(5, 0, 0), 1);

        Assert.Equal(1.0, segment.DistanceSquaredTo(new Vector3(2, 1, 0)));

        Assert.True(segment.Intersects(tangentSphere));
        Assert.False(segment.Intersects(missSphere));
        Assert.True(segment.Intersects(endpointSphere));
    }


    [Fact]
    public void DegenerateSegmentAndInvalidInputs_AreHandled()
    {
        var segment = new Segment3(
            new Vector3(1, 2, 3),
            new Vector3(1, 2, 3));

        Assert.True(segment.IsDegenerate);
        Assert.Equal(0.0, segment.Length);
        Assert.Equal(
            new Vector3(1, 2, 3),
            segment.ClosestPoint(Vector3.Zero));

        Assert.Equal(
            System.Math.Sqrt(14),
            segment.DistanceTo(Vector3.Zero));

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new Segment3(Vector3.Zero, new Vector3(0, float.PositiveInfinity, 0)));

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            segment.GetPoint(-0.1));
    }
}
