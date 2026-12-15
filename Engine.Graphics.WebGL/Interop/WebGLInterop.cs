using System.Runtime.InteropServices.JavaScript;

namespace Engine.Graphics.WebGL.Interop;

internal static partial class WebGLInterop
{
    private const string ModuleName = "Engine.Graphics.WebGL";

    [JSImport("webgl.createContext", ModuleName)]
    internal static partial JSObject CreateContext(
        string canvasElementId);
}