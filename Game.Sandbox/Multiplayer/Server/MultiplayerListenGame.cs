using Engine.Core.Math;
using Engine.Core.Time;
using Engine.Graphics.Commands;
using Engine.Graphics.DebugGraphics;
using Engine.Networking.Connections;
using Engine.Runtime;
using Game.Sandbox.Multiplayer.Client;

namespace Game.Sandbox.Multiplayer.Server;

public sealed class MultiplayerListenGame : EngineGame
{
    private readonly NetworkListenEndpoint _endpoint;

    private readonly MultiplayerInputActions _actions;

    private MultiplayerServer? _server;

    public MultiplayerListenGame(
        EngineRuntime runtime,
        NetworkListenEndpoint endpoint,
        MultiplayerInputActions actions)
        : base(runtime)
    {
        _endpoint = endpoint;
        _actions = actions;
    }

    protected override void ConfigureRuntime()
    {
        _server = new MultiplayerServer(
            Runtime,
            _endpoint,
            createLocalParticipant: true);
    }

    protected override void OnInitialize()
    {
        _server!.Start();
    }

    protected override void OnUpdate(TimeSnapshot time)
    {
        _server!.Update();
    }

    protected override void OnFixedUpdate(
        SimulationTime time)
    {
        var (x, y) = _actions.ReadMovement(
            Runtime.Services.Input);

        if ((x != 0 || y != 0) &&
            _server!.LocalPlayerId.IsValid)
        {
            _server.SubmitLocalMovement(x, y);
        }

        _server!.BeforeFixedUpdate(time);
    }

    protected override void OnAfterFixedUpdate(
        SimulationTime time)
    {
        _server!.AfterFixedUpdate(time);
    }

    protected override void OnRender(
        double interpolationAlpha)
    {
        var graphics = Runtime.Services.Graphics;

        MultiplayerRenderer.Render(
            Runtime.EcsWorld,
            graphics,
            _server!.LocalPlayerId);

        graphics.Submit(
            new DrawDebugTextCommand(
                "Mode: Listen Server",
                new Vector2(16f, 16f),
                DebugColor.White,
                1f,
                DebugRenderSpace.Screen));

        graphics.Submit(
            new DrawDebugTextCommand(
                $"Players: {_server.PlayerCount}",
                new Vector2(16f, 36f),
                DebugColor.White,
                1f,
                DebugRenderSpace.Screen));
    }

    protected override void OnShutdown()
    {
        var server = _server;
        _server = null;

        server?.Dispose();
    }
}