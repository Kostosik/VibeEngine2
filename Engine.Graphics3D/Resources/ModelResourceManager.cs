using Engine.Content;
using Engine.Core.Assets;
using Engine.Graphics.Resources;
using Engine.Graphics3D.Models;

namespace Engine.Graphics3D.Resources;

public sealed class ModelResourceManager : IModelResourceManager
{
    private readonly IContentManager _content;
    private readonly IMeshManager _meshes;
    private readonly ModelResourceUploader _uploader = new();
    private readonly ITextureManager? _textures;
    private readonly Dictionary<AssetPath, ModelResource> _loaded = new();

    private bool _disposed;

    public ModelResourceManager(
        IContentManager content,
        IMeshManager meshes)
        : this(content, meshes, null)
    {
    }

    public ModelResourceManager(
        IContentManager content,
        IMeshManager meshes,
        ITextureManager? textures)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(meshes);

        _content = content;
        _meshes = meshes;
        _textures = textures;
    }

    public ModelResource Load(AssetPath path)
    {
        EnsureNotDisposed();
        EnsurePathValid(path);

        if (_loaded.TryGetValue(path, out var existing))
            return existing;

        var data = _content.Load<ModelData>(path);

        ModelResource resource;

        try
        {
            resource = _textures is null
                ? _uploader.Upload(data, _meshes)
                : _uploader.Upload(data, _meshes, _textures);
        }
        catch (Exception uploadError)
        {
            try
            {
                _content.Unload<ModelData>(path);
            }
            catch (Exception cleanupError)
            {
                throw new AggregateException(
                    "Model upload failed and CPU content cleanup was incomplete.",
                    uploadError,
                    cleanupError);
            }

            throw;
        }

        _loaded.Add(path, resource);

        return resource;
    }

    public bool IsLoaded(AssetPath path)
    {
        EnsureNotDisposed();
        EnsurePathValid(path);

        return _loaded.ContainsKey(path);
    }

    public bool TryGet(
        AssetPath path,
        out ModelResource? resource)
    {
        EnsureNotDisposed();
        EnsurePathValid(path);

        if (_loaded.TryGetValue(path, out var existing))
        {
            resource = existing;
            return true;
        }

        resource = null;
        return false;
    }

    public bool Unload(AssetPath path)
    {
        EnsureNotDisposed();
        EnsurePathValid(path);

        if (!_loaded.TryGetValue(path, out var resource))
            return false;

        // Сначала освобождаем GPU-ресурсы.
        // При ошибке запись остаётся в кеше для повторной попытки.
        resource.Dispose();

        // Затем освобождаем ссылку на CPU-данные.
        _content.Unload<ModelData>(path);

        _loaded.Remove(path);

        return true;
    }

    public void UnloadAll()
    {
        EnsureNotDisposed();

        var errors = new List<Exception>();

        foreach (var path in _loaded.Keys.ToArray())
        {
            try
            {
                Unload(path);
            }
            catch (Exception exception)
            {
                errors.Add(new InvalidOperationException(
                    $"Failed to unload model '{path}'.",
                    exception));
            }
        }

        if (errors.Count > 0)
        {
            throw new AggregateException(
                "One or more model resources could not be unloaded.",
                errors);
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        UnloadAll();

        _disposed = true;
    }

    private static void EnsurePathValid(AssetPath path)
    {
        if (string.IsNullOrWhiteSpace(path.Value))
        {
            throw new ArgumentException(
                "Asset path must be valid.",
                nameof(path));
        }
    }

    private void EnsureNotDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }
}