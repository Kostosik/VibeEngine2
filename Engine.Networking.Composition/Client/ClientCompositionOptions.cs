using Engine.Networking.Protocol;
using Engine.Networking.Replication;
using Engine.Networking.Sessions;
using Engine.Networking.Simulation;
using Engine.Serialization.Binary;

namespace Engine.Networking.Composition.Client;

public sealed class ClientCompositionOptions
{
    public required NetworkProtocolOptions Protocol
    {
        get;
        init;
    }

    public required ReplicatedComponentRegistry ReplicationRegistry
    {
        get;
        init;
    }

    public SerializationContext SerializationContext
    {
        get;
        init;
    } = SerializationContext.Default;

    public NetworkSessionPollOptions PollOptions
    {
        get;
        init;
    } = new();

    public ClientTickCoordinatorOptions TickCoordinatorOptions
    {
        get;
        init;
    } = new();

    public ClientReplicationOptions ReplicationOptions
    {
        get;
        init;
    } = new();

    public ReplicationProtocolLimits ReplicationLimits
    {
        get;
        init;
    } = new();

    public NetworkCommandLimits CommandLimits
    {
        get;
        init;
    } = new();
}