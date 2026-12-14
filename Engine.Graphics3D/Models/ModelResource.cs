using Engine.Graphics.Resources;
using Engine.Graphics3D.Resources;

namespace Engine.Graphics3D.Models;

/// <summary>
/// GPU-представление модели.
/// Владеет созданными MeshHandle и освобождает их при Dispose.
/// </summary>
public sealed class ModelResource : IDisposable
{
    private readonly IMeshManager _meshManager;
    private readonly MeshHandle[][] _primitiveMeshes;
    private readonly ModelTextureResource? _textureResource;
    private bool _disposeStarted;
    private bool _disposed;

    public ModelData Data { get; }

    internal ModelResource(
        ModelData data,
        IMeshManager meshManager,
        MeshHandle[][] primitiveMeshes,
        ModelTextureResource? textureResource = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(meshManager);
        ArgumentNullException.ThrowIfNull(primitiveMeshes);

        var modelMeshes = data.Meshes.Span;

        if (primitiveMeshes.Length != modelMeshes.Length)
        {
            throw new ArgumentException(
                "Primitive mesh mapping does not match model mesh count.",
                nameof(primitiveMeshes));
        }

        _primitiveMeshes = new MeshHandle[primitiveMeshes.Length][];

        for (var i = 0; i < primitiveMeshes.Length; i++)
        {
            ArgumentNullException.ThrowIfNull(primitiveMeshes[i]);

            var expectedCount = modelMeshes[i].PrimitiveCount;

            if (primitiveMeshes[i].Length != expectedCount)
            {
                throw new ArgumentException(
                    $"Primitive mapping for mesh {i} is invalid.",
                    nameof(primitiveMeshes));
            }

            _primitiveMeshes[i] = primitiveMeshes[i].ToArray();

            foreach (var handle in _primitiveMeshes[i])
            {
                if (!handle.IsValid)
                {
                    throw new ArgumentException(
                        $"Mesh {i} contains an invalid GPU handle.",
                        nameof(primitiveMeshes));
                }
            }
        }

        Data = data;
        _meshManager = meshManager;
        _textureResource = textureResource;
    }

    public bool TryGetTexture(
    int textureIndex,
    TextureColorSpace colorSpace,
    out TextureHandle texture)
    {
        if (_disposeStarted)
            throw new ObjectDisposedException(nameof(ModelResource));

        if (_textureResource is null)
        {
            texture = default;
            return false;
        }

        return _textureResource.TryGetTexture(
            textureIndex,
            colorSpace,
            out texture);
    }

    public TextureHandle GetTexture(
        int textureIndex,
        TextureColorSpace colorSpace)
    {
        if (_disposeStarted)
            throw new ObjectDisposedException(nameof(ModelResource));

        if (_textureResource is null)
        {
            throw new KeyNotFoundException(
                "Model has no uploaded texture resources.");
        }

        return _textureResource.GetTexture(textureIndex, colorSpace);
    }

    public MeshHandle GetPrimitiveMesh(
        int meshIndex,
        int primitiveIndex)
    {
        if (_disposeStarted)
        {
            throw new ObjectDisposedException(nameof(ModelResource));
        }

        if ((uint)meshIndex >= (uint)_primitiveMeshes.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(meshIndex));
        }

        var primitives = _primitiveMeshes[meshIndex];

        if ((uint)primitiveIndex >= (uint)primitives.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(primitiveIndex));
        }

        return primitives[primitiveIndex];
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposeStarted = true;

        var errors = new List<Exception>();

        if (_textureResource is not null)
        {
            try
            {
                _textureResource.Dispose();
            }
            catch (Exception exception)
            {
                errors.Add(new InvalidOperationException(
                    "Failed to release model textures.",
                    exception));
            }
        }

        for (var meshIndex = 0;
             meshIndex < _primitiveMeshes.Length;
             meshIndex++)
        {
            var primitives = _primitiveMeshes[meshIndex];

            for (var primitiveIndex = 0;
                 primitiveIndex < primitives.Length;
                 primitiveIndex++)
            {
                var handle = primitives[primitiveIndex];

                if (!handle.IsValid)
                    continue;

                try
                {
                    _meshManager.Destroy(handle);

                    // Удаляем handle из списка владения
                    // только после успешного освобождения.
                    primitives[primitiveIndex] = MeshHandle.Invalid;
                }
                catch (Exception exception)
                {
                    errors.Add(new InvalidOperationException(
                        $"Failed to destroy mesh handle {handle.Value}.",
                        exception));
                }
            }
        }

        if (errors.Count > 0)
        {
            throw new AggregateException(
                "One or more model GPU resources could not be released.",
                errors);
        }

        _disposed = true;
    }
}