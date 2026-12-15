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

    internal void Clear(uint mask)
    {
        WebGLInterop.Clear(_context, mask);
    }

    internal void Flush()
    {
        WebGLInterop.Flush(_context);
    }
}