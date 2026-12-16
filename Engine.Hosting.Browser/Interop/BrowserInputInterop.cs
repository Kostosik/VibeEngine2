using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

namespace Engine.Hosting.Browser.Interop;

[SupportedOSPlatform("browser")]
internal static partial class BrowserInputInterop
{
    private const string ModuleName =
        "Engine.Hosting.Browser";

    internal static async Task LoadModuleAsync(
        string moduleUrl,
        CancellationToken cancellationToken)
    {
        await JSHost.ImportAsync(
            ModuleName,
            moduleUrl,
            cancellationToken);
    }

    [JSImport("createKeyboard", ModuleName)]
    internal static partial JSObject CreateKeyboard(
        string canvasElementId);

    [JSImport("isKeyDown", ModuleName)]
    internal static partial bool IsKeyDown(
        JSObject keyboard,
        string keyName);

    [JSImport("disposeKeyboard", ModuleName)]
    internal static partial void DisposeKeyboard(
        JSObject keyboard);
}