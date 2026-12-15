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
        uint mask);

    [JSImport("flush", ModuleName)]
    internal static partial void Flush(
        JSObject context);
}