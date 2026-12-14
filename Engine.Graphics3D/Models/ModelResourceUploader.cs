using Engine.Graphics3D.Resources;

namespace Engine.Graphics3D.Models;

/// <summary>
/// Creates GPU resources from CPU-side ModelData.
/// </summary>
public sealed class ModelResourceUploader
{
    public ModelResource Upload(
        ModelData model,
        IMeshManager meshManager)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(meshManager);

        var meshes = model.Meshes.Span;

        var primitiveMeshes = new MeshHandle[meshes.Length][];

        var createdHandles = new List<MeshHandle>();
        var uniqueHandles = new HashSet<MeshHandle>();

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

                    // Регистрируем handle до дальнейших проверок,
                    // чтобы он попал в cleanup при любой последующей ошибке.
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

            return new ModelResource(
                model,
                meshManager,
                primitiveMeshes);
        }
        catch (Exception uploadError)
        {
            var cleanupErrors = new List<Exception>();

            // Освобождаем уже созданные ресурсы в обратном порядке.
            for (var i = createdHandles.Count - 1; i >= 0; i--)
            {
                var handle = createdHandles[i];

                try
                {
                    meshManager.Destroy(handle);
                }
                catch (Exception cleanupError)
                {
                    cleanupErrors.Add(new InvalidOperationException(
                        $"Failed to release mesh handle {handle.Value} " +
                        "after model upload failure.",
                        cleanupError));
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
}