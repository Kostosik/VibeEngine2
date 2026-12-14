using Engine.Graphics.Resources;

namespace Engine.Graphics3D.Models;

public sealed class ModelTextureResourceUploader
{
    private readonly ImageTextureLoader _imageLoader = new();

    public ModelTextureResource Upload(
        ModelData model,
        ITextureManager textureManager)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(textureManager);

        var textureHandles = new Dictionary<
            (int TextureIndex, TextureColorSpace ColorSpace),
            TextureHandle>();

        var sharedHandles = new Dictionary<TextureUploadKey, TextureHandle>();

        var createdHandles = new List<TextureHandle>();

        try
        {
            foreach (var material in model.Materials.Span)
            {
                UploadTexture(
                    model,
                    material.BaseColorTexture,
                    TextureColorSpace.Srgb,
                    textureManager,
                    textureHandles,
                    sharedHandles,
                    createdHandles);

                UploadTexture(
                    model,
                    material.EmissiveTexture,
                    TextureColorSpace.Srgb,
                    textureManager,
                    textureHandles,
                    sharedHandles,
                    createdHandles);

                UploadTexture(
                    model,
                    material.MetallicRoughnessTexture,
                    TextureColorSpace.Linear,
                    textureManager,
                    textureHandles,
                    sharedHandles,
                    createdHandles);

                UploadTexture(
                    model,
                    material.NormalTexture,
                    TextureColorSpace.Linear,
                    textureManager,
                    textureHandles,
                    sharedHandles,
                    createdHandles);

                UploadTexture(
                    model,
                    material.OcclusionTexture,
                    TextureColorSpace.Linear,
                    textureManager,
                    textureHandles,
                    sharedHandles,
                    createdHandles);
            }

            return new ModelTextureResource(
                textureManager,
                textureHandles,
                createdHandles);
        }
        catch (Exception uploadError)
        {
            var cleanupErrors = new List<Exception>();

            for (var i = createdHandles.Count - 1; i >= 0; i--)
            {
                var handle = createdHandles[i];

                try
                {
                    textureManager.Destroy(handle);
                }
                catch (Exception cleanupError)
                {
                    cleanupErrors.Add(new InvalidOperationException(
                        $"Failed to release texture handle {handle.Value} " +
                        "after model texture upload failure.",
                        cleanupError));
                }
            }

            if (cleanupErrors.Count > 0)
            {
                cleanupErrors.Insert(0, uploadError);

                throw new AggregateException(
                    "Model texture upload failed and cleanup was incomplete.",
                    cleanupErrors);
            }

            throw;
        }
    }

    private void UploadTexture(
        ModelData model,
        ModelTextureInfoData? textureInfo,
        TextureColorSpace colorSpace,
        ITextureManager textureManager,
        Dictionary<
            (int TextureIndex, TextureColorSpace ColorSpace),
            TextureHandle> textureHandles,
        Dictionary<TextureUploadKey, TextureHandle> sharedHandles,
        List<TextureHandle> createdHandles)
    {
        if (textureInfo is null)
            return;

        var mappingKey = (textureInfo.TextureIndex, colorSpace);

        if (textureHandles.ContainsKey(mappingKey))
            return;

        var modelTexture = model.Textures.Span[textureInfo.TextureIndex];

        var image = model.Images.Span[modelTexture.ImageIndex];

        var samplerData = modelTexture.SamplerIndex is int samplerIndex
            ? model.Samplers.Span[samplerIndex]
            : ModelSamplerData.Default;

        var sampler = CreateSampler(samplerData);

        var uploadKey = new TextureUploadKey(
            modelTexture.ImageIndex,
            sampler,
            colorSpace);

        if (sharedHandles.TryGetValue(uploadKey, out var sharedHandle))
        {
            textureHandles.Add(mappingKey, sharedHandle);
            return;
        }

        var decoded = _imageLoader.Load(
            image.EncodedData,
            colorSpace);

        var uploadData = new TextureData(
            decoded.Description with
            {
                Sampler = sampler,
                GenerateMipmaps = RequiresMipmaps(
                    sampler.Minification)
            },
            decoded.Pixels);

        var handle = textureManager.Create(uploadData);

        if (!handle.IsValid)
        {
            throw new InvalidOperationException(
                $"Texture manager returned an invalid handle " +
                $"for model texture {textureInfo.TextureIndex}.");
        }

        // Регистрируем ресурс до Exists, чтобы он попал в cleanup.
        createdHandles.Add(handle);

        if (!textureManager.Exists(handle))
        {
            throw new InvalidOperationException(
                $"Created texture handle {handle.Value} does not exist.");
        }

        sharedHandles.Add(uploadKey, handle);
        textureHandles.Add(mappingKey, handle);
    }

    private static TextureSamplerDescription CreateSampler(
        ModelSamplerData sampler)
    {
        return new TextureSamplerDescription(
            sampler.MinificationFilter ??
                TextureFilter.LinearMipmapLinear,

            sampler.MagnificationFilter ??
                TextureFilter.Linear,

            sampler.WrapS,
            sampler.WrapT);
    }

    private static bool RequiresMipmaps(TextureFilter filter)
    {
        return filter is
            TextureFilter.NearestMipmapNearest or
            TextureFilter.LinearMipmapNearest or
            TextureFilter.NearestMipmapLinear or
            TextureFilter.LinearMipmapLinear;
    }

    private readonly record struct TextureUploadKey(
        int ImageIndex,
        TextureSamplerDescription Sampler,
        TextureColorSpace ColorSpace);
}