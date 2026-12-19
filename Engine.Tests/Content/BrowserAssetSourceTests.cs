using System.Net;
using Engine.Content.Assets;
using Engine.Content.Browser;
using Engine.Core.Assets;

namespace Engine.Tests.Content;

public sealed class BrowserAssetSourceTests
{
    private static readonly AssetPath Path = new("Data/a #ü.bin");
    private static readonly Uri BaseUri = new("https://example.test/games/rpg/");
    private static readonly byte[] Payload = [1, 2, 3];

    [Fact]
    public async Task AsyncReadsAndExplicitPreload_UseCorrectSubdirectoryAndOwnership()
    {
        var reads = 0;
        using var client = CreateClient((request, _) =>
        {
            Assert.Equal("/games/rpg/Assets/Data/a%20%23%C3%BC.bin",
                request.RequestUri!.AbsolutePath);
            reads++;
            return Task.FromResult(Response(Payload));
        });
        await using var source = await BrowserAssetSource.OpenAsync(client, BaseUri);

        Assert.Throws<InvalidOperationException>(() => source.Load(Path));
        Assert.Equal(Payload, (await source.LoadAsync(Path)).ToArray());
        Assert.Throws<InvalidOperationException>(() => source.Load(Path));

        await source.PreloadAsync([Path, Path]);

        Assert.Equal(Payload, source.Load(Path).ToArray());
        Assert.Equal(Payload, (await source.LoadAsync(Path)).ToArray());
        Assert.Equal(2, reads);
        Assert.True(source.ReleasePreloaded(Path));
        Assert.Throws<InvalidOperationException>(() => source.Load(Path));
    }

    [Fact]
    public async Task MissingAndMismatchedFiles_AreNotRetainedAndCanBeRetried()
    {
        var attempt = 0;
        using var client = CreateClient((_, _) => Task.FromResult(++attempt switch
        {
            1 => new HttpResponseMessage(HttpStatusCode.NotFound),
            2 => Response([1]),
            _ => Response(Payload)
        }));
        await using var source = await BrowserAssetSource.OpenAsync(client, BaseUri);

        await Assert.ThrowsAsync<FileNotFoundException>(
            () => source.LoadAsync(new AssetPath("missing.bin")).AsTask());
        await Assert.ThrowsAsync<FileNotFoundException>(
            () => source.PreloadAsync([Path]).AsTask());
        await Assert.ThrowsAsync<InvalidDataException>(
            () => source.PreloadAsync([Path]).AsTask());
        Assert.Throws<InvalidOperationException>(() => source.Load(Path));

        await source.PreloadAsync([Path]);
        Assert.Equal(Payload, source.Load(Path).ToArray());
    }

    [Fact]
    public async Task CancellationAndDispose_CancelActiveReads()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var client = CreateClient(async (_, token) =>
        {
            started.TrySetResult();
            await Task.Delay(Timeout.Infinite, token);
            return Response(Payload);
        });
        await using var source = await BrowserAssetSource.OpenAsync(client, BaseUri);
        using var caller = new CancellationTokenSource();

        var cancelled = source.LoadAsync(Path, caller.Token).AsTask();
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        caller.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => cancelled.WaitAsync(TimeSpan.FromSeconds(5)));

        var active = source.PreloadAsync([Path]).AsTask();
        await source.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => active.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Throws<ObjectDisposedException>(() => source.Load(Path));

        // A new session has independent source state and the borrowed client survives.
        await using var reopened = await BrowserAssetSource.OpenAsync(client, BaseUri);
        Assert.Throws<InvalidOperationException>(() => reopened.Load(Path));
    }

    [Fact]
    public async Task TimeoutWhileReadingBody_DoesNotRetainBytesAndCanBeRetried()
    {
        var attempt = 0;
        var blocking = new BlockingContent();
        using var client = CreateClient((_, _) => Task.FromResult(++attempt == 1
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = blocking }
            : Response(Payload)));
        client.Timeout = TimeSpan.FromMilliseconds(500);
        await using var source = await BrowserAssetSource.OpenAsync(client, BaseUri);

        using var fallback = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var load = source.PreloadAsync([Path], fallback.Token).AsTask();
        await blocking.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => load);
        Assert.False(fallback.IsCancellationRequested);
        Assert.Throws<InvalidOperationException>(() => source.Load(Path));

        await source.PreloadAsync([Path]);
        Assert.Equal(Payload, source.Load(Path).ToArray());
    }

    private sealed class BlockingContent : HttpContent
    {
        public TaskCompletionSource Started { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override Task SerializeToStreamAsync(
            Stream stream, TransportContext? context) =>
            SerializeToStreamAsync(stream, context, CancellationToken.None);

        protected override async Task SerializeToStreamAsync(
            Stream stream, TransportContext? context, CancellationToken cancellationToken)
        {
            Started.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    private static HttpClient CreateClient(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> load)
    {
        var manifest = new AssetCatalogManifest
        {
            Assets =
            [
                new(Path.Value, Payload.Length,
                    new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc))
            ]
        };

        return new HttpClient(new DelegateHandler((request, token) =>
            request.RequestUri!.AbsolutePath.EndsWith("/asset-catalog.json")
                ? Task.FromResult(Response(manifest.Serialize()))
                : load(request, token)));
    }

    private static HttpResponseMessage Response(byte[] data) =>
        new(HttpStatusCode.OK) { Content = new ByteArrayContent(data) };

    private sealed class DelegateHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            send(request, cancellationToken);
    }
}
