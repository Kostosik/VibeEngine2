using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Text.Json;
using Engine.Content;
using Engine.Content.Assets;
using Engine.Content.Browser;
using Engine.Content.Loading;
using Engine.Core.Assets;

namespace Game.Browser.Integration;

[SupportedOSPlatform("browser")]
public static partial class BrowserContentSmoke
{
    [JSExport]
    public static async Task<string> RunAsync(string applicationBaseUri)
    {
        var startup = new AssetPath("ContentSmoke/start.json");
        var runtime = new AssetPath("ContentSmoke/runtime.json");
        using var client = new HttpClient();
        await using var source = await BrowserAssetSource.OpenAsync(
            client, new Uri(applicationBaseUri));

        await source.PreloadAsync([startup]);

        await using var content = new ContentManager(
            source, source.Catalog, new ContentLoaderRegistry());
        content.Register(new ContentPipeline<ProbeAsset, ProbeAsset>(
            new ProbeImporter(), new ProbeProcessor()));

        if (content.Load<ProbeAsset>(startup).Value != 1)
            throw new InvalidOperationException("Preloaded content mismatch.");

        var first = await content.LoadAsync<ProbeAsset>(runtime);
        var second = await content.LoadAsync<ProbeAsset>(runtime);

        if (first.Value != 2 || !ReferenceEquals(first, second))
            throw new InvalidOperationException("Async content or typed cache mismatch.");

        content.Unload<ProbeAsset>(runtime);
        content.Unload<ProbeAsset>(runtime);
        content.Unload<ProbeAsset>(startup);

        if (!source.ReleasePreloaded(startup) || content.IsLoaded<ProbeAsset>(runtime))
            throw new InvalidOperationException("Resource release failed.");

        var font = new AssetPath("Fonts/ARIAL.TTF");
        var fontChecked = source.Catalog.Contains(font);
        if (fontChecked && (await source.LoadAsync(font)).IsEmpty)
            throw new InvalidOperationException("Published font bytes are empty.");

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        try
        {
            await source.LoadAsync(startup, cancellation.Token);
            throw new InvalidOperationException("Cancelled asset request completed.");
        }
        catch (OperationCanceledException)
        {
        }

        // Browser fetch is asynchronous. Disposing a session with an active
        // fetch must cancel and drain the source before the client is released.
        await using var closing = await BrowserAssetSource.OpenAsync(
            client, new Uri(applicationBaseUri));
        var pending = closing.LoadAsync(runtime).AsTask();
        await closing.DisposeAsync();

        try
        {
            await pending;
            throw new InvalidOperationException("Disposed source completed an active request.");
        }
        catch (OperationCanceledException)
        {
        }

        return fontChecked ? "PASS (font bytes verified)" : "PASS";
    }

    private sealed record ProbeAsset(int Value);

    private sealed class ProbeImporter : IContentImporter<ProbeAsset>
    {
        public bool CanImport(ContentAsset asset) => asset.Extension == ".json";

        public ProbeAsset Import(AssetPath path, ReadOnlyMemory<byte> data)
        {
            using var document = JsonDocument.Parse(data);
            return new ProbeAsset(document.RootElement.GetProperty("value").GetInt32());
        }
    }

    private sealed class ProbeProcessor : IContentProcessor<ProbeAsset, ProbeAsset>
    {
        public ProbeAsset Process(AssetPath path, ProbeAsset source, IContentLoadContext context) =>
            source;
    }
}
