using Engine.Core.Determinism;
using Engine.Core.Math;

namespace Engine.Tests.Core.Determinism;

public sealed class DeterministicStateHashTests
{
    [Theory]
    [InlineData("", 1)]
    [InlineData("Hello", 1)]
    [InlineData("Привет", 1)]
    [InlineData("🌍", 1)]
    [InlineData("a", 255)]
    [InlineData("a", 256)]
    [InlineData("a", 257)]
    [InlineData("Я", 128)]
    [InlineData("Я", 129)]
    [InlineData("Hello", 1000)]
    public void AddStringPreservesUtf8Hash(
    string fragment,
    int repeatCount)
    {
        var value = string.Concat(
            Enumerable.Repeat(fragment, repeatCount));

        var bytes = System.Text.Encoding.UTF8.GetBytes(value);

        var expected = DeterministicStateHasher.Create();

        expected.AddUInt32((uint)bytes.Length);
        expected.AddBytes(bytes);

        var actual = DeterministicStateHasher.Create();

        actual.AddString(value);

        Assert.Equal(
            expected.GetHash(),
            actual.GetHash());
    }

    [Fact]
    public void EmptyHasher_ReturnsEmptyHash()
    {
        var created = DeterministicStateHasher.Create();
        var constructed = new DeterministicStateHasher();
        var defaultHasher = default(DeterministicStateHasher);

        Assert.Equal(
            DeterministicStateHash.Empty,
            created.GetHash());

        Assert.Equal(
            created.GetHash(),
            constructed.GetHash());

        Assert.Equal(
            created.GetHash(),
            defaultHasher.GetHash());
    }

    [Fact]
    public void AddBytes_ProducesExpectedFnv1aHash()
    {
        var hasher = DeterministicStateHasher.Create();

        hasher.AddBytes("hello"u8);

        Assert.Equal(
            0xA430D84680AABD0BUL,
            hasher.GetHash().Value);
    }

    [Fact]
    public void AddInt32_UsesLittleEndianEncoding()
    {
        var hasher = DeterministicStateHasher.Create();

        hasher.AddInt32(0x01020304);

        Assert.Equal(
            0xB345225E3644EDB5UL,
            hasher.GetHash().Value);
    }

    [Fact]
    public void AddFixed64_UsesRawValue()
    {
        var hasher = DeterministicStateHasher.Create();

        hasher.AddFixed64(
            Fixed64.FromRaw(0x0102030405060708L));

        Assert.Equal(
            0x0C6D4496E17859D5UL,
            hasher.GetHash().Value);
    }

    [Fact]
    public void AddString_UsesUtf8ByteLength()
    {
        var hasher = DeterministicStateHasher.Create();

        hasher.AddString("А");

        Assert.Equal(
            0x93687560077E1E8FUL,
            hasher.GetHash().Value);
    }

    [Fact]
    public void DefaultHasher_ProducesSameHashAsCreated()
    {
        var created = DeterministicStateHasher.Create();
        var defaultHasher = default(DeterministicStateHasher);

        created.AddInt32(42);
        defaultHasher.AddInt32(42);

        Assert.Equal(
            created.GetHash(),
            defaultHasher.GetHash());
    }

    [Fact]
    public void SameState_ProducesSameHash()
    {
        var first =
            DeterministicStateHasher.Create();

        first.AddInt32(100);
        first.AddUInt32(200);
        first.AddFixed32(
            Fixed32.FromInt(10));

        first.AddFixedVector2(
            new FixedVector2(
                Fixed32.FromInt(3),
                Fixed32.FromInt(4)));

        var second =
            DeterministicStateHasher.Create();

        second.AddInt32(100);
        second.AddUInt32(200);
        second.AddFixed32(
            Fixed32.FromInt(10));

        second.AddFixedVector2(
            new FixedVector2(
                Fixed32.FromInt(3),
                Fixed32.FromInt(4)));

        Assert.Equal(
            first.GetHash(),
            second.GetHash());
    }

    [Fact]
    public void DifferentState_ProducesDifferentHash()
    {
        var first =
            DeterministicStateHasher.Create();

        first.AddInt32(100);

        var second =
            DeterministicStateHasher.Create();

        second.AddInt32(101);

        Assert.NotEqual(
            first.GetHash(),
            second.GetHash());
    }

    [Fact]
    public void Order_IsPartOfState()
    {
        var first =
            DeterministicStateHasher.Create();

        first.AddInt32(1);
        first.AddInt32(2);

        var second =
            DeterministicStateHasher.Create();

        second.AddInt32(2);
        second.AddInt32(1);

        Assert.NotEqual(
            first.GetHash(),
            second.GetHash());
    }
}