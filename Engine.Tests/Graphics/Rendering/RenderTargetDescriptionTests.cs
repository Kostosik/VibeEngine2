using Engine.Graphics.Resources;

namespace Engine.Tests.Graphics.Rendering;

public sealed class RenderTargetDescriptionTests
{
    [Fact]
    public void Constructor_DefaultsToLinearColorSpace()
    {
        var description = new RenderTargetDescription(
            128,
            128);

        Assert.Equal(
            TextureColorSpace.Linear,
            description.ColorSpace);
    }

    [Fact]
    public void Validate_RejectsSrgbForFloatFormat()
    {
        var description = new RenderTargetDescription(
            128,
            128,
            TextureFormat.Rgba16Float)
        {
            ColorSpace = TextureColorSpace.Srgb
        };

        Assert.Throws<ArgumentException>(
            description.Validate);
    }

    [Fact]
    public void Constructor_DefaultsToRenderbufferDepthAttachment()
    {
        var description = new RenderTargetDescription(128, 128);

        Assert.True(description.HasDepthAttachment);
        Assert.Equal(
            RenderTargetDepthAttachmentMode.Renderbuffer,
            description.DepthAttachmentMode);
    }

    [Fact]
    public void Validate_RejectsDepthFormatAsColorAttachment()
    {
        var description = new RenderTargetDescription(
            128,
            128,
            TextureFormat.Depth32Float);

        Assert.Throws<ArgumentException>(
            description.Validate);
    }

    [Fact]
    public void Validate_AllowsDepthOnlyTextureAttachment()
    {
        var description = new RenderTargetDescription(512, 512)
        {
            HasColorAttachment = false,
            HasDepthAttachment = true,
            DepthAttachmentMode =
                RenderTargetDepthAttachmentMode.Texture
        };

        description.Validate();

        Assert.False(description.HasColorAttachment);
        Assert.True(description.HasDepthAttachment);
    }

    [Fact]
    public void Validate_RejectsDescriptionWithoutAttachments()
    {
        var description = new RenderTargetDescription(512, 512)
        {
            HasColorAttachment = false,
            HasDepthAttachment = false
        };

        Assert.Throws<ArgumentException>(
            description.Validate);
    }

    [Fact]
    public void Description_CanUseDepthTexture()
    {
        var description = new RenderTargetDescription(128, 128)
        {
            DepthAttachmentMode = RenderTargetDepthAttachmentMode.Texture
        };

        description.Validate();

        Assert.Equal(
            RenderTargetDepthAttachmentMode.Texture,
            description.DepthAttachmentMode);
    }

    [Fact]
    public void Validate_RejectsUnsupportedDepthAttachmentMode()
    {
        var description = new RenderTargetDescription(128, 128)
        {
            DepthAttachmentMode =
                (RenderTargetDepthAttachmentMode)999
        };

        Assert.Throws<ArgumentOutOfRangeException>(
            description.Validate);
    }

    [Fact]
    public void Validate_RejectsUnsupportedFormat()
    {
        var description = new RenderTargetDescription(
            64,
            64,
            (TextureFormat)999);

        Assert.Throws<ArgumentOutOfRangeException>(
            description.Validate);
    }
}