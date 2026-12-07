
using Engine.Core.Math;

namespace Engine.Tests.Math;

public sealed class Segment2Tests
{
    [Fact]
    public void GetClosestPoints_HandlesIntersectingSegments()
    {
        var first = new Segment2(
            Vector2.Zero,
            new Vector2(4, 0));

        var second = new Segment2(
            new Vector2(2, -2),
            new Vector2(2, 2));

        first.GetClosestPoints(
            second,
            out var pointOnFirst,
            out var pointOnSecond);

        Assert.Equal(new Vector2(2, 0), pointOnFirst);
        Assert.Equal(pointOnFirst, pointOnSecond);
        Assert.Equal(0.0, first.DistanceSquaredTo(second));
    }

    [Fact]
    public void GetClosestPoints_HandlesParallelSegments()
    {
        var first = new Segment2(
            Vector2.Zero,
            new Vector2(4, 0));

        var second = new Segment2(
            new Vector2(2, 1),
            new Vector2(6, 1));

        first.GetClosestPoints(
            second,
            out var pointOnFirst,
            out var pointOnSecond);

        Assert.Equal(new Vector2(4, 0), pointOnFirst);
        Assert.Equal(new Vector2(4, 1), pointOnSecond);
        Assert.Equal(1.0, first.DistanceSquaredTo(second));
    }

    [Fact]
    public void GetClosestPoints_HandlesCollinearOverlap()
    {
        var first = new Segment2(
            Vector2.Zero,
            new Vector2(4, 0));

        var second = new Segment2(
            new Vector2(6, 0),
            new Vector2(2, 0));

        first.GetClosestPoints(
            second,
            out var pointOnFirst,
            out var pointOnSecond);

        Assert.Equal(new Vector2(2, 0), pointOnFirst);
        Assert.Equal(pointOnFirst, pointOnSecond);
        Assert.Equal(0.0, first.DistanceSquaredTo(second));
    }

    [Fact]
    public void GetClosestPoints_HandlesDegenerateSegment()
    {
        var pointSegment = new Segment2(
            new Vector2(1, 2),
            new Vector2(1, 2));

        var segment = new Segment2(
            new Vector2(0, 0),
            new Vector2(2, 0));

        pointSegment.GetClosestPoints(
            segment,
            out var pointOnFirst,
            out var pointOnSecond);

        Assert.Equal(new Vector2(1, 2), pointOnFirst);
        Assert.Equal(new Vector2(1, 0), pointOnSecond);
        Assert.Equal(4.0, pointSegment.DistanceSquaredTo(segment));
    }

    [Fact]
    public void LengthMidpointAndBounds_ReturnExpectedValues()
    {
        var segment = new Segment2(
            new Vector2(1, 2),
            new Vector2(4, 6));

        Assert.Equal(5.0, segment.Length);
        Assert.Equal(25.0, segment.LengthSquared);
        Assert.Equal(new Vector2(2.5f, 4), segment.Midpoint);
        Assert.Equal(
            new Bounds2(new Vector2(1, 2), new Vector2(4, 6)),
            segment.GetBounds());
    }

    [Fact]
    public void GetPointAndClosestPoint_ReturnExpectedValues()
    {
        var segment = new Segment2(
            new Vector2(1, 2),
            new Vector2(4, 6));

        Assert.Equal(
            new Vector2(2.5f, 4),
            segment.GetPoint(0.5));

        Assert.Equal(
            new Vector2(2.5f, 4),
            segment.ClosestPoint(new Vector2(-1.5f, 7)));

        Assert.Equal(
            5.0,
            segment.DistanceTo(new Vector2(-1.5f, 7)));
    }


    [Fact]
    public void Intersect_ReturnsPointForCrossingSegments()
    {
        var first = new Segment2(
            new Vector2(0, 0),
            new Vector2(4, 0));

        var second = new Segment2(
            new Vector2(2, -2),
            new Vector2(2, 2));

        var result = first.Intersect(
            second,
            out var point,
            out _);

        Assert.Equal(SegmentIntersectionType.Point, result);
        Assert.Equal(new Vector2(2, 0), point);
    }

    [Fact]
    public void Intersect_ReturnsOverlapForCollinearSegments()
    {
        var first = new Segment2(
            new Vector2(0, 0),
            new Vector2(4, 0));

        var second = new Segment2(
            new Vector2(2, 0),
            new Vector2(6, 0));

        var result = first.Intersect(
            second,
            out _,
            out var overlap);

        Assert.Equal(SegmentIntersectionType.Overlap, result);

        Assert.Equal(
            new Segment2(
                new Vector2(2, 0),
                new Vector2(4, 0)),
            overlap);
    }


    [Fact]
    public void Intersect_RecognizesSharedEndpointWithNonSimpleCoordinates()
    {
        var shared = new Vector2(-4.8f, -6.8f);

        var first = new Segment2(
            new Vector2(0.1f, -2.4f),
            shared);

        var second = new Segment2(
            new Vector2(-7.1f, 2.2f),
            shared);

        Assert.Equal(
            SegmentIntersectionType.Point,
            first.Intersect(second, out var point, out _));

        Assert.Equal(shared, point);
    }

    [Fact]
    public void Intersect_DistinguishesParallelSegmentsAtSubnormalSeparation()
    {
        var first = new Segment2(
            Vector2.Zero,
            new Vector2(4, 0));

        var second = new Segment2(
            new Vector2(1, float.Epsilon),
            new Vector2(3, float.Epsilon));

        Assert.Equal(
            SegmentIntersectionType.None,
            first.Intersect(second, out _, out _));
    }


    [Fact]
    public void Intersect_HandlesTouchingDisjointAndDegenerateSegments()
    {
        var segment = new Segment2(
            Vector2.Zero,
            new Vector2(4, 0));

        var touching = new Segment2(
            new Vector2(4, 0),
            new Vector2(6, 0));

        var disjoint = new Segment2(
            new Vector2(5, 0),
            new Vector2(6, 0));

        var parallel = new Segment2(
            new Vector2(1, 1),
            new Vector2(3, 1));

        var pointSegment = new Segment2(
            new Vector2(2, 0),
            new Vector2(2, 0));

        Assert.Equal(
            SegmentIntersectionType.Point,
            segment.Intersect(touching, out var point, out _));

        Assert.Equal(new Vector2(4, 0), point);

        Assert.Equal(
            SegmentIntersectionType.None,
            segment.Intersect(disjoint, out _, out _));

        Assert.Equal(
            SegmentIntersectionType.None,
            segment.Intersect(parallel, out _, out _));

        Assert.Equal(
            SegmentIntersectionType.Point,
            segment.Intersect(pointSegment, out point, out _));

        Assert.Equal(new Vector2(2, 0), point);
    }


    [Fact]
    public void Intersects_CircleHandlesTangencyAndMisses()
    {
        var segment = new Segment2(
            Vector2.Zero,
            new Vector2(4, 0));

        var tangentCircle = new Circle2(new Vector2(2, 1), 1);
        var missCircle = new Circle2(new Vector2(2, 1.1f), 1);
        var endpointCircle = new Circle2(new Vector2(5, 0), 1);

        Assert.Equal(1.0, segment.DistanceSquaredTo(new Vector2(2, 1)));

        Assert.True(segment.Intersects(tangentCircle));
        Assert.False(segment.Intersects(missCircle));
        Assert.True(segment.Intersects(endpointCircle));
    }


    [Fact]
    public void DegenerateSegmentAndInvalidInputs_AreHandled()
    {
        var segment = new Segment2(
            new Vector2(2, 3),
            new Vector2(2, 3));

        Assert.True(segment.IsDegenerate);
        Assert.Equal(0.0, segment.Length);
        Assert.Equal(new Vector2(2, 3), segment.ClosestPoint(Vector2.Zero));
        Assert.Equal(System.Math.Sqrt(13), segment.DistanceTo(Vector2.Zero));

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new Segment2(Vector2.Zero, new Vector2(float.NaN, 0)));

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            segment.GetPoint(1.1));
    }
}
