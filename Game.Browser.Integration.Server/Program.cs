using Engine.Hosting.Server.WebSockets;
using Engine.Networking.Sessions;
using Engine.Networking.Transport;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.UseUrls(
    "http://127.0.0.1:8080");

await using var app = builder.Build();

using var transport = new WebSocketTransport();
using var session = new NetworkSession(transport);

app.UseWebSocketTransport(
    "/network",
    transport,
    options =>
    {
        options.AllowedOrigins.Add(
            "http://localhost:8090");

        options.AllowedOrigins.Add(
            "http://127.0.0.1:8090");
    });

session.ConnectionAccepted += connection =>
{
    Console.WriteLine(
        $"Client connected: {connection.Id}");
};

session.PacketReceived += (connection, packet) =>
{
    Console.WriteLine(
        $"Received packet {packet.Id} from {connection}");

    if (!session.Send(connection, packet))
    {
        Console.WriteLine("Echo send failed.");
    }
};

session.ConnectionDisconnected += connection =>
{
    Console.WriteLine(
        $"Client disconnected: {connection.Id}");
};

session.Start();

using var shutdown =
    CancellationTokenSource.CreateLinkedTokenSource(
        app.Lifetime.ApplicationStopping);

var networkPump = RunNetworkPumpAsync(
    session,
    shutdown.Token);

try
{
    await app.RunAsync();
}
finally
{
    shutdown.Cancel();
    await networkPump;
}

static async Task RunNetworkPumpAsync(
    NetworkSession session,
    CancellationToken cancellationToken)
{
    using var timer = new PeriodicTimer(
        TimeSpan.FromMilliseconds(2));

    try
    {
        while (await timer.WaitForNextTickAsync(
                   cancellationToken))
        {
            session.Update();
        }
    }
    catch (OperationCanceledException)
        when (cancellationToken.IsCancellationRequested)
    {
    }
}