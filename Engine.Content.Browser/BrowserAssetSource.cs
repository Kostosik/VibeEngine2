using System.Net;
using Engine.Content.Assets;
using Engine.Core.Assets;

namespace Engine.Content.Browser;

/// <summary>
/// HTTP asset source for a published browser package. Synchronous reads require
/// explicit preload; ordinary asynchronous reads do not retain raw bytes.
/// </summary>
public sealed class BrowserAssetSource :
    IAssetSource,
    IAsyncAssetSource,
    IAsyncDisposable
{
    private readonly HttpClient _client;
    private readonly Uri _assetsBaseUri;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly object _sync = new();
    private readonly Dictionary<AssetPath, ReadOnlyMemory<byte>> _preloaded = new();
    private readonly TaskCompletionSource _drained =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private TaskCompletionSource? _disposeCompletion;
    private int _activeReads;

    public ManifestContentCatalog Catalog { get; }

    private BrowserAssetSource(
        HttpClient client,
        Uri assetsBaseUri,
        ManifestContentCatalog catalog)
    {
        _client = client;
        _assetsBaseUri = assetsBaseUri;
        Catalog = catalog;
    }

    /// <summary>
    /// Loads the package manifest. The caller retains ownership of the HTTP client.
    /// The base URI must identify the application directory, including its trailing slash.
    /// </summary>
    public static async Task<BrowserAssetSource> OpenAsync(
        HttpClient client,
        Uri applicationBaseUri,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(applicationBaseUri);

        if (!applicationBaseUri.IsAbsoluteUri ||
            applicationBaseUri.Scheme is not ("http" or "https") ||
            !applicationBaseUri.AbsolutePath.EndsWith('/') ||
            applicationBaseUri.Query.Length != 0 ||
            applicationBaseUri.Fragment.Length != 0)
        {
            throw new ArgumentException(
                "Expected an absolute HTTP(S) application directory URI ending in '/'.",
                nameof(applicationBaseUri));
        }

        var catalogUri = new Uri(applicationBaseUri, AssetCatalogManifest.FileName);
        var bytes = await DownloadAsync(client, catalogUri, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        var catalog = new ManifestContentCatalog(AssetCatalogManifest.Deserialize(bytes));
        return new BrowserAssetSource(
            client,
            new Uri(applicationBaseUri, AssetCatalogManifest.AssetsDirectoryName + "/"),
            catalog);
    }

    public ReadOnlyMemory<byte> Load(AssetPath path)
    {
        lock (_sync)
        {
            ThrowIfDisposed();
            GetAsset(path);

            if (_preloaded.TryGetValue(path, out var data))
                return data;

            throw new InvalidOperationException(
                $"Asset '{path}' is not preloaded. Use PreloadAsync or LoadAsync.");
        }
    }

    public ValueTask<ReadOnlyMemory<byte>> LoadAsync(
        AssetPath path,
        CancellationToken cancellationToken = default) =>
        ReadAsync(path, retain: false, cancellationToken);

    /// <summary>
    /// Sequentially preloads the requested files. On failure, previously
    /// completed files remain available until released or disposed.
    /// </summary>
    public async ValueTask PreloadAsync(
        IEnumerable<AssetPath> paths,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(paths);
        lock (_sync)
            ThrowIfDisposed();

        cancellationToken.ThrowIfCancellationRequested();

        foreach (var path in paths)
            await ReadAsync(path, retain: true, cancellationToken);
    }

    public bool ReleasePreloaded(AssetPath path)
    {
        lock (_sync)
        {
            ThrowIfDisposed();
            return _preloaded.Remove(path);
        }
    }

    private async ValueTask<ReadOnlyMemory<byte>> ReadAsync(
        AssetPath path,
        bool retain,
        CancellationToken cancellationToken)
    {
        CancellationTokenSource linked;
        ContentAsset asset;

        lock (_sync)
        {
            ThrowIfDisposed();
            cancellationToken.ThrowIfCancellationRequested();
            asset = GetAsset(path);

            if (_preloaded.TryGetValue(path, out var data))
                return data;

            linked = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken, _lifetime.Token);
            _activeReads++;
        }

        try
        {
            var relative = string.Join("/", path.Value.Split('/')
                .Select(Uri.EscapeDataString));
            var uri = new Uri(_assetsBaseUri, relative);
            var bytes = await DownloadAsync(_client, uri, linked.Token);
            linked.Token.ThrowIfCancellationRequested();

            if (bytes.LongLength != asset.SizeBytes)
                throw new InvalidDataException(
                    $"Asset '{path}' length does not match the published catalog.");

            lock (_sync)
            {
                linked.Token.ThrowIfCancellationRequested();
                ThrowIfDisposed();

                if (retain)
                    _preloaded[path] = bytes;

                return bytes;
            }
        }
        finally
        {
            linked.Dispose();
            lock (_sync)
            {
                _activeReads--;
                if (_disposeCompletion is not null && _activeReads == 0)
                    _drained.TrySetResult();
            }
        }
    }

    private ContentAsset GetAsset(AssetPath path)
    {
        if (!Catalog.TryGet(path, out var asset) || asset is null)
            throw new FileNotFoundException($"Asset '{path}' is not registered.", path.Value);

        return asset;
    }

    private static async Task<byte[]> DownloadAsync(
        HttpClient client,
        Uri uri,
        CancellationToken cancellationToken)
    {
        // The source returns complete byte buffers, not streams. Keep the
        // client's timeout and cancellation active while receiving the body.
        using var response = await client.GetAsync(
            uri, HttpCompletionOption.ResponseContentRead, cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new FileNotFoundException($"Asset '{uri}' was not found.", uri.ToString());

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsByteArrayAsync(cancellationToken);
    }

    private void ThrowIfDisposed() =>
        ObjectDisposedException.ThrowIf(_disposeCompletion is not null, this);

    public ValueTask DisposeAsync()
    {
        TaskCompletionSource completion;

        lock (_sync)
        {
            if (_disposeCompletion is not null)
                return new ValueTask(_disposeCompletion.Task);

            completion = new TaskCompletionSource(
                TaskCreationOptions.RunContinuationsAsynchronously);
            _disposeCompletion = completion;
            _preloaded.Clear();

            if (_activeReads == 0)
                _drained.TrySetResult();
        }

        _ = CompleteDisposeAsync(completion);
        return new ValueTask(completion.Task);
    }

    private async Task CompleteDisposeAsync(TaskCompletionSource completion)
    {
        Exception? cancellationError = null;

        try
        {
            try
            {
                _lifetime.Cancel();
            }
            catch (Exception exception)
            {
                cancellationError = exception;
            }

            await _drained.Task;
            _lifetime.Dispose();

            if (cancellationError is not null)
                completion.TrySetException(cancellationError);
            else
                completion.TrySetResult();
        }
        catch (Exception exception)
        {
            completion.TrySetException(exception);
        }
    }
}
