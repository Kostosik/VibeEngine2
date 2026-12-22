namespace Engine.Core.Collections;

/// <summary>
/// A set of non-negative integer values backed by
/// sparse and dense arrays.
/// </summary>
/// <remarks>
/// Removal uses swap-with-last and does not preserve
/// element order.
/// Read-only spans must not be retained across mutations.
/// This collection is not thread-safe.
/// </remarks>
public sealed class SparseSet
{
    private int[] _sparse;
    private int[] _dense;
    private int _count;

    public int Count =>
        _count;

    public int Capacity =>
        _dense.Length;

    public int SparseCapacity =>
        _sparse.Length;

    public SparseSet(
    int capacity = 16)
    : this(capacity, capacity)
    {
    }

    public SparseSet(
        int denseCapacity,
        int sparseCapacity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
            denseCapacity);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
            sparseCapacity);

        ArgumentOutOfRangeException.ThrowIfGreaterThan(
            denseCapacity, Array.MaxLength);

        ArgumentOutOfRangeException.ThrowIfGreaterThan(
            sparseCapacity, Array.MaxLength);

        _dense = new int[denseCapacity];
        _sparse = new int[sparseCapacity];

        Array.Fill(_sparse, -1);
    }

    public bool Contains(
        int value)
    {
        if (value < 0 ||
            value >= _sparse.Length)
        {
            return false;
        }

        var denseIndex =
            _sparse[value];

        return
            denseIndex >= 0 &&
            denseIndex < _count &&
            _dense[denseIndex] == value;
    }

    public bool Add(
        int value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(
            value);

        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(
            value,
            Array.MaxLength);

        if (Contains(value))
        {
            return false;
        }

        EnsureSparseCapacity(value + 1);
        EnsureDenseCapacity(_count + 1);

        var denseIndex = _count;

        _dense[denseIndex] = value;
        _sparse[value] = denseIndex;

        _count++;

        return true;
    }

    public bool Remove(
        int value)
    {
        if (!Contains(value))
        {
            return false;
        }

        var denseIndex =
            _sparse[value];

        var lastIndex =
            _count - 1;

        var lastValue =
            _dense[lastIndex];

        if (denseIndex != lastIndex)
        {
            _dense[denseIndex] =
                lastValue;

            _sparse[lastValue] =
                denseIndex;
        }

        _count--;

        return true;
    }

    public int Get(
        int index)
    {
        ValidateIndex(index);

        return _dense[index];
    }

    public ReadOnlySpan<int> AsReadOnlySpan()
    {
        return _dense.AsSpan(
            0,
            _count);
    }

    public void Clear()
    {
        _count = 0;
    }

    private void ValidateIndex(
        int index)
    {
        if ((uint)index >=
            (uint)_count)
        {
            throw new ArgumentOutOfRangeException(
                nameof(index));
        }
    }

    public void EnsureDenseCapacity(
    int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(
            capacity);

        if (capacity <= _dense.Length)
        {
            return;
        }

        Array.Resize(
            ref _dense,
            CalculateCapacity(
                _dense.Length,
                capacity));
    }

    public void EnsureSparseCapacity(
        int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(
            capacity);

        if (capacity <= _sparse.Length)
        {
            return;
        }

        var previousCapacity = _sparse.Length;

        var newCapacity = CalculateCapacity(
            previousCapacity,
            capacity);

        Array.Resize(
            ref _sparse,
            newCapacity);

        Array.Fill(
            _sparse,
            -1,
            previousCapacity,
            newCapacity - previousCapacity);
    }

    private static int CalculateCapacity(
        int current,
        int required)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(
            required,
            Array.MaxLength);

        var doubled = (long)current * 2;

        return (int)System.Math.Min(
            Array.MaxLength,
            System.Math.Max(doubled, required));
    }
}