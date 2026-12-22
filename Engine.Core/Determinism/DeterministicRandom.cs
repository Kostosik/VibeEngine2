using Engine.Core.Math;

namespace Engine.Core.Determinism;
public struct DeterministicRandom
{
    private const ulong DefaultSeed =
        0x9E3779B97F4A7C15UL;

    private ulong _state;

    public DeterministicRandom(ulong seed)
    {
        _state = seed == 0 ? DefaultSeed : seed;
    }

    public readonly ulong State =>
        _state == 0 ? DefaultSeed : _state;

    public void RestoreState(ulong state)
    {
        if (state == 0)
            throw new ArgumentOutOfRangeException(nameof(state));

        _state = state;
    }

    public uint NextUInt()
    {
        var state = State;

        state ^= state >> 12;
        state ^= state << 25;
        state ^= state >> 27;

        _state = state;

        return (uint)(
            unchecked(state * 0x2545F4914F6CDD1DUL) >> 32);
    }
    public int NextInt(
        int minInclusive,
        int maxExclusive)
    {
        if (minInclusive >= maxExclusive)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxExclusive),
                "Maximum value must be greater than minimum value.");
        }

        var range =
            (uint)((long)maxExclusive - minInclusive);

        var threshold =
            unchecked(0u - range) % range;

        uint value;

        do
        {
            value = NextUInt();
        }
        while (value < threshold);

        return checked((int)(
            (long)minInclusive + value % range));
    }

    public bool NextBool()
    {
        return (NextUInt() & 1) != 0;
    }
    public float NextFloat()
    {
        return NextUInt() / (float)uint.MaxValue;
    }
    public float NextFloat(
        float minInclusive,
        float maxInclusive)
    {
        if (!float.IsFinite(minInclusive))
        {
            throw new ArgumentOutOfRangeException(
                nameof(minInclusive));
        }

        if (!float.IsFinite(maxInclusive) ||
            minInclusive > maxInclusive)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxInclusive));
        }

        var amount = NextFloat();

        return (float)(
            minInclusive +
            ((double)maxInclusive - minInclusive) * amount);
    }

    /// <summary>
    /// Returns a fixed-point value in [0, 1).
    /// </summary>
    public Fixed32 NextFixed32()
    {
        return Fixed32.FromRaw(
            (int)(NextUInt() >> 16));
    }

    /// <summary>
    /// Returns a fixed-point value in [0, 1).
    /// </summary>
    public Fixed64 NextFixed64()
    {
        return Fixed64.FromRaw(
            (long)NextUInt());
    }
}