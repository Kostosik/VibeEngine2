
using Engine.Core.Math;

namespace Engine.Tests.Math;

public sealed class Plane3Tests
{
    [Fact]
    public void Constructor_NormalizesNormalAndDistance()
    {
        var plane = new Plane3(
            new Vector3(0, 2, 0),
            4.0);

        Assert.Equal(Vector3.UnitY, plane.Normal);
        Assert.Equal(2.0, plane.Distance);
        Assert.True(plane.IsValid);
    }

    [Fact]
    public void FromPointNormal_CreatesExpectedPlane()
    {
        var plane = Plane3.FromPointNormal(
            new Vector3(0, 5, 0),
            Vector3.UnitY);

        Assert.Equal(Vector3.UnitY, plane.Normal);
        Assert.Equal(5.0, plane.Distance);

        Assert.Equal(
            0.0,
            plane.SignedDistanceTo(new Vector3(10, 5, -4)));
    }

    [Fact]
    public void GetSide_ClassifiesPoints()
    {
        var plane = new Plane3(Vector3.UnitY, 5.0);

        Assert.Equal(
            PlaneSide.Positive,
            plane.GetSide(new Vector3(0, 6, 0)));

        Assert.Equal(
            PlaneSide.Negative,
            plane.GetSide(new Vector3(0, 4, 0)));

        Assert.Equal(
            PlaneSide.OnPlane,
            plane.GetSide(new Vector3(0, 5, 0)));

        Assert.Equal(
            PlaneSide.OnPlane,
            plane.GetSide(new Vector3(0, 5.001f, 0), 0.01));
    }

    [Fact]
    public void TryIntersect_ReturnsCorrectDistance()
    {
        var plane = new Plane3(Vector3.UnitZ, 5.0);

        var ray = new Ray3(
            Vector3.Zero,
            Vector3.UnitZ);

        Assert.True(plane.TryIntersect(ray, out var distance));
        Assert.Equal(5.0, distance);

        Assert.Equal(
            new Vector3(0, 0, 5),
            ray.GetPoint(distance));
    }

    [Fact]
    public void TryIntersect_RejectsParallelAndBehindRays()
    {
        var plane = new Plane3(Vector3.UnitZ, 5.0);

        var parallelRay = new Ray3(
            Vector3.Zero,
            Vector3.UnitX);

        var coplanarRay = new Ray3(
            new Vector3(0, 0, 5),
            Vector3.UnitX);

        var awayRay = new Ray3(
            Vector3.Zero,
            -Vector3.UnitZ);

        Assert.False(plane.TryIntersect(parallelRay, out _));
        Assert.False(plane.TryIntersect(coplanarRay, out _));
        Assert.False(plane.TryIntersect(awayRay, out _));
    }

    [Fact]
    public void Constructor_RejectsInvalidPlane()
    {
        Assert.Throws<ArgumentException>(() =>
            new Plane3(Vector3.Zero, 1.0));

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new Plane3(Vector3.UnitY, double.NaN));
    }
}
