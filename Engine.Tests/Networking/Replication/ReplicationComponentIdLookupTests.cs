using System.Text;
using Engine.Core.Time;
using Engine.Networking.Replication;
using Engine.Serialization.Binary;
using Xunit;

namespace Engine.Tests.Networking.Replication;

public sealed class ReplicationComponentIdLookupTests
{
    [Theory]
    [InlineData("game.health")]
    [InlineData("game.состояние")]
    [InlineData("game.状態")]
    public void Deserialize_ReusesRegisteredIdentifier(
        string componentId)
    {
        var registry = new ReplicatedComponentRegistry();

        registry.Register(
            componentId,
            new TestSerializer<int>());

        var lookup =
            new ReplicationComponentIdLookup(registry);

        var serializer =
            new ReplicationEnvelopeSerializer();

        var packet = CreatePacket(
            serializer,
            componentId);

        var result = serializer.Deserialize(
            packet,
            lookup);

        var component =
            Assert.Single(result.State!.Components);

        Assert.Same(componentId, component.Id);

        Assert.Equal(
            new byte[] { 1, 2, 3 },
            component.Payload.ToArray());

        Assert.Equal(
            packet,
            serializer.Serialize(result));
    }

    [Fact]
    public void Deserialize_PreservesUnknownIdentifier()
    {
        var registry = new ReplicatedComponentRegistry();

        registry.Register(
            "game.health",
            new TestSerializer<int>());

        var lookup =
            new ReplicationComponentIdLookup(registry);

        var serializer =
            new ReplicationEnvelopeSerializer();

        const string unknownId = "game.unknown";

        var packet = CreatePacket(
            serializer,
            unknownId);

        var result = serializer.Deserialize(
            packet,
            lookup);

        var component =
            Assert.Single(result.State!.Components);

        Assert.Equal(unknownId, component.Id);

        Assert.False(
            lookup.TryGet(
                Encoding.UTF8.GetBytes(unknownId),
                out _));
    }

    [Fact]
    public void Lookup_RecognizesNewRegistration()
    {
        var registry = new ReplicatedComponentRegistry();

        registry.Register(
            "game.health",
            new TestSerializer<int>());

        var lookup =
            new ReplicationComponentIdLookup(registry);

        const string newId = "game.position";

        var encodedId =
            Encoding.UTF8.GetBytes(newId);

        Assert.False(
            lookup.TryGet(encodedId, out _));

        registry.Register(
            newId,
            new TestSerializer<long>());

        Assert.True(
            lookup.TryGet(encodedId, out var result));

        Assert.Same(newId, result);
    }

    [Fact]
    public void Deserialize_RejectsInvalidUtf8()
    {
        var registry = new ReplicatedComponentRegistry();

        registry.Register(
            "game.health",
            new TestSerializer<int>());

        var lookup =
            new ReplicationComponentIdLookup(registry);

        var serializer =
            new ReplicationEnvelopeSerializer();

        var packet = CreatePacket(
            serializer,
            "game.health");

        var idOffset =
            ReplicationEnvelopeSerializer.HeaderSize +
            sizeof(ulong) +
            sizeof(int) +
            sizeof(int);

        packet[idOffset] = 0xFF;

        Assert.Throws<InvalidDataException>(
            () => serializer.Deserialize(
                packet,
                lookup));
    }

    private static byte[] CreatePacket(
        ReplicationEnvelopeSerializer serializer,
        string componentId)
    {
        var state = new ReplicatedEntityState(
            new NetworkEntityId(42),
            new[]
            {
                new ReplicatedComponentState(
                    componentId,
                    new byte[] { 1, 2, 3 })
            });

        return serializer.Serialize(
            new ReplicationEnvelope(
                1,
                1,
                new Tick(10),
                ReplicationStreamOperation.Spawn,
                state));
    }

    private sealed class TestSerializer<T> :
        IBinarySerializer<T>
        where T : struct
    {
        public void Serialize(
            ref SerializationWriter writer,
            T value)
        {
            throw new NotSupportedException();
        }

        public T Deserialize(
            ref SerializationReader reader)
        {
            throw new NotSupportedException();
        }
    }
}