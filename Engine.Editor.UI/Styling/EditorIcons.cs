using Engine.Core.Assets;
using Engine.Graphics.Resources;
using Engine.Tooling.Debugging;

namespace Engine.Editor.UI.Styling;

public sealed class EditorIcons
{
    public TextureHandle NewProject { get; }
    public TextureHandle OpenProject { get; }
    public TextureHandle OpenIde { get; }

    public TextureHandle Play { get; }
    public TextureHandle HotReload { get; }
    public TextureHandle Stop { get; }
    public TextureHandle Restart { get; }

    public TextureHandle Open { get; }
    public TextureHandle Save { get; }
    public TextureHandle SaveAll { get; }
    public TextureHandle SaveAs { get; }
    public TextureHandle Close { get; }
    public TextureHandle Validate { get; }

    public EditorIcons(
        ITextureResourceManager textures,
        DebugConsole? console = null)
    {
        ArgumentNullException.ThrowIfNull(textures);

        TextureHandle Load(string name)
        {
            var path = new AssetPath(
                $"UI/EditorIcons/{name}.png");

            try
            {
                return textures.Load(path);
            }
            catch (Exception exception)
            {
                console?.WriteException(
                    exception,
                    $"Failed to load editor icon '{name}'.");

                return TextureHandle.Invalid;
            }
        }

        NewProject = Load("folder-plus");
        OpenProject = Load("folder-open");
        OpenIde = Load("code-xml");

        Play = Load("play");
        HotReload = Load("zap");
        Stop = Load("square");
        Restart = Load("rotate-cw");

        Open = Load("file-up");
        Save = Load("save");
        SaveAll = Load("save-all");
        SaveAs = Load("file-pen");
        Close = Load("x");
        Validate = Load("circle-check");
    }
}