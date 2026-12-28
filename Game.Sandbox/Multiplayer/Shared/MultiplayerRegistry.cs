using Engine.Core.Replays;
using Engine.Networking.Protocol;
using Engine.Networking.Replication;
using Engine.Serialization.Types;

namespace Game.Sandbox.Multiplayer.Shared;

public static class MultiplayerRegistry
{
    public static NetworkProtocolIdentity Identity { get; } =
        new(
            NetworkProtocolIdentity.CurrentProtocolVersion,
            new Guid("6e5bd276-9031-4a9f-a146-33df42a89e71"),
            1,
            1);

    public static ReplayCommandRegistry CreateCommandRegistry()
    {
        var registry = new ReplayCommandRegistry();

        registry.Register<MovePlayerCommand>(
            "sandbox.multiplayer.move_player");

        return registry;
    }

    public static ReplicatedComponentRegistry CreateReplicationRegistry()
    {
        var registry = new ReplicatedComponentRegistry();

        registry.Register(
            "engine.transform2d",
            new WorldTransform2DSerializer());

        registry.Register(
            "sandbox.multiplayer.player",
            new MultiplayerPlayerSerializer());

        return registry;
    }
}