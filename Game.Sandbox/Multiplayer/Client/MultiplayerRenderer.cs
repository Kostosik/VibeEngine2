using Engine.Core.Math;
using Engine.ECS;
using Engine.ECS.Components;
using Engine.Graphics;
using Engine.Graphics.Commands;
using Engine.Graphics.DebugGraphics;
using Engine.Networking.Replication;
using Game.Sandbox.Multiplayer.Shared;

namespace Game.Sandbox.Multiplayer.Client;

public static class MultiplayerRenderer
{
    private static readonly Vector2 PlayerSize =
        new(32f, 32f);

    private static readonly DebugColor LocalColor =
        new(80, 210, 120);

    private static readonly DebugColor RemoteColor =
        new(80, 150, 240);

    public static void Render(
        World world,
        IGraphicsDevice graphics,
        NetworkEntityId localPlayerId)
    {
        graphics.Submit(
            new DrawDebugRectangleCommand(
                new Vector2(-500f, -500f),
                new Vector2(1000f, 1000f),
                new DebugColor(100, 100, 100)));

        foreach (var item in world.QueryReadOnly<
                     MultiplayerPlayer,
                     WorldTransform2D>())
        {
            if (!world.Has<NetworkIdentity>(item.Entity))
            {
                continue;
            }

            var networkId = world
                .GetReadOnly<NetworkIdentity>(item.Entity).Id;

            var position = item.Second.Position;

            var renderPosition = new Vector2(
                position.X.ToFloat() - 16f,
                position.Y.ToFloat() - 16f);

            var isLocal =
                localPlayerId.IsValid &&
                networkId == localPlayerId;

            graphics.Submit(
                new DrawDebugRectangleCommand(
                    renderPosition,
                    PlayerSize,
                    isLocal ? LocalColor : RemoteColor,
                    Filled: true));

            graphics.Submit(
                new DrawDebugTextCommand(
                    $"Player {item.First.ClientId}",
                    new Vector2(
                        position.X.ToFloat() - 16f,
                        position.Y.ToFloat() - 32f),
                    DebugColor.White,
                    1f,
                    DebugRenderSpace.World));
        }
    }
}