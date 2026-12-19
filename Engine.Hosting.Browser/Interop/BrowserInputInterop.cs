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

    [JSImport("createPointer", ModuleName)]
    internal static partial JSObject CreatePointer(
    string canvasElementId);

    [JSImport("updatePointer", ModuleName)]
    internal static partial void UpdatePointer(
        JSObject pointer);

    [JSImport("getPointerPositionX", ModuleName)]
    internal static partial float GetPointerPositionX(
        JSObject pointer);

    [JSImport("getPointerPositionY", ModuleName)]
    internal static partial float GetPointerPositionY(
        JSObject pointer);

    [JSImport("getPointerRelativeDeltaX", ModuleName)]
    internal static partial float GetPointerRelativeDeltaX(
        JSObject pointer);

    [JSImport("getPointerRelativeDeltaY", ModuleName)]
    internal static partial float GetPointerRelativeDeltaY(
        JSObject pointer);

    [JSImport("getPointerScrollDelta", ModuleName)]
    internal static partial float GetPointerScrollDelta(
        JSObject pointer);

    [JSImport("isPointerButtonDown", ModuleName)]
    internal static partial bool IsPointerButtonDown(
        JSObject pointer,
        int button);

    [JSImport("disposePointer", ModuleName)]
    internal static partial void DisposePointer(
        JSObject pointer);

    [JSImport("createKeyboard", ModuleName)]
    internal static partial JSObject CreateKeyboard(
        string canvasElementId);

    [JSImport("isKeyDown", ModuleName)]
    internal static partial bool IsKeyDown(
        JSObject keyboard,
        string keyName);

    [JSImport("takeCharacters", ModuleName)]
    internal static partial string TakeCharacters(
        JSObject keyboard);

    [JSImport("takeTextKeyState", ModuleName)]
    internal static partial int TakeTextKeyState(
        JSObject keyboard);

    [JSImport("disposeKeyboard", ModuleName)]
    internal static partial void DisposeKeyboard(
        JSObject keyboard);
}