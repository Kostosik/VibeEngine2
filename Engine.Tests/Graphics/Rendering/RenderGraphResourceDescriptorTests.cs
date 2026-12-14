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
}