using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

namespace Engine.Graphics.WebGL.Interop;

[SupportedOSPlatform("browser")]
internal sealed class WebGLContextApi
{
    private readonly JSObject _context;

    internal WebGLContextApi(JSObject context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
    }

    internal void SetViewport(
        int x,
        int y,
        int width,
        int height)
    {
        WebGLInterop.Viewport(
            _context,
            x,
            y,
            width,
            height);
    }

    internal void ClearColor(
        float red,
        float green,
        float blue,
        float alpha)
    {
        WebGLInterop.ClearColor(
            _context,
            red,
            green,
            blue,
            alpha);
    }

    internal void Clear(int mask)
    {
        WebGLInterop.Clear(_context, mask);
    }

    internal void Flush()
    {
        WebGLInterop.Flush(_context);
    }

    internal float GetMaxAnisotropy()
    {
        return WebGLInterop.GetMaxAnisotropy(_context);
    }

    internal void ConfigureTextureVertexArray(
    JSObject vertexArray,
    JSObject buffer,
    int strideInBytes)
    {
        WebGLInterop.ConfigureTextureVertexArray(
            _context,
            vertexArray,
            buffer,
            strideInBytes);
    }

    internal void ObserveCanvasResize()
    {
        WebGLInterop.ObserveCanvasResize(_context);
    }

    internal string TakePendingCanvasResize()
    {
        return WebGLInterop.TakePendingCanvasResize(_context);
    }

    internal int GetCanvasLogicalWidth() =>
    WebGLInterop.GetCanvasLogicalWidth(_context);

    internal int GetCanvasLogicalHeight() =>
        WebGLInterop.GetCanvasLogicalHeight(_context);

    internal int GetCanvasFramebufferWidth() =>
        WebGLInterop.GetCanvasFramebufferWidth(_context);

    internal int GetCanvasFramebufferHeight() =>
        WebGLInterop.GetCanvasFramebufferHeight(_context);

    internal void DrawTextureBatch(
        JSObject vertexArray,
        JSObject texture,
        int vertexCount)
    {
        WebGLInterop.DrawTextureBatch(
            _context,
            vertexArray,
            texture,
            vertexCount);
    }

    internal JSObject CreateTexture(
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
        bool generateMipmaps)
    {
        return WebGLInterop.CreateTexture(
            _context,
            width,
            height,
            internalFormat,
            pixelFormat,
            pixelType,
            minFilter,
            magFilter,
            wrapS,
            wrapT,
            anisotropy,
            pixels,
            hasPixelData,
            generateMipmaps);
    }

    internal void DeleteTexture(JSObject texture)
    {
        WebGLInterop.DeleteTexture(
            _context,
            texture);
    }

    internal JSObject CreateRenderTarget(
        JSObject? colorTexture,
        JSObject? depthTexture,
        int width,
        int height,
        bool hasColorAttachment,
        bool hasDepthAttachment,
        int depthAttachmentMode)
    {
        return WebGLInterop.CreateRenderTarget(
            _context,

            colorTexture ?? _context,
            depthTexture ?? _context,

            width,
            height,
            hasColorAttachment,
            hasDepthAttachment,
            depthAttachmentMode);
    }

    internal void DeleteRenderTarget(JSObject target)
    {
        WebGLInterop.DeleteRenderTarget(
            _context,
            target);
    }

    internal void BindRenderTarget(JSObject? target)
    {
        WebGLInterop.BindRenderTarget(
            _context,
            target ?? _context,
            target is not null);
    }

    internal void ApplyRenderState(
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
    int scissorHeight)
    {
        WebGLInterop.ApplyRenderState(
            _context,
            blendEnabled,
            sourceColorFactor,
            destinationColorFactor,
            colorEquation,
            sourceAlphaFactor,
            destinationAlphaFactor,
            alphaEquation,
            depthTestEnabled,
            depthWriteEnabled,
            depthFunction,
            cullEnabled,
            cullFace,
            frontFace,
            polygonOffsetEnabled,
            polygonOffsetFactor,
            polygonOffsetUnits,
            scissorEnabled,
            scissorX,
            scissorY,
            scissorWidth,
            scissorHeight);
    }

    internal void ClearBuffers(
        bool clearColor,
        bool clearDepth,
        float red,
        float green,
        float blue,
        float alpha)
    {
        WebGLInterop.ClearBuffers(
            _context,
            clearColor,
            clearDepth,
            red,
            green,
            blue,
            alpha);
    }

    internal JSObject CreateBuffer(
    int sizeInBytes,
    int usage)
    {
        return WebGLInterop.CreateBuffer(
            _context,
            sizeInBytes,
            usage);
    }

    internal void UpdateBuffer(
        JSObject buffer,
        int offsetInBytes,
        byte[] data)
    {
        WebGLInterop.UpdateBuffer(
            _context,
            buffer,
            offsetInBytes,
            data);
    }

    internal void DeleteBuffer(JSObject buffer)
    {
        WebGLInterop.DeleteBuffer(
            _context,
            buffer);
    }

    internal JSObject CreateProgram(
    string vertexSource,
    string fragmentSource)
    {
        return WebGLInterop.CreateProgram(
            _context,
            vertexSource,
            fragmentSource);
    }

    internal void DeleteProgram(JSObject program)
    {
        WebGLInterop.DeleteProgram(
            _context,
            program);
    }

    internal void UseProgram(JSObject program)
    {
        WebGLInterop.UseProgram(
            _context,
            program);
    }

    internal void StopUsingProgram()
    {
        WebGLInterop.StopUsingProgram(_context);
    }

    internal void SetProgramInt32(
        JSObject program,
        string name,
        int value)
    {
        WebGLInterop.SetProgramInt32(
            _context,
            program,
            name,
            value);
    }

    internal void SetProgramFloat(
        JSObject program,
        string name,
        float value)
    {
        WebGLInterop.SetProgramFloat(
            _context,
            program,
            name,
            value);
    }

    internal void SetProgramVector2(
        JSObject program,
        string name,
        float x,
        float y)
    {
        WebGLInterop.SetProgramVector2(
            _context,
            program,
            name,
            x,
            y);
    }

    internal void SetProgramVector3(
        JSObject program,
        string name,
        float x,
        float y,
        float z)
    {
        WebGLInterop.SetProgramVector3(
            _context,
            program,
            name,
            x,
            y,
            z);
    }

    internal void SetProgramMatrix4x4(
        JSObject program,
        string name,
        float m11, float m12, float m13, float m14,
        float m21, float m22, float m23, float m24,
        float m31, float m32, float m33, float m34,
        float m41, float m42, float m43, float m44)
    {
        WebGLInterop.SetProgramMatrix4x4(
            _context,
            program,
            name,
            m11, m12, m13, m14,
            m21, m22, m23, m24,
            m31, m32, m33, m34,
            m41, m42, m43, m44);
    }

    internal int GetMaxTextureImageUnits()
    {
        return WebGLInterop.GetMaxTextureImageUnits(_context);
    }

    internal JSObject CreateSampler(
        int minFilter,
        int magFilter,
        int wrapS,
        int wrapT,
        float anisotropy)
    {
        return WebGLInterop.CreateSampler(
            _context,
            minFilter,
            magFilter,
            wrapS,
            wrapT,
            anisotropy);
    }

    internal void DeleteSampler(JSObject sampler)
    {
        WebGLInterop.DeleteSampler(_context, sampler);
    }

    internal void BindTextureUnit(
        int unit,
        JSObject texture)
    {
        WebGLInterop.BindTextureUnit(
            _context,
            unit,
            texture);
    }

    internal void UnbindTextureUnit(int unit)
    {
        WebGLInterop.UnbindTextureUnit(_context, unit);
    }

    internal void BindSampler(
        int unit,
        JSObject sampler)
    {
        WebGLInterop.BindSampler(
            _context,
            unit,
            sampler);
    }

    internal void UnbindSampler(int unit)
    {
        WebGLInterop.UnbindSampler(_context, unit);
    }

    internal JSObject CreateVertexArray()
    {
        return WebGLInterop.CreateVertexArray(_context);
    }

    internal void DeleteVertexArray(JSObject vertexArray)
    {
        WebGLInterop.DeleteVertexArray(
            _context,
            vertexArray);
    }

    internal void DrawFullscreen(JSObject vertexArray)
    {
        WebGLInterop.DrawFullscreen(
            _context,
            vertexArray);
    }

    internal bool TrySetProgramVector2(
        JSObject program,
        string name,
        float x,
        float y)
    {
        return WebGLInterop.TrySetProgramVector2(
            _context,
            program,
            name,
            x,
            y);
    }
}