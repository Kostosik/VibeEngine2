
using Engine.Core.Math;

namespace Engine.Tests.Math;

public sealed class Segment3Tests
{
    [Fact]
    public void GetClosestPoints_HandlesInteriorClosestPair()
    {
        var first = new Segment3(
            Vector3.Zero,
            new Vector3(4, 0, 0));

        var second = new Segment3(
            new Vector3(2, -1, 2),
            new Vector3(2, 1, 2));

        first.GetClosestPoints(
            second,
            out var pointOnFirst,
            out var pointOnSecond);

        Assert.Equal(new Vector3(2, 0, 0), pointOnFirst);
        Assert.Equal(new Vector3(2, 0, 2), pointOnSecond);
        Assert.Equal(4.0, first.DistanceSquaredTo(second));
        Assert.Equal(2.0, first.DistanceTo(second));
    }

    [Fact]
    public void GetClosestPoints_HandlesParallelOverlappingProjections()
    {
        var first = new Segment3(
            Vector3.Zero,
            new Vector3(4, 0, 0));

        var second = new Segment3(
            new Vector3(2, 1, 0),
            new Vector3(6, 1, 0));

        first.GetClosestPoints(
            second,
            out var pointOnFirst,
            out var pointOnSecond);

        Assert.Equal(new Vector3(4, 0, 0), pointOnFirst);
        Assert.Equal(new Vector3(4, 1, 0), pointOnSecond);
        Assert.Equal(1.0, first.DistanceSquaredTo(second));
    }

    [Fact]
    public void GetClosestPoints_HandlesEndpointToInteriorPair()
    {
        var first = new Segment3(
            Vector3.Zero,
            new Vector3(1, 0, 0));

        var second = new Segment3(
            new Vector3(2, 1, 0),
            new Vector3(2, 2, 0));

        first.GetClosestPoints(
            second,
            out var pointOnFirst,
            out var pointOnSecond);

        Assert.Equal(new Vector3(1, 0, 0), pointOnFirst);
        Assert.Equal(new Vector3(2, 1, 0), pointOnSecond);
        Assert.Equal(2.0, first.DistanceSquaredTo(second));
    }

    [Fact]
    public void GetClosestPoints_HandlesDegenerateSegment()
    {
        var pointSegment = new Segment3(
            new Vector3(1, 2, 3),
            new Vector3(1, 2, 3));

        var segment = new Segment3(
            new Vector3(0, 0, 3),
            new Vector3(2, 0, 3));

        pointSegment.GetClosestPoints(
            segment,
            out var pointOnFirst,
            out var pointOnSecond);

        Assert.Equal(new Vector3(1, 2, 3), pointOnFirst);
        Assert.Equal(new Vector3(1, 0, 3), pointOnSecond);
        Assert.Equal(4.0, pointSegment.DistanceSquaredTo(segment));
    }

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
    public void Intersect_ReturnsPointForCoplanarCrossingSegments()
    {
        var first = new Segment3(
            Vector3.Zero,
            new Vector3(4, 0, 0));

        var second = new Segment3(
            new Vector3(2, -2, 0),
            new Vector3(2, 2, 0));

        var result = first.Intersect(
            second,
            out var point,
            out _);

        Assert.Equal(SegmentIntersectionType.Point, result);
        Assert.Equal(new Vector3(2, 0, 0), point);
    }

    [Fact]
    public void Intersect_RejectsSkewSegments()
    {
        var first = new Segment3(
            Vector3.Zero,
            new Vector3(4, 0, 0));

        var second = new Segment3(
            new Vector3(2, -2, 1),
            new Vector3(2, 2, 1));

        Assert.Equal(
            SegmentIntersectionType.None,
            first.Intersect(second, out _, out _));
    }

    [Fact]
    public void Intersect_ReturnsOverlapForCollinearSegments()
    {
        var first = new Segment3(
            Vector3.Zero,
            new Vector3(4, 0, 0));

        var second = new Segment3(
            new Vector3(6, 0, 0),
            new Vector3(2, 0, 0));

        var result = first.Intersect(
            second,
            out _,
            out var overlap);

        Assert.Equal(SegmentIntersectionType.Overlap, result);

        Assert.Equal(
            new Segment3(
                new Vector3(2, 0, 0),
                new Vector3(4, 0, 0)),
            overlap);
    }


    [Fact]
    public void Intersect_RecognizesSharedEndpointWithNonSimpleCoordinates()
    {
        var shared = new Vector3(4.3f, 3.4f, 3.6f);

        var first = new Segment3(
            new Vector3(0.6f, 1.2f, -9.8f),
            shared);

        var second = new Segment3(
            new Vector3(0.2f, -4.8f, -1.1f),
            shared);

        Assert.Equal(
            SegmentIntersectionType.Point,
            first.Intersect(second, out var point, out _));

        Assert.Equal(shared, point);
    }

    [Fact]
    public void Intersect_RejectsNearlyCoplanarButDistinctSegments()
    {
        var first = new Segment3(
            Vector3.Zero,
            new Vector3(4, 0, 0));

        var second = new Segment3(
            new Vector3(2, -2, float.Epsilon),
            new Vector3(2, 2, float.Epsilon));

        Assert.Equal(
            SegmentIntersectionType.None,
            first.Intersect(second, out _, out _));
    }


    [Fact]
    public void Intersect_HandlesTouchingAndDegenerateSegments()
    {
        var segment = new Segment3(
            Vector3.Zero,
            new Vector3(4, 0, 0));

        var touching = new Segment3(
            new Vector3(4, 0, 0),
            new Vector3(6, 0, 0));

        var pointSegment = new Segment3(
            new Vector3(2, 0, 0),
            new Vector3(2, 0, 0));

        var outsidePoint = new Segment3(
            new Vector3(2, 1, 0),
            new Vector3(2, 1, 0));

        Assert.Equal(
            SegmentIntersectionType.Point,
            segment.Intersect(touching, out var point, out _));

        Assert.Equal(new Vector3(4, 0, 0), point);

        Assert.Equal(
            SegmentIntersectionType.Point,
            segment.Intersect(pointSegment, out point, out _));

        Assert.Equal(new Vector3(2, 0, 0), point);

        Assert.Equal(
            SegmentIntersectionType.None,
            segment.Intersect(outsidePoint, out _, out _));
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
