using System.Runtime.InteropServices.JavaScript;

namespace Engine.Graphics.WebGL.Interop;

internal static partial class WebGLInterop
{
    private const string ModuleName = "Engine.Graphics.WebGL";

    internal static async Task LoadModuleAsync(
        string moduleUrl,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(moduleUrl);

        await JSHost.ImportAsync(
            ModuleName,
            moduleUrl,
            cancellationToken);
    }

    [JSImport("createContext", ModuleName)]
    internal static partial JSObject CreateContext(
        string canvasElementId);

    [JSImport("viewport", ModuleName)]
    internal static partial void Viewport(
        JSObject context,
        int x,
        int y,
        int width,
        int height);

    [JSImport("clearColor", ModuleName)]
    internal static partial void ClearColor(
        JSObject context,
        float red,
        float green,
        float blue,
        float alpha);

    [JSImport("clear", ModuleName)]
    internal static partial void Clear(
        JSObject context,
        int mask);

    [JSImport("flush", ModuleName)]
    internal static partial void Flush(
        JSObject context);

    [JSImport("getMaxAnisotropy", ModuleName)]
    internal static partial float GetMaxAnisotropy(
        JSObject context);

    [JSImport("createTexture", ModuleName)]
    internal static partial JSObject CreateTexture(
        JSObject context,
        int width,
        int height,
        int internalFormat,
        int pixelFormat,
        int pixelType,
        int minFilter,
        int magFilter,
        int wrapS,
        int wrapT,
        float anisotropy,
        byte[] pixels,
        bool hasPixelData,
        bool generateMipmaps);

    [JSImport("deleteTexture", ModuleName)]
    internal static partial void DeleteTexture(
        JSObject context,
        JSObject texture);

    [JSImport("createRenderTarget", ModuleName)]
    internal static partial JSObject CreateRenderTarget(
        JSObject context,
        JSObject colorTexture,
        JSObject depthTexture,
        int width,
        int height,
        bool hasColorAttachment,
        bool hasDepthAttachment,
        int depthAttachmentMode);

    [JSImport("deleteRenderTarget", ModuleName)]
    internal static partial void DeleteRenderTarget(
        JSObject context,
        JSObject target);

    [JSImport("bindRenderTarget", ModuleName)]
    internal static partial void BindRenderTarget(
        JSObject context,
        JSObject target,
        bool hasTarget);
}