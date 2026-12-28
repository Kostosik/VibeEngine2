using Engine.Core.Math;
using Engine.Core.Time;
using Engine.Graphics.Commands;
using Engine.Graphics.DebugGraphics;
using Engine.Networking.Composition.Client;
using Engine.Networking.Connections;
using Engine.Networking.Protocol;
using Engine.Networking.Replication;
using Engine.Networking.Transport;
using Engine.Runtime;
using Game.Sandbox.Multiplayer.Shared;

namespace Game.Sandbox.Multiplayer.Client;

public sealed class MultiplayerClientGame : EngineGame
{
    private readonly System.Diagnostics.Stopwatch _updateClock =
    System.Diagnostics.Stopwatch.StartNew();

    private ClientCompositionState _lastState;
    private readonly NetworkEndpoint _endpoint;
    private readonly NetworkListenEndpoint _localEndpoint;
    private readonly MultiplayerInputActions _actions;

    private ClientComposition? _client;

    private NetworkEntityId _localPlayerId;

    private Tick _lastSubmittedTick;

    public MultiplayerClientGame(
        EngineRuntime runtime,
        NetworkEndpoint endpoint,
        NetworkListenEndpoint localEndpoint,
        MultiplayerInputActions actions)
        : base(runtime)
    {
        _endpoint = endpoint;
        _localEndpoint = localEndpoint;
        _actions = actions;
    }

    protected override void ConfigureRuntime()
    {
        _client = new ClientComposition(
            new ReliableNetworkTransport(
    new UdpTransport()),
            Runtime.EcsWorld,
            MultiplayerRegistry.CreateCommandRegistry(),
            new ClientCompositionOptions
            {
                Protocol = new NetworkProtocolOptions(
                    NetworkProtocolRole.Client,
                    MultiplayerRegistry.Identity),

                ReplicationRegistry =
                    MultiplayerRegistry.CreateReplicationRegistry()
            });
    }

    protected override void OnInitialize()
    {
        _client!.Start(_localEndpoint);

        _client.Connect(_endpoint);
    }

    protected override void OnUpdate(TimeSnapshot time)
    {
        var elapsed = _updateClock.Elapsed;

        _updateClock.Restart();

        if (elapsed.TotalMilliseconds > 250)
        {
            Console.WriteLine(
                $"Client update gap: {elapsed.TotalMilliseconds:F0} ms");
        }

        _client!.Update();

        if (_lastState != _client.State)
        {
            Console.WriteLine(
                $"Client state: {_lastState} -> {_client.State}");

            Console.WriteLine(
                $"Connection failure: {_client.LastConnectionFailure}");

            Console.WriteLine(
                $"Replication fault: {_client.LastFault}");

            _lastState = _client.State;
        }

        ResolveLocalPlayer();

        SubmitMovement();
    }

    private void ResolveLocalPlayer()
    {
        _localPlayerId = default;

        if (!_client!.IsReady)
        {
            _lastSubmittedTick = default;

            return;
        }

        var clientId = _client.LocalClientId;

        if (!clientId.IsValid)
        {
            return;
        }

        foreach (var item in Runtime.EcsWorld
                     .QueryReadOnly<MultiplayerPlayer>())
        {
            if (item.Component.ClientId != clientId.Value)
            {
                continue;
            }

            if (_client.TryGetNetworkId(
                    item.Entity,
                    out var networkId))
            {
                _localPlayerId = networkId;

                return;
            }
        }
    }

    private void SubmitMovement()
    {
        if (!_localPlayerId.IsValid ||
            !_client!.TryGetTargetTick(out var targetTick))
        {
            return;
        }

        if (targetTick.Value <= _lastSubmittedTick.Value)
        {
            return;
        }

        var (x, y) = _actions.ReadMovement(
            Runtime.Services.Input);

        if (x == 0 && y == 0)
        {
            return;
        }

        var command = new MovePlayerCommand(
            _localPlayerId.Value,
            x,
            y);

        if (_client.SendCommand(targetTick, command))
        {
            _lastSubmittedTick = targetTick;
        }
    }

    protected override void OnRender(
        double interpolationAlpha)
    {
        var graphics = Runtime.Services.Graphics;

        MultiplayerRenderer.Render(
            Runtime.EcsWorld,
            graphics,
            _localPlayerId);

        graphics.Submit(
            new DrawDebugTextCommand(
                $"Connection: {_client!.State}",
                new Vector2(16f, 16f),
                DebugColor.White,
                1f,
                DebugRenderSpace.Screen));

        graphics.Submit(
            new DrawDebugTextCommand(
                $"Client ID: {_client.LocalClientId.Value}",
                new Vector2(16f, 36f),
                DebugColor.White,
                1f,
                DebugRenderSpace.Screen));

        graphics.Submit(
            new DrawDebugTextCommand(
                $"Replicas: {_client.ReplicaCount}",
                new Vector2(16f, 56f),
                DebugColor.White,
                1f,
                DebugRenderSpace.Screen));

        graphics.Submit(
            new DrawDebugTextCommand(
                $"Server tick: {_client.LastServerTick.Value}",
                new Vector2(16f, 76f),
                DebugColor.White,
                1f,
                DebugRenderSpace.Screen));

        graphics.Submit(
            new DrawDebugTextCommand(
                $"Can send: {_client.CanSendCommands}",
                new Vector2(16f, 96f),
                DebugColor.White,
                1f,
                DebugRenderSpace.Screen));
    }

    protected override void OnShutdown()
    {
        var client = _client;

        _client = null;

        client?.Dispose();
    }
}