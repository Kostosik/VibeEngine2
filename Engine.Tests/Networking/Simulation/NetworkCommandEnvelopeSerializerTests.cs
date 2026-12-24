using System.Text;
using Engine.Core.Commands;
using Engine.Core.Replays;
using Engine.Core.Time;
using Engine.Networking.Simulation;

namespace Engine.Tests.Networking.Simulation;

public sealed class NetworkCommandEnvelopeSerializerTests
{
    [Fact]
    public void SerializeDeserialize_PreservesEnvelope()
    {
        var registry = CreateRegistry();
        var limits = new NetworkCommandLimits();

        var envelope = new NetworkCommandEnvelope(
            7,
            new Tick(42),
            new ICommand[]
            {
                new TestCommand(10),
                new TestCommand(20)
            });

        var payload = NetworkCommandEnvelopeSerializer.Serialize(
            envelope,
            registry,
            limits);

        var result = NetworkCommandEnvelopeSerializer.Deserialize(
            payload,
            registry,
            limits);

        Assert.Equal(7UL, result.Sequence);
        Assert.Equal(new Tick(42), result.TargetTick);

        Assert.Collection(
            result.Commands,
            command => Assert.Equal(
                10,
                Assert.IsType<TestCommand>(command).Value),
            command => Assert.Equal(
                20,
                Assert.IsType<TestCommand>(command).Value));
    }

    [Fact]
    public void Deserialize_RejectsOversizedPayload()
    {
        var limits = new NetworkCommandLimits
        {
            MaxPayloadBytes = 16
        };

        Assert.Throws<InvalidDataException>(() =>
            NetworkCommandEnvelopeSerializer.Deserialize(
                new byte[17],
                CreateRegistry(),
                limits));
    }

    [Fact]
    public void SerializeDeserialize_EnforcesCommandCount()
    {
        var registry = CreateRegistry();

        var envelope = new NetworkCommandEnvelope(
            1,
            Tick.Zero,
            new ICommand[]
            {
                new TestCommand(1),
                new TestCommand(2)
            });

        var limits = new NetworkCommandLimits
        {
            MaxCommandsPerBatch = 1
        };

        Assert.Throws<InvalidDataException>(() =>
            NetworkCommandEnvelopeSerializer.Serialize(
                envelope,
                registry,
                limits));

        var payload = NetworkCommandEnvelopeSerializer.Serialize(
            envelope,
            registry,
            new NetworkCommandLimits());

        Assert.Throws<InvalidDataException>(() =>
            NetworkCommandEnvelopeSerializer.Deserialize(
                payload,
                registry,
                limits));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""
        {"Sequence":0,"TargetTick":1,"Commands":[]}
        """)]
    [InlineData("""
        {"Sequence":1,"Commands":[]}
        """)]
    [InlineData("""
        {"Sequence":1,"TargetTick":1,"Commands":[]}
        """)]
    [InlineData("""
        {"Sequence":1,"TargetTick":1,"Commands":[null]}
        """)]
    [InlineData("""
        {"Sequence":1,"TargetTick":1,"Commands":[
            {"Type":"unknown","Payload":"{}"}
        ]}
        """)]
    [InlineData("""
        {"Sequence":1,"TargetTick":1,"Commands":[
            {"Type":"test","Payload":"invalid"}
        ]}
        """)]
    public void Deserialize_RejectsInvalidPayload(string json)
    {
        Assert.Throws<InvalidDataException>(() =>
            NetworkCommandEnvelopeSerializer.Deserialize(
                Encoding.UTF8.GetBytes(json),
                CreateRegistry(),
                new NetworkCommandLimits()));
    }

    private static ReplayCommandRegistry CreateRegistry()
    {
        var registry = new ReplayCommandRegistry();

        registry.Register<TestCommand>("test");

        return registry;
    }

    public sealed record TestCommand(int Value) : ICommand;
}