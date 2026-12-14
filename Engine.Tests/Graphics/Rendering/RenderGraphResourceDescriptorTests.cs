using Engine.Graphics.Rendering.RenderGraph;
using Engine.Graphics.Resources;

namespace Engine.Tests.Graphics.Rendering;

public sealed class RenderGraphResourceDescriptorTests
{
    [Fact]
    public void DepthAttachmentMode_RoundTripsThroughRenderTargetDescription()
    {
        var description = new RenderTargetDescription(128, 128)
        {
            DepthAttachmentMode =
                RenderTargetDepthAttachmentMode.Texture
        };

        var graphDescriptor =
            RenderGraphResourceDescriptor.From(description);

        var restored =
            graphDescriptor.ToRenderTargetDescription();

        Assert.Equal(
            RenderTargetDepthAttachmentMode.Texture,
            graphDescriptor.DepthAttachmentMode);

        Assert.Equal(
            RenderTargetDepthAttachmentMode.Texture,
            restored.DepthAttachmentMode);
    }

    [Fact]
    public void HasColorAttachment_RoundTripsThroughRenderTargetDescription()
    {
        var description = new RenderTargetDescription(512, 512)
        {
            HasColorAttachment = false,
            HasDepthAttachment = true,
            DepthAttachmentMode =
                RenderTargetDepthAttachmentMode.Texture
        };

        var graphDescriptor =
            RenderGraphResourceDescriptor.From(description);

        var restored =
            graphDescriptor.ToRenderTargetDescription();

        Assert.False(graphDescriptor.HasColorAttachment);
        Assert.False(restored.HasColorAttachment);
        Assert.True(restored.HasDepthAttachment);
    }
}