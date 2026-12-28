using Engine.Core.Time;
using Engine.Networking.GameSessions.Commands;
using Engine.Networking.Protocol;
using Engine.Networking.Replication;
using Engine.Networking.Sessions;
using Engine.Networking.Topology;
using Engine.Serialization.Binary;
using Engine.Serialization.Types;
using Engine.Networking.Simulation;

namespace Engine.Networking.Composition.Server;

public sealed class ServerCompositionOptions
{
    public required SimulationRate SimulationRate { get; init; }

    public ServerTickSyncOptions TickSyncOptions { get; init; }
        = new();
    public NetworkCommandLimits CommandLimits { get; init; }
    = new();

    public NetworkCommandRateLimits CommandRateLimits { get; init; }
        = new();
    public NetworkSessionPollOptions PollOptions { get; init; }
    = new();

    public ServerCommandIngressOptions CommandIngressOptions { get; init; }
        = new();

    public ServerReplicationOptions ReplicationOptions { get; init; }
        = new();

    public ReplicationProtocolLimits ReplicationLimits { get; init; }
        = new();
    public required NetworkProtocolOptions Protocol { get; init; }

    public required NetworkNode ServerNode { get; init; }

    public required ReplicatedComponentRegistry ReplicationRegistry
    {
        get;
        init;
    }

    public required CommandAuthorizationPolicy AuthorizeCommand
    {
        get;
        init;
    }

    public Func<NetworkPeer, bool>? AdmissionPolicy { get; init; }

    public SerializationContext SerializationContext { get; init; }
        = SerializationContext.Default;

    public Tick InitialTick { get; init; } = new Tick(1);

    public bool CreateLocalParticipant { get; init; }
}