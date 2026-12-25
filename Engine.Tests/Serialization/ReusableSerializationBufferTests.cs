using System.Buffers;
using Engine.Serialization.Binary;

namespace Engine.Tests.Serialization;

public sealed class ReusableSerializationBufferTests
{
    [Fact]
    public void Serialize_ReusesBufferAndPreservesPayloads()
    {
        var buffer = new ArrayBufferWriter<byte>(4);

        var serializer = new Int32Serializer();

        var first = BinarySerializer.Serialize(
            42,
            serializer,
            SerializationContext.Default,
            buffer);

        var capacity = buffer.Capacity;

        var second = BinarySerializer.Serialize(
            99,
            serializer,
            SerializationContext.Default,
            buffer);

        Assert.Equal(
            42,
            BinarySerializer.Deserialize(
                first,
                serializer));

        Assert.Equal(
            99,
            BinarySerializer.Deserialize(
                second,
                serializer));

        Assert.NotSame(first, second);

        Assert.Equal(capacity, buffer.Capacity);

        Assert.Equal(0, buffer.WrittenCount);
    }

    [Fact]
    public void Serialize_AfterFailure_CanReuseBuffer()
    {
        var buffer = new ArrayBufferWriter<byte>(4);

        Assert.Throws<InvalidOperationException>(
            () => BinarySerializer.Serialize(
                42,
                new ThrowingSerializer(),
                SerializationContext.Default,
                buffer));

        Assert.Equal(0, buffer.WrittenCount);

        var serializer = new Int32Serializer();

        var payload = BinarySerializer.Serialize(
            99,
            serializer,
            SerializationContext.Default,
            buffer);

        Assert.Equal(
            99,
            BinarySerializer.Deserialize(
                payload,
                serializer));

        Assert.Equal(0, buffer.WrittenCount);
    }

    [Fact]
    public void Serialize_ReusedBuffer_MatchesStandardSerialization()
    {
        var buffer = new ArrayBufferWriter<byte>(1);

        var serializer = new Int32Serializer();

        var expected = BinarySerializer.Serialize(
            123456,
            serializer);

        var actual = BinarySerializer.Serialize(
            123456,
            serializer,
            SerializationContext.Default,
            buffer);

        Assert.Equal(expected, actual);

        Assert.Equal(0, buffer.WrittenCount);
    }

    private sealed class Int32Serializer :
        IBinarySerializer<int>
    {
        public void Serialize(
            ref SerializationWriter writer,
            int value)
        {
            writer.WriteInt32(value);
        }

        public int Deserialize(
            ref SerializationReader reader)
        {
            return reader.ReadInt32();
        }
    }

    private sealed class ThrowingSerializer :
        IBinarySerializer<int>
    {
        public void Serialize(
            ref SerializationWriter writer,
            int value)
        {
            writer.WriteInt32(value);

            throw new InvalidOperationException(
                "Serialization failed.");
        }

        public int Deserialize(
            ref SerializationReader reader)
        {
            throw new NotSupportedException();
        }
    }
}