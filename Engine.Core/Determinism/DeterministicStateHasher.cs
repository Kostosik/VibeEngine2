using Engine.Core.Math;
using System.Buffers.Binary;
using System.Text;
using System.Buffers;

namespace Engine.Core.Determinism;

public ref struct DeterministicStateHasher
{
    private const ulong OffsetBasis =
        14695981039346656037UL;

    private const ulong Prime =
        1099511628211UL;
    private const int StackBufferSize = 256;
    private ulong _value;
    private bool _initialized;

    public static DeterministicStateHasher Create()
    {
        return new DeterministicStateHasher
        {
            _value = OffsetBasis,
            _initialized = true
        };
    }

    public void AddByte(byte value)
    {
        if (!_initialized)
        {
            _value = OffsetBasis;
            _initialized = true;
        }

        _value = unchecked(
            (_value ^ value) * Prime);
    }

    public void AddBool(
        bool value)
    {
        AddByte(
            value ? (byte)1 : (byte)0);
    }

    public void AddInt32(
        int value)
    {
        Span<byte> bytes =
            stackalloc byte[sizeof(int)];

        BinaryPrimitives.WriteInt32LittleEndian(
            bytes,
            value);

        AddBytes(bytes);
    }

    public void AddUInt32(
        uint value)
    {
        Span<byte> bytes =
            stackalloc byte[sizeof(uint)];

        BinaryPrimitives.WriteUInt32LittleEndian(
            bytes,
            value);

        AddBytes(bytes);
    }

    public void AddInt64(
        long value)
    {
        Span<byte> bytes =
            stackalloc byte[sizeof(long)];

        BinaryPrimitives.WriteInt64LittleEndian(
            bytes,
            value);

        AddBytes(bytes);
    }

    public void AddUInt64(
        ulong value)
    {
        Span<byte> bytes =
            stackalloc byte[sizeof(ulong)];

        BinaryPrimitives.WriteUInt64LittleEndian(
            bytes,
            value);

        AddBytes(bytes);
    }

    public void AddBytes(
        scoped ReadOnlySpan<byte> data)
    {
        foreach (var value in data)
        {
            AddByte(value);
        }
    }

    public void AddFixed32(
        Fixed32 value)
    {
        AddInt32(
            value.RawValue);
    }
    public void AddFixed64(Fixed64 value)
    {
        AddInt64(value.RawValue);
    }
    public void AddFixedVector2(
        FixedVector2 value)
    {
        AddFixed32(value.X);
        AddFixed32(value.Y);
    }

    public void AddFixedVector3(FixedVector3 value)
    {
        AddFixed32(value.X);
        AddFixed32(value.Y);
        AddFixed32(value.Z);
    }

    public void AddFixedQuaternion(FixedQuaternion value)
    {
        AddFixed32(value.X);
        AddFixed32(value.Y);
        AddFixed32(value.Z);
        AddFixed32(value.W);
    }

    public void AddString(
        string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        var byteCount = Encoding.UTF8.GetByteCount(value);

        if (byteCount <= StackBufferSize)
        {
            Span<byte> buffer = stackalloc byte[byteCount];

            var written = Encoding.UTF8.GetBytes(
                value.AsSpan(),
                buffer);

            AddUInt32((uint)written);
            AddBytes(buffer[..written]);

            return;
        }

        var rented = ArrayPool<byte>.Shared.Rent(byteCount);

        try
        {
            var written = Encoding.UTF8.GetBytes(
                value.AsSpan(),
                rented.AsSpan(0, byteCount));

            AddUInt32((uint)written);
            AddBytes(rented.AsSpan(0, written));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    public readonly DeterministicStateHash GetHash()
    {
        return new DeterministicStateHash(
            _initialized ? _value : OffsetBasis);
    }
}