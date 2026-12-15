using System.Runtime.InteropServices.JavaScript;

namespace Engine.Graphics.WebGL.Interop;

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
        WebGLInterop.DeleteTexture(_context, texture);
    }

    internal float GetMaxAnisotropy()
    {
        return WebGLInterop.GetMaxAnisotropy(_context);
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
}