using Engine.Hosting.Desktop;
using Engine.Hosting.Desktop.SilkNet;
using Engine.Hosting.Server;
using Engine.Serialization.Content;
using Engine.Serialization.UI;
using Engine.UI.Assets;
using Game.Sandbox;
using Engine.Networking.Connections;
using Game.Sandbox.Multiplayer.Server;
using Game.Sandbox.Multiplayer.Client;

if (args.Any(
        arg => string.Equals(
            arg,
            "--dedicated-server",
            StringComparison.OrdinalIgnoreCase)))
{
    using var cancellation =
        new CancellationTokenSource();

    ConsoleCancelEventHandler cancelHandler =
        (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            cancellation.Cancel();
        };

    Console.CancelKeyPress += cancelHandler;

    try
    {
        await DedicatedServerHost.RunAsync(
            runtime => new MultiplayerDedicatedGame(
                runtime,
                new NetworkListenEndpoint(
                    "0.0.0.0",
                    27015)),

            cancellationToken: cancellation.Token);
    }
    finally
    {
        Console.CancelKeyPress -= cancelHandler;
    }

    return;
}

if (args.Any(
        arg => string.Equals(
            arg,
            "--listen-server",
            StringComparison.OrdinalIgnoreCase)))
{
    var multiplayerActions =
        new MultiplayerInputActions();

    SilkNetDesktopHost.Run(
        runtime => new MultiplayerListenGame(
            runtime,
            new NetworkListenEndpoint(
                "0.0.0.0",
                27015),
            multiplayerActions),

        new DesktopGameHostOptions
        {
            Title = "VibeEngine2 - Listen Server",
            Width = 1280,
            Height = 720,
            VSync = true,

            InputActions =
                multiplayerActions.ActionMap
        });

    return;
}

if (args.Any(
        arg => string.Equals(
            arg,
            "--multiplayer-client",
            StringComparison.OrdinalIgnoreCase)))
{
    var localPort = 27016;

    var portIndex = Array.FindIndex(
        args,
        arg => string.Equals(
            arg,
            "--local-port",
            StringComparison.OrdinalIgnoreCase));

    if (portIndex >= 0)
    {
        if (portIndex + 1 >= args.Length ||
            !int.TryParse(
                args[portIndex + 1],
                out localPort) ||
            localPort is < 1 or > 65535)
        {
            Console.Error.WriteLine(
                "Invalid --local-port value.");

            return;
        }
    }

    var multiplayerActions =
        new MultiplayerInputActions();

    SilkNetDesktopHost.Run(
        runtime => new MultiplayerClientGame(
            runtime,
            new NetworkEndpoint(
                "127.0.0.1",
                27015),
            new NetworkListenEndpoint(
                "127.0.0.1",
                localPort),
            multiplayerActions),

        new DesktopGameHostOptions
        {
            Title = $"VibeEngine2 - Client ({localPort})",
            Width = 1280,
            Height = 720,
            VSync = false,

            InputActions =
                multiplayerActions.ActionMap
        });

    return;
}


if (args.Any(
        arg => string.Equals(
            arg,
            "--3d-preview",
            StringComparison.OrdinalIgnoreCase)))
{
    var previewControls = new Sandbox3DPreviewControls();

    SilkNetDesktopHost.Run(
        (DesktopGameHostContext context) =>
            new Sandbox3DPreviewGame(
                context,
                previewControls),

        new DesktopGameHostOptions
        {
            Title = "VibeEngine2 - 3D Preview",
            Width = 1280,
            Height = 720,
            InputActions = previewControls.ActionMap
        });

    return;
}


if (args.Any(
        arg => string.Equals(
            arg,
            "--engine-game-probe",
            StringComparison.OrdinalIgnoreCase)))
{
    SilkNetDesktopHost.Run(
        runtime => new EngineGameProbe(runtime),
        new DesktopGameHostOptions
        {
            Title = "VibeEngine EngineGame Probe",
            Width = 1280,
            Height = 720
        });

    return;

}


var sandboxActions = new SandboxInputActions();

SilkNetDesktopHost.Run(

(DesktopGameHostContext context) =>
    new SandboxGame(
        context,
        sandboxActions),

    new DesktopGameHostOptions
    {

        Title = "VibeEngine2 Sandbox",

        Width = 1280,
        Height = 720,

        InputActions = sandboxActions.ActionMap,

        ConfigureContentLoaders = loaders =>
        {
            loaders.Register(
                new BinaryContentLoader<UiAsset>(
                    new UiAssetSerializer(),
                    asset => asset.Extension.Equals(
                        ".ui",
                        StringComparison.OrdinalIgnoreCase)));
        }
    });