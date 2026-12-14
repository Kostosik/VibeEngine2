using Engine.Graphics.Resources;

namespace Engine.Graphics.Rendering.RenderGraph;

/// <summary>
/// Describes the properties required by a logical render-graph texture.
/// </summary>
public readonly record struct RenderGraphResourceDescriptor(
    int Width,
    int Height,
    TextureFormat Format = TextureFormat.Rgba8)
{
    public RenderTargetDepthAttachmentMode DepthAttachmentMode { get; init; }
    = RenderTargetDepthAttachmentMode.Renderbuffer;
    public TextureColorSpace ColorSpace { get; init; }
        = TextureColorSpace.Linear;

    public bool HasDepthAttachment { get; init; } = true;

    public void Validate()
    {
        new RenderTargetDescription(
            Width,
            Height,
            Format,
            HasDepthAttachment)
        {
            ColorSpace = ColorSpace,
            DepthAttachmentMode = DepthAttachmentMode
        }.Validate();
    }

    public RenderTargetDescription ToRenderTargetDescription()
    {
        Validate();

        return new RenderTargetDescription(
            Width,
            Height,
            Format,
            HasDepthAttachment)
        {
            ColorSpace = ColorSpace,
            DepthAttachmentMode = DepthAttachmentMode
        };
    }

    public static RenderGraphResourceDescriptor From(
        RenderTargetDescription description)
    {
        description.Validate();

        return new RenderGraphResourceDescriptor(
            description.Width,
            description.Height,
            description.Format)
        {
            ColorSpace = description.ColorSpace,
            HasDepthAttachment = description.HasDepthAttachment,
            DepthAttachmentMode = description.DepthAttachmentMode
        };
    }
}