using System.Buffers.Binary;
using Engine.Core.Time;
using Engine.Networking.Replication;
using Xunit;

namespace Engine.Tests.Networking.Replication;

public sealed class ReplicationEnvelopeSerializerTests
{
    [Theory]
    [InlineData(ReplicationStreamOperation.Spawn)]
    [InlineData(ReplicationStreamOperation.Update)]
    public void RoundTrip_PreservesEntityState(
        ReplicationStreamOperation operation)
    {
        var serializer =
            new ReplicationEnvelopeSerializer();

        var state = new ReplicatedEntityState(
            new NetworkEntityId(42),
            new[]
            {
                new ReplicatedComponentState(
                    "game.health",
                    new byte[] { 10, 20, 30 })
            });

        var envelope = new ReplicationEnvelope(
            7,
            12,
            new Tick(100),
            operation,
            state);

        var result = serializer.Deserialize(
            serializer.Serialize(envelope));

        Assert.Equal(envelope.Epoch, result.Epoch);

        Assert.Equal(envelope.Sequence, result.Sequence);

        Assert.Equal(envelope.ServerTick, result.ServerTick);

        Assert.Equal(operation, result.Operation);

        Assert.NotNull(result.State);

        Assert.Equal(state.Id, result.State.Id);

        var component =
            Assert.Single(result.State.Components);

        Assert.Equal("game.health", component.Id);

        Assert.Equal(
            new byte[] { 10, 20, 30 },
            component.Payload.ToArray());
    }

    [Theory]
    [InlineData(ReplicationStreamOperation.SnapshotBegin, 30)]
    [InlineData(ReplicationStreamOperation.SnapshotEnd, 30)]
    [InlineData(ReplicationStreamOperation.SnapshotApplied, 26)]
    public void RoundTrip_PreservesControlMessage(
        ReplicationStreamOperation operation,
        int expectedSize)
    {
        var serializer =
            new ReplicationEnvelopeSerializer();

        var envelope = new ReplicationEnvelope(
            1,
            2,
            new Tick(100),
            operation,
            SnapshotEntityCount:
                operation ==
                    ReplicationStreamOperation.SnapshotApplied
                    ? 0
                    : 50);

        var payload = serializer.Serialize(envelope);

        Assert.Equal(expectedSize, payload.Length);

        Assert.Equal(
            envelope,
            serializer.Deserialize(payload));
    }

    [Fact]
    public void RoundTrip_PreservesDespawn()
    {
        var serializer =
            new ReplicationEnvelopeSerializer();

        var envelope = new ReplicationEnvelope(
            1,
            2,
            new Tick(100),
            ReplicationStreamOperation.Despawn,
            new ReplicatedEntityState(
                new NetworkEntityId(42),
                Array.Empty<ReplicatedComponentState>()));

        var payload = serializer.Serialize(envelope);

        Assert.Equal(38, payload.Length);

        var result = serializer.Deserialize(payload);

        Assert.NotNull(result.State);

        Assert.Equal(
            new NetworkEntityId(42),
            result.State.Id);

        Assert.Empty(result.State.Components);
    }

    [Fact]
    public void Deserialize_RejectsUnsupportedVersion()
    {
        var serializer =
            new ReplicationEnvelopeSerializer();

        var payload = serializer.Serialize(
            CreateSpawn());

        payload[0] = 255;

        Assert.Throws<InvalidDataException>(
            () => serializer.Deserialize(payload));
    }

    [Fact]
    public void Deserialize_RejectsTruncatedPacket()
    {
        var serializer =
            new ReplicationEnvelopeSerializer();

        var payload = serializer.Serialize(
            CreateSpawn());

        Assert.Throws<InvalidDataException>(
            () => serializer.Deserialize(
                payload.AsSpan(0, payload.Length - 1)));
    }

    [Fact]
    public void Deserialize_RejectsExcessiveComponentCount()
    {
        var serializer =
            new ReplicationEnvelopeSerializer();

        var payload = serializer.Serialize(
            CreateSpawn());

        BinaryPrimitives.WriteInt32LittleEndian(
            payload.AsSpan(
                ReplicationEnvelopeSerializer.HeaderSize +
                sizeof(ulong)),
            int.MaxValue);

        Assert.Throws<InvalidDataException>(
            () => serializer.Deserialize(payload));
    }

    [Fact]
    public void Serialize_RejectsOversizedComponent()
    {
        var serializer =
            new ReplicationEnvelopeSerializer(
                new ReplicationProtocolLimits
                {
                    MaxComponentPayloadBytes = 2
                });

        Assert.Throws<InvalidDataException>(
            () => serializer.Serialize(CreateSpawn()));
    }

    [Fact]
    public void Deserialize_RejectsTrailingData()
    {
        var serializer =
            new ReplicationEnvelopeSerializer();

        var payload = serializer.Serialize(
            CreateSpawn());

        Array.Resize(ref payload, payload.Length + 1);

        Assert.Throws<InvalidDataException>(
            () => serializer.Deserialize(payload));
    }

    [Fact]
    public void Serialize_RejectsInvalidStreamIdentity()
    {
        var serializer =
            new ReplicationEnvelopeSerializer();

        var envelope = CreateSpawn() with
        {
            Epoch = 0
        };

        Assert.Throws<InvalidDataException>(
            () => serializer.Serialize(envelope));
    }

    private static ReplicationEnvelope CreateSpawn()
    {
        return new ReplicationEnvelope(
            1,
            1,
            new Tick(10),
            ReplicationStreamOperation.Spawn,
            new ReplicatedEntityState(
                new NetworkEntityId(42),
                new[]
                {
                    new ReplicatedComponentState(
                        "game.health",
                        new byte[] { 1, 2, 3 })
                }));
    }
}