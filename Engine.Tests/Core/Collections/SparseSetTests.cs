using Engine.Core.Collections;

namespace Engine.Tests.Collections;

public sealed class SparseSetTests
{
    [Fact]
    public void RemovedValueCanBeAddedAgain()
    {
        var set = new SparseSet();

        set.Add(10);
        set.Add(20);
        set.Add(30);

        Assert.True(set.Remove(20));
        Assert.True(set.Add(20));

        Assert.Equal(3, set.Count);

        Assert.True(set.Contains(10));
        Assert.True(set.Contains(20));
        Assert.True(set.Contains(30));
    }

    [Fact]
    public void ClearAllowsSafeReuse()
    {
        var set = new SparseSet();

        set.Add(10);
        set.Add(20);
        set.Add(30);

        set.Clear();

        Assert.True(set.Add(40));
        Assert.True(set.Add(20));

        Assert.Equal(2, set.Count);

        Assert.False(set.Contains(10));
        Assert.False(set.Contains(30));

        Assert.True(set.Contains(40));
        Assert.True(set.Contains(20));

        Assert.Equal(40, set.Get(0));
        Assert.Equal(20, set.Get(1));
    }

    [Fact]
    public void AddZero_AddsValueToEmptySet()
    {
        var set =
            new SparseSet();

        Assert.True(
            set.Add(0));

        Assert.True(
            set.Contains(0));

        Assert.Equal(
            1,
            set.Count);
    }

    [Fact]
    public void NewSetIsEmpty()
    {
        var set =
            new SparseSet();

        Assert.Equal(
            0,
            set.Count);

        Assert.False(
            set.Contains(1));
    }

    [Fact]
    public void AddAddsValue()
    {
        var set =
            new SparseSet();

        var added =
            set.Add(42);

        Assert.True(added);
        Assert.Equal(1, set.Count);
        Assert.True(set.Contains(42));
    }

    [Fact]
    public void AddDuplicateReturnsFalse()
    {
        var set =
            new SparseSet();

        Assert.True(
            set.Add(42));

        Assert.False(
            set.Add(42));

        Assert.Equal(
            1,
            set.Count);
    }

    [Fact]
    public void RemoveRemovesValue()
    {
        var set =
            new SparseSet();

        set.Add(10);
        set.Add(20);

        var removed =
            set.Remove(10);

        Assert.True(removed);
        Assert.False(set.Contains(10));
        Assert.True(set.Contains(20));
        Assert.Equal(1, set.Count);
    }

    [Fact]
    public void RemoveMissingValueReturnsFalse()
    {
        var set =
            new SparseSet();

        Assert.False(
            set.Remove(42));
    }

    [Fact]
    public void RemoveUsesSwapWithLast()
    {
        var set =
            new SparseSet();

        set.Add(10);
        set.Add(20);
        set.Add(30);

        set.Remove(20);

        Assert.Equal(
            2,
            set.Count);

        Assert.True(
            set.Contains(10));

        Assert.True(
            set.Contains(30));

        Assert.Equal(
            30,
            set.Get(1));
    }

    [Fact]
    public void ClearRemovesAllValues()
    {
        var set =
            new SparseSet();

        set.Add(1);
        set.Add(2);
        set.Add(3);

        set.Clear();

        Assert.Equal(
            0,
            set.Count);

        Assert.False(
            set.Contains(1));

        Assert.False(
            set.Contains(2));

        Assert.False(
            set.Contains(3));
    }

    [Fact]
    public void ValuesCanExceedInitialCapacity()
    {
        var set =
            new SparseSet(2);

        Assert.True(
            set.Add(100));

        Assert.True(
            set.Contains(100));

        Assert.Equal(
            1,
            set.Count);
    }

    [Fact]
    public void ValuesAreAvailableThroughSpan()
    {
        var set =
            new SparseSet();

        set.Add(10);
        set.Add(20);
        set.Add(30);

        var span =
            set.AsReadOnlySpan();

        Assert.Equal(
            3,
            span.Length);

        Assert.Equal(
            10,
            span[0]);

        Assert.Equal(
            20,
            span[1]);

        Assert.Equal(
            30,
            span[2]);
    }

    [Fact]
    public void SpanContainsOnlyActiveValues()
    {
        var set =
            new SparseSet(16);

        set.Add(10);
        set.Add(20);

        var span =
            set.AsReadOnlySpan();

        Assert.Equal(
            set.Count,
            span.Length);

        Assert.Equal(
            2,
            span.Length);
    }

    [Fact]
    public void CapacitiesCanBeConfiguredIndependently()
    {
        var set = new SparseSet(4, 128);

        Assert.Equal(4, set.Capacity);
        Assert.Equal(128, set.SparseCapacity);

        Assert.True(set.Add(100));

        Assert.Equal(4, set.Capacity);
        Assert.Equal(128, set.SparseCapacity);
    }

    [Fact]
    public void ReservingCapacityPreservesValues()
    {
        var set = new SparseSet(2);

        set.Add(0);
        set.Add(1);

        set.EnsureDenseCapacity(100);
        set.EnsureSparseCapacity(200);

        Assert.True(set.Capacity >= 100);
        Assert.True(set.SparseCapacity >= 200);

        Assert.Equal(2, set.Count);
        Assert.True(set.Contains(0));
        Assert.True(set.Contains(1));
        Assert.False(set.Contains(199));

        Assert.True(set.Add(199));
    }

    [Fact]
    public void ClearPreservesCapacity()
    {
        var set = new SparseSet(16, 128);

        set.Add(100);
        set.Clear();

        Assert.Equal(0, set.Count);
        Assert.Equal(16, set.Capacity);
        Assert.Equal(128, set.SparseCapacity);
    }

    [Fact]
    public void AddRejectsUnrepresentableIndex()
    {
        var set = new SparseSet();

        Assert.Throws<ArgumentOutOfRangeException>(
            () => set.Add(int.MaxValue));

        Assert.Equal(0, set.Count);
    }

    [Fact]
    public void GetThrowsForInvalidIndex()
    {
        var set =
            new SparseSet();

        Assert.Throws<ArgumentOutOfRangeException>(
            () =>
            {
                set.Get(0);
            });
    }

    [Fact]
    public void NegativeValueThrows()
    {
        var set =
            new SparseSet();

        Assert.Throws<ArgumentOutOfRangeException>(
            () =>
            {
                set.Add(-1);
            });
    }

    [Fact]
    public void ContainsNegativeValueReturnsFalse()
    {
        var set =
            new SparseSet();

        Assert.False(
            set.Contains(-1));
    }

    [Fact]
    public void ConstructorRejectsZeroCapacity()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () =>
            {
                new SparseSet(0);
            });
    }

    [Fact]
    public void ConstructorRejectsNegativeCapacity()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () =>
            {
                new SparseSet(-1);
            });
    }
}