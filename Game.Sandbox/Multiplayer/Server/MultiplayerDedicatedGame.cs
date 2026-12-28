using Engine.Core.Time;
using Engine.Networking.Connections;
using Engine.Networking.Transport;
using Engine.Runtime;

namespace Game.Sandbox.Multiplayer.Server;

public sealed class MultiplayerDedicatedGame : EngineGame
{
    private readonly NetworkListenEndpoint _endpoint;

    private MultiplayerServer? _server;

    private int _lastPlayerCount;

    public MultiplayerDedicatedGame(
        EngineRuntime runtime,
        NetworkListenEndpoint endpoint)
        : base(runtime)
    {
        _endpoint = endpoint;
    }

    protected override void ConfigureRuntime()
    {
        _server = new MultiplayerServer(
            Runtime,
            _endpoint,
            createLocalParticipant: false);
    }

    protected override void OnInitialize()
    {
        var services = Runtime.Services;

        if (services.HasGraphics ||
            services.HasInput ||
            services.HasCamera ||
            services.HasAudio)
        {
            throw new InvalidOperationException(
                "Dedicated server requires a headless runtime.");
        }

        _server!.Start();

        Console.WriteLine(
            $"Dedicated server started: " +
            $"{_endpoint.Host}:{_endpoint.Port}");

        Console.WriteLine(
            $"Simulation rate: " +
            $"{Runtime.SimulationRate.TicksPerSecond} Hz");

        Console.WriteLine("Press Ctrl+C to stop.");
    }

    protected override void OnUpdate(TimeSnapshot time)
    {
        _server!.Update();
    }

    protected override void OnFixedUpdate(
        SimulationTime time)
    {
        _server!.BeforeFixedUpdate(time);
    }

    protected override void OnAfterFixedUpdate(
        SimulationTime time)
    {
        _server!.AfterFixedUpdate(time);

        var playerCount = _server.PlayerCount;

        if (_lastPlayerCount != playerCount)
        {
            _lastPlayerCount = playerCount;

            Console.WriteLine(
                $"Players: {playerCount}");
        }
    }

    protected override void OnShutdown()
    {
        var server = _server;
        _server = null;

        server?.Dispose();

        Console.WriteLine("Dedicated server stopped.");
    }
}