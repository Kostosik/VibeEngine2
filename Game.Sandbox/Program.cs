using Engine.Hosting.Desktop;
using Engine.Serialization.Content;
using Engine.Serialization.UI;
using Engine.UI.Assets;
using Game.Sandbox;
using Engine.Hosting.Desktop.SilkNet;

if (args.Any(
        arg => string.Equals(
            arg,
            "--3d-preview",
            StringComparison.OrdinalIgnoreCase)))
{
    var previewControls = new Sandbox3DPreviewControls();

    SilkNetDesktopHost.Run(
        (DesktopGameHostContext context) =>
            new Sandbox3DPreviewGame(
                context,
                previewControls),

        new DesktopGameHostOptions
        {
            Title = "VibeEngine2 - 3D Preview",
            Width = 1280,
            Height = 720,
            InputActions = previewControls.ActionMap
        });

    return;
}


if (args.Any(
        arg => string.Equals(
            arg,
            "--engine-game-probe",
            StringComparison.OrdinalIgnoreCase)))
{
    SilkNetDesktopHost.Run(
        runtime => new EngineGameProbe(runtime),
        new DesktopGameHostOptions
        {
            Title = "VibeEngine EngineGame Probe",
            Width = 1280,
            Height = 720
        });

    return;

}


var sandboxActions = new SandboxInputActions();

SilkNetDesktopHost.Run(

(DesktopGameHostContext context) =>
    new SandboxGame(
        context,
        sandboxActions),

    new DesktopGameHostOptions
    {

        Title = "VibeEngine2 Sandbox",

        Width = 1280,
        Height = 720,

        InputActions = sandboxActions.ActionMap,

        ConfigureContentLoaders = loaders =>
        {
            loaders.Register(
                new BinaryContentLoader<UiAsset>(
                    new UiAssetSerializer(),
                    asset => asset.Extension.Equals(
                        ".ui",
                        StringComparison.OrdinalIgnoreCase)));
        }
    });