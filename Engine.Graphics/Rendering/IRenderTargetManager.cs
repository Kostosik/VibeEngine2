namespace Engine.Graphics.Resources;

public interface IRenderTargetManager
{
    RenderTargetHandle Create(
        RenderTargetDescription description);

    bool Exists(
        RenderTargetHandle target);

    RenderTargetDescription GetDescription(
        RenderTargetHandle target);

    /// <summary>
    /// Returns the sampleable depth texture of a render target.
    /// Throws when the target does not use a texture depth attachment.
    /// </summary>
    TextureHandle GetDepthTexture(RenderTargetHandle target)
    {
        throw new NotSupportedException(
            "This render target manager does not support sampleable depth textures.");
    }

    TextureHandle GetColorTexture(
        RenderTargetHandle target);

    void Destroy(
        RenderTargetHandle target);

    void Resize(
    RenderTargetHandle target,
    int width,
    int height);
}