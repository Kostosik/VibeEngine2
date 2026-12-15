using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

namespace Engine.Graphics.WebGL.Interop;

[SupportedOSPlatform("browser")]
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



    [JSImport("observeCanvasResize", ModuleName)]
    internal static partial void ObserveCanvasResize(
    JSObject context);

    [JSImport("takePendingCanvasResize", ModuleName)]
    internal static partial string TakePendingCanvasResize(
        JSObject context);

    [JSImport("stopCanvasResizeObserver", ModuleName)]
    internal static partial void StopCanvasResizeObserver(
        JSObject context);

    [JSImport("getCanvasLogicalWidth", ModuleName)]
    internal static partial int GetCanvasLogicalWidth(JSObject context);

    [JSImport("getCanvasLogicalHeight", ModuleName)]
    internal static partial int GetCanvasLogicalHeight(JSObject context);

    [JSImport("getCanvasFramebufferWidth", ModuleName)]
    internal static partial int GetCanvasFramebufferWidth(JSObject context);

    [JSImport("getCanvasFramebufferHeight", ModuleName)]
    internal static partial int GetCanvasFramebufferHeight(JSObject context);

    [JSImport("configureTextureVertexArray", ModuleName)]
    internal static partial void ConfigureTextureVertexArray(
    JSObject context,
    JSObject vertexArray,
    JSObject buffer,
    int strideInBytes);

    [JSImport("drawTextureBatch", ModuleName)]
    internal static partial void DrawTextureBatch(
        JSObject context,
        JSObject vertexArray,
        JSObject texture,
        int vertexCount);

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

    [JSImport("applyRenderState", ModuleName)]
    internal static partial void ApplyRenderState(
    JSObject context,
    bool blendEnabled,
    int sourceColorFactor,
    int destinationColorFactor,
    int colorEquation,
    int sourceAlphaFactor,
    int destinationAlphaFactor,
    int alphaEquation,
    bool depthTestEnabled,
    bool depthWriteEnabled,
    int depthFunction,
    bool cullEnabled,
    int cullFace,
    int frontFace,
    bool polygonOffsetEnabled,
    float polygonOffsetFactor,
    float polygonOffsetUnits,
    bool scissorEnabled,
    int scissorX,
    int scissorY,
    int scissorWidth,
    int scissorHeight);

    [JSImport("clearBuffers", ModuleName)]
    internal static partial void ClearBuffers(
        JSObject context,
        bool clearColor,
        bool clearDepth,
        float red,
        float green,
        float blue,
        float alpha);

    [JSImport("createBuffer", ModuleName)]
    internal static partial JSObject CreateBuffer(
    JSObject context,
    int sizeInBytes,
    int usage);

    [JSImport("updateBuffer", ModuleName)]
    internal static partial void UpdateBuffer(
        JSObject context,
        JSObject buffer,
        int offsetInBytes,
        byte[] data);

    [JSImport("deleteBuffer", ModuleName)]
    internal static partial void DeleteBuffer(
        JSObject context,
        JSObject buffer);

    [JSImport("createProgram", ModuleName)]
    internal static partial JSObject CreateProgram(
    JSObject context,
    string vertexSource,
    string fragmentSource);

    [JSImport("deleteProgram", ModuleName)]
    internal static partial void DeleteProgram(
        JSObject context,
        JSObject program);

    [JSImport("useProgram", ModuleName)]
    internal static partial void UseProgram(
    JSObject context,
    JSObject program);

    [JSImport("stopUsingProgram", ModuleName)]
    internal static partial void StopUsingProgram(
        JSObject context);

    [JSImport("setProgramInt32", ModuleName)]
    internal static partial void SetProgramInt32(
        JSObject context,
        JSObject program,
        string name,
        int value);

    [JSImport("setProgramFloat", ModuleName)]
    internal static partial void SetProgramFloat(
        JSObject context,
        JSObject program,
        string name,
        float value);

    [JSImport("setProgramVector2", ModuleName)]
    internal static partial void SetProgramVector2(
        JSObject context,
        JSObject program,
        string name,
        float x,
        float y);

    [JSImport("setProgramVector3", ModuleName)]
    internal static partial void SetProgramVector3(
        JSObject context,
        JSObject program,
        string name,
        float x,
        float y,
        float z);

    [JSImport("setProgramMatrix4x4", ModuleName)]
    internal static partial void SetProgramMatrix4x4(
        JSObject context,
        JSObject program,
        string name,
        float m11, float m12, float m13, float m14,
        float m21, float m22, float m23, float m24,
        float m31, float m32, float m33, float m34,
        float m41, float m42, float m43, float m44);

    [JSImport("getMaxTextureImageUnits", ModuleName)]
    internal static partial int GetMaxTextureImageUnits(
    JSObject context);

    [JSImport("createSampler", ModuleName)]
    internal static partial JSObject CreateSampler(
        JSObject context,
        int minFilter,
        int magFilter,
        int wrapS,
        int wrapT,
        float anisotropy);

    [JSImport("deleteSampler", ModuleName)]
    internal static partial void DeleteSampler(
        JSObject context,
        JSObject sampler);

    [JSImport("bindTextureUnit", ModuleName)]
    internal static partial void BindTextureUnit(
        JSObject context,
        int unit,
        JSObject texture);

    [JSImport("unbindTextureUnit", ModuleName)]
    internal static partial void UnbindTextureUnit(
        JSObject context,
        int unit);

    [JSImport("bindSampler", ModuleName)]
    internal static partial void BindSampler(
        JSObject context,
        int unit,
        JSObject sampler);

    [JSImport("unbindSampler", ModuleName)]
    internal static partial void UnbindSampler(
        JSObject context,
        int unit);

    [JSImport("createVertexArray", ModuleName)]
    internal static partial JSObject CreateVertexArray(
    JSObject context);

    [JSImport("deleteVertexArray", ModuleName)]
    internal static partial void DeleteVertexArray(
        JSObject context,
        JSObject vertexArray);

    [JSImport("drawFullscreen", ModuleName)]
    internal static partial void DrawFullscreen(
        JSObject context,
        JSObject vertexArray);

    [JSImport("trySetProgramVector2", ModuleName)]
    internal static partial bool TrySetProgramVector2(
        JSObject context,
        JSObject program,
        string name,
        float x,
        float y);
}