using Engine.Core.Determinism;
using Engine.Core.Math;

namespace Engine.Tests.Core.Determinism;
public sealed class DeterministicRandomTests
{
    [Fact]
    public void DefaultInstance_DoesNotRemainInZeroState()
    {
        var random = default(DeterministicRandom);

        var first = random.NextUInt();
        var second = random.NextUInt();

        Assert.NotEqual(first, second);
    }

    [Fact]
    public void RestoreState_ReproducesSequence()
    {
        var random = new DeterministicRandom(42);

        random.NextUInt();
        random.NextUInt();

        var state = random.State;

        var expectedUInt = random.NextUInt();
        var expectedInt = random.NextInt(-100, 100);
        var expectedFixed = random.NextFixed32();

        random.RestoreState(state);

        Assert.Equal(expectedUInt, random.NextUInt());
        Assert.Equal(expectedInt, random.NextInt(-100, 100));
        Assert.Equal(expectedFixed, random.NextFixed32());
    }

    [Fact]
    public void NextInt_HandlesWideRange()
    {
        var random = new DeterministicRandom(42);

        for (var i = 0; i < 1000; i++)
        {
            Assert.InRange(
                random.NextInt(int.MinValue, int.MaxValue),
                int.MinValue,
                int.MaxValue - 1);
        }
    }

    [Fact]
    public void NextInt_RejectsInvalidRange()
    {
        var random = new DeterministicRandom(42);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => random.NextInt(10, 10));

        Assert.Throws<ArgumentOutOfRangeException>(
            () => random.NextInt(20, 10));
    }

    [Fact]
    public void NextFloat_HandlesExtremeRange()
    {
        var random = new DeterministicRandom(42);

        var value = random.NextFloat(
            -float.MaxValue,
            float.MaxValue);

        Assert.True(float.IsFinite(value));
    }

    [Fact]
    public void NextFloat_RejectsNonFiniteBounds()
    {
        var random = new DeterministicRandom(42);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => random.NextFloat(float.NaN, 1f));

        Assert.Throws<ArgumentOutOfRangeException>(
            () => random.NextFloat(0f, float.PositiveInfinity));
    }

    [Fact]
    public void NextFixedPoint_UsesExpectedRawValues()
    {
        var random = new DeterministicRandom(42);

        Assert.Equal(
            (int)(1456360119u >> 16),
            random.NextFixed32().RawValue);

        Assert.Equal(
            3359763283L,
            random.NextFixed64().RawValue);
    }

    [Fact]
    public void NextInt_RejectsBiasedSample()
    {
        var random = new DeterministicRandom(42);
        var reference = new DeterministicRandom(42);

        reference.NextUInt();
        var accepted = reference.NextUInt();

        var result = random.NextInt(
            int.MinValue, 1);

        var expected = checked((int)(
            (long)int.MinValue +
            accepted % 2147483649u));

        Assert.Equal(expected, result);
        Assert.Equal(reference.State, random.State);
    }

    [Fact]
    public void DefaultState_CanBeRestored()
    {
        var random = default(DeterministicRandom);
        var restored = default(DeterministicRandom);

        restored.RestoreState(random.State);

        Assert.Equal(random.NextUInt(), restored.NextUInt());
    }

    [Fact]
    public void RestoreState_RejectsZero()
    {
        var random = new DeterministicRandom(42);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => random.RestoreState(0));
    }

    [Fact]
    public void NextUInt_ProducesExpectedSequence()
    {
        var random = new DeterministicRandom(42);

        Assert.Equal(1456360119u, random.NextUInt());
        Assert.Equal(3359763283u, random.NextUInt());
        Assert.Equal(3393612768u, random.NextUInt());
        Assert.Equal(4054632243u, random.NextUInt());
        Assert.Equal(3283045847u, random.NextUInt());
    }

    [Fact]
    public void SameSeed_ProducesSameSequence()
    {
        var first = new DeterministicRandom(12345);
        var second = new DeterministicRandom(12345);
        for (var i = 0; i < 100; i++)
        {
            Assert.Equal(first.NextUInt(), second.NextUInt());
        }
    }
    [Fact]
    public void DifferentSeeds_ProduceDifferentSequence()
    {
        var first = new DeterministicRandom(1);
        var second = new DeterministicRandom(2);
        Assert.NotEqual(first.NextUInt(), second.NextUInt());
    }
    [Fact]
    public void NextInt_ReturnsValueInsideRange()
    {
        var random = new DeterministicRandom(42);
        for (var i = 0; i < 1000; i++)
        {
            var value = random.NextInt(10, 20);
            Assert.InRange(value, 10, 19);
        }
    }
    [Fact]
    public void NextBool_ReturnsBothValues()
    {
        var random = new DeterministicRandom(42);
        var hasTrue = false; var hasFalse = false;
        for (var i = 0; i < 100; i++)
        {
            if (random.NextBool()) hasTrue = true;
            else hasFalse = true;
        }
        Assert.True(hasTrue);
        Assert.True(hasFalse);
    }
    [Fact]
    public void NextFloat_ReturnsValueInsideRange()
    {
        var random = new DeterministicRandom(42);
        for (var i = 0; i < 1000; i++)
        {
            var value = random.NextFloat(10f, 20f);
            Assert.InRange(value, 10f, 20f);
        }
    }
}