using Engine.Graphics.Resources;
using Engine.Graphics3D.Resources;

namespace Engine.Graphics3D.Models;

/// <summary>
/// Creates GPU resources from CPU-side ModelData.
/// </summary>
public sealed class ModelResourceUploader
{
    private readonly ModelTextureResourceUploader _textureUploader = new();

    public ModelResource Upload(
        ModelData model,
        IMeshManager meshManager)
    {
        return UploadCore(model, meshManager, null);
    }

    public ModelResource Upload(
        ModelData model,
        IMeshManager meshManager,
        ITextureManager textureManager)
    {
        ArgumentNullException.ThrowIfNull(textureManager);

        return UploadCore(model, meshManager, textureManager);
    }

    private ModelResource UploadCore(
    ModelData model,
    IMeshManager meshManager,
    ITextureManager? textureManager)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(meshManager);

        if (textureManager is null && HasTextureReferences(model))
        {
            throw new InvalidOperationException(
                "Model contains material textures, but no texture manager was provided.");
        }

        var meshes = model.Meshes.Span;
        var primitiveMeshes = new MeshHandle[meshes.Length][];

        var createdHandles = new List<MeshHandle>();
        var uniqueHandles = new HashSet<MeshHandle>();

        ModelTextureResource? textureResource = null;

        try
        {
            for (var meshIndex = 0;
                 meshIndex < meshes.Length;
                 meshIndex++)
            {
                var primitives = meshes[meshIndex].Primitives.Span;
                var handles = new MeshHandle[primitives.Length];

                primitiveMeshes[meshIndex] = handles;

                for (var primitiveIndex = 0;
                     primitiveIndex < primitives.Length;
                     primitiveIndex++)
                {
                    var geometry = primitives[primitiveIndex].Geometry;
                    var handle = meshManager.Create(geometry);

                    if (!handle.IsValid)
                    {
                        throw new InvalidOperationException(
                            $"Mesh manager returned an invalid handle " +
                            $"for mesh {meshIndex}, primitive {primitiveIndex}.");
                    }

                    if (!uniqueHandles.Add(handle))
                    {
                        throw new InvalidOperationException(
                            $"Mesh manager returned duplicate handle {handle.Value}.");
                    }

                    createdHandles.Add(handle);

                    if (!meshManager.Exists(handle))
                    {
                        throw new InvalidOperationException(
                            $"Created mesh handle {handle.Value} does not exist.");
                    }

                    handles[primitiveIndex] = handle;
                }
            }

            if (textureManager is not null)
            {
                textureResource = _textureUploader.Upload(
                    model,
                    textureManager);
            }

            return new ModelResource(
                model,
                meshManager,
                primitiveMeshes,
                textureResource);
        }
        catch (Exception uploadError)
        {
            var cleanupErrors = new List<Exception>();

            try
            {
                textureResource?.Dispose();
            }
            catch (Exception exception)
            {
                cleanupErrors.Add(new InvalidOperationException(
                    "Failed to release model textures after upload failure.",
                    exception));
            }

            for (var i = createdHandles.Count - 1; i >= 0; i--)
            {
                var handle = createdHandles[i];

                try
                {
                    meshManager.Destroy(handle);
                }
                catch (Exception exception)
                {
                    cleanupErrors.Add(new InvalidOperationException(
                        $"Failed to release mesh handle {handle.Value} " +
                        "after model upload failure.",
                        exception));
                }
            }

            if (cleanupErrors.Count > 0)
            {
                cleanupErrors.Insert(0, uploadError);

                throw new AggregateException(
                    "Model upload failed and GPU resource cleanup was incomplete.",
                    cleanupErrors);
            }

            throw;
        }
    }

    private static bool HasTextureReferences(ModelData model)
    {
        foreach (var material in model.Materials.Span)
        {
            if (material.BaseColorTexture is not null ||
                material.MetallicRoughnessTexture is not null ||
                material.NormalTexture is not null ||
                material.OcclusionTexture is not null ||
                material.EmissiveTexture is not null)
            {
                return true;
            }
        }

        return false;
    }
}