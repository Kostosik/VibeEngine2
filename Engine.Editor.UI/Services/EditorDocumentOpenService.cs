using Engine.Editor;
using Engine.Editor.Documents;
using Engine.Editor.Documents.Persistence;
using Engine.Editor.UI.Authoring;
using Engine.Serialization.SaveLoad.Prefabs;

namespace Engine.Editor.UI.Services;

internal sealed class EditorDocumentOpenService :
    IEditorDocumentOpenService
{
    private readonly EditorContext _editor;
    private readonly IEditorDocumentFileService? _documentFiles;

    private readonly PrefabAssetSaveLoadService? _prefabSaveLoad;

    public EditorDocumentOpenService(
        EditorContext editor,
        IEditorDocumentFileService? documentFiles,
        PrefabAssetSaveLoadService? prefabSaveLoad = null)
    {
        ArgumentNullException.ThrowIfNull(editor);

        _editor = editor;
        _documentFiles = documentFiles;
        _prefabSaveLoad = prefabSaveLoad;
    }

    public static bool IsSupportedPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        if (path.EndsWith(
                ".tileset.json",
                StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith(
                ".sprite-animation.json",
                StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith(
                ".animation.json",
                StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith(
                ".particle.json",
                StringComparison.OrdinalIgnoreCase) ||
                path.EndsWith(
    ".tilemap.json",
    StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith(
                ".script.json",
                StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".world" => true,
            ".ui" => true,
            ".prefab" => true,
            _ => false
        };
    }

    public IEditorDocument Open(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var normalizedPath = Path.GetFullPath(path);

        var pathComparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        var existingDocument =
            _editor.Session.AllDocuments.FirstOrDefault(
                document =>
                    document.FilePath is string documentPath &&
                    string.Equals(
                        Path.GetFullPath(documentPath),
                        normalizedPath,
                        pathComparison));

        if (existingDocument is not null)
        {
            _editor.Session.Activate(existingDocument);
            return existingDocument;
        }

        IEditorDocument document;

        if (normalizedPath.EndsWith(
                ".tilemap.json",
                StringComparison.OrdinalIgnoreCase))
        {
            document = TilemapDocument.Open(normalizedPath);
        }
        else if (normalizedPath.EndsWith(
                      ".tileset.json",
                      StringComparison.OrdinalIgnoreCase))
        {
            document = TileSetDocument.Open(normalizedPath);
        }
        else if (normalizedPath.EndsWith(
                     ".sprite-animation.json",
                     StringComparison.OrdinalIgnoreCase))
        {
            document = SpriteAnimationDocument.Open(normalizedPath);
        }
        else if (normalizedPath.EndsWith(
                     ".animation.json",
                     StringComparison.OrdinalIgnoreCase))
        {
            document = AnimationClipDocument.Open(normalizedPath);
        }
        else if (normalizedPath.EndsWith(
                     ".particle.json",
                     StringComparison.OrdinalIgnoreCase))
        {
            document = ParticleEffectDocument.Open(normalizedPath);
        }
        else if (normalizedPath.EndsWith(
                     ".script.json",
                     StringComparison.OrdinalIgnoreCase))
        {
            document = ScriptDefinitionDocument.Open(normalizedPath);
        }
        else
        {
            switch (Path.GetExtension(normalizedPath).ToLowerInvariant())
            {
                case ".world":
                    {
                        var files = _documentFiles
                            ?? throw new InvalidOperationException(
                                "Document file service is not configured.");

                        return _editor.OpenDocument(
                            files,
                            normalizedPath);
                    }

                case ".prefab":
                    {
                        var saveLoad = _prefabSaveLoad
                            ?? throw new InvalidOperationException(
                                "Prefab serialization is not configured.");

                        document = PrefabDocument.Open(
                            normalizedPath,
                            saveLoad);

                        break;
                    }

                case ".ui":
                    {
                        var uiDocument =
                            EditorUiAssetFile.Load(normalizedPath);

                        uiDocument.SetFilePath(normalizedPath);
                        document = uiDocument;
                        break;
                    }

                default:
                    throw new NotSupportedException(
                        $"Unsupported document type: " +
                        $"'{Path.GetExtension(normalizedPath)}'.");
            }
        }

        _editor.Session.Open(document);

        return document;
    }
}