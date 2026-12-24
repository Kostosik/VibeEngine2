using Engine.Hosting.Browser;
using Engine.Content.Browser;
using Engine.Core.Assets;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

namespace Game.Browser.Integration;

[SupportedOSPlatform("browser")]
public static partial class BrowserEntryPoint
{
    private static BrowserGameHostSession? _session;
    private static bool _starting;
    private static BrowserIntegrationGame? _game;

    [JSExport]
    public static string GetNetworkStatus()
    {
        return _game?.NetworkStatus ?? "Stopped";
    }

    [JSExport]
    public static async Task StartAsync(
        string applicationBaseUri)
    {
        if (_starting)
        {
            throw new InvalidOperationException(
                "Browser game startup is already in progress.");
        }

        if (_session is { IsShutdown: false })
        {
            throw new InvalidOperationException(
                "Browser game is already running.");
        }

        _session = null;
        _starting = true;

        try
        {
            ReadOnlyMemory<byte> fontData;

            using (var client = new HttpClient())
            {
                await using var source =
                    await BrowserAssetSource.OpenAsync(
                        client,
                        new Uri(applicationBaseUri));

                fontData = await source.LoadAsync(
                    new AssetPath("Fonts/DejaVuSans.ttf"));
            }

            _session = await BrowserGameHost.StartAsync(
                runtime =>
                {
                    var game = new BrowserIntegrationGame(
                        runtime,
                        fontData);

                    _game = game;

                    return game;
                },
                new BrowserGraphicsOptions
                {
                    CanvasElementId = "game-canvas",
                    WebGLModuleUrl =
                        "/_content/Engine.Graphics.WebGL/webgl.js"
                });
        }
        catch
        {
            _session = null;
            _game = null;

            throw;
        }
        finally
        {
            _starting = false;
        }
    }

    [JSExport]
    public static bool Frame(double deltaSeconds)
    {
        var session = _session;

        if (session is null || session.IsShutdown)
        {
            return false;
        }

        return session.Frame(deltaSeconds);
    }

    [JSExport]
    public static void Stop()
    {
        var session = _session;

        _session = null;
        _game = null;

        session?.Shutdown();
    }
}