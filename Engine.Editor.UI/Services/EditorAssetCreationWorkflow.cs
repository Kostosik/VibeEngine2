
using Engine.ECS.Components;
using Engine.ECS.Entities;
using Engine.ECS.Prefabs;
using Engine.Editor;
using Engine.Editor.Assets;
using Engine.Editor.Documents;
using Engine.Editor.Documents.Persistence;
using Engine.Editor.UI.Authoring;
using Engine.Worlds.Spatial;

namespace Engine.Editor.UI.Services;

internal readonly record struct EditorAssetCreationResult(
    string Path,
    string AssetRootPath,
    bool OpenDocument);

internal sealed class EditorAssetCreationWorkflow
{
    private readonly EditorContext _editor;
    private readonly IEditorDocumentPersistence? _documentPersistence;

    public EditorAssetCreationWorkflow(
        EditorContext editor,
        IEditorDocumentPersistence? documentPersistence)
    {
        ArgumentNullException.ThrowIfNull(editor);

        _editor = editor;
        _documentPersistence = documentPersistence;
    }

    public EditorAssetCreationResult Create(
        EditorAssetCreationDefinition definition,
        string name,
        string? targetDirectory)
    {
        ArgumentNullException.ThrowIfNull(definition);

        if (_editor.ActiveGameProject is null)
        {
            throw new InvalidOperationException(
                "Open a game project before creating assets.");
        }

        var browser = _editor.AssetBrowser
            ?? throw new InvalidOperationException(
                "The Asset Browser is not initialized.");

        var service = new EditorAssetCreationService(browser);

        Action<string>? generatedFileWriter =
            definition.Id switch
            {
                "world-document" => WriteEmptyWorldAsset,

                "ui-document" => path =>
                    WriteUiDocumentAsset(name, path),

                "prefab" => path =>
                    WritePrefabAsset(name, path),

                _ => null
            };

        var path = service.Create(
            definition,
            name,
            targetDirectory,
            generatedFileWriter);

        var openDocument =
            definition.Id is
                "world-document" or
                "ui-document" or
                "animation-clip" or
                "sprite-animation" or
                "tile-set" or
                "prefab";

        return new EditorAssetCreationResult(
            path,
            browser.RootPath,
            openDocument);
    }

    public bool CanCreatePrefab(
    EditorDocument document,
    EntityId entity)
    {
        var world = document.World.EcsWorld;

        return ReferenceEquals(_editor.ActiveDocument, document) &&
               world.Exists(entity) &&
               !world.Has<TransformParent2D>(entity) &&
               _editor.ActiveGameProject is not null &&
               _editor.AssetBrowser is not null &&
               _documentPersistence is BinaryEditorDocumentPersistence;
    }

    public EditorAssetCreationResult CreatePrefab(
    EditorDocument document,
    EntityId root)
    {
        if (!CanCreatePrefab(document, root))
            throw new InvalidOperationException(
                "Cannot create Prefab from this entity.");

        var world = document.World.EcsWorld;

        var name = world.Has<EntityName>(root) &&
                   world.Get<EntityName>(root).IsValid
            ? world.Get<EntityName>(root).Value
            : $"Entity {root.Index}";

        var prefab = PrefabAssetCapture.Create(name, world, root);

        var browser = _editor.AssetBrowser!;
        var service = new EditorAssetCreationService(browser);

        var path = service.CreateGeneratedFile(
            SanitizePrefabFileName(name),
            ".prefab",
            filePath => WritePrefabAsset(prefab, filePath));

        return new EditorAssetCreationResult(
            path,
            browser.RootPath,
            false);
    }

    private void WritePrefabAsset(string name, string path)
    {
        var rootEntity = new PrefabEntityId(1);

        var prefab = new PrefabAsset(
            name,
            rootEntity,
            new[]
            {
            new PrefabEntity(
                rootEntity,
                Array.Empty<PrefabComponent>())
            });

        WritePrefabAsset(prefab, path);
    }

    private static string SanitizePrefabFileName(string name)
    {
        var invalidCharacters = new HashSet<char>(
            Path.GetInvalidFileNameChars());

        foreach (var character in "<>:\"/\\|?*")
        {
            invalidCharacters.Add(character);
        }

        var result = new string(
            name.Select(character =>
                char.IsControl(character) ||
                invalidCharacters.Contains(character)
                    ? '_'
                    : character)
                .ToArray())
            .Trim()
            .TrimEnd('.', ' ');

        return string.IsNullOrWhiteSpace(result) ||
               result is "." or ".."
            ? "Prefab"
            : result;
    }

    private void WritePrefabAsset(PrefabAsset prefab, string path)
    {
        var persistence =
            _documentPersistence as BinaryEditorDocumentPersistence
            ?? throw new InvalidOperationException(
                "Binary document persistence is required to create Prefabs.");

        var saveLoad = persistence.CreatePrefabAssetSaveLoadService();

        saveLoad.Save(path, prefab);
    }

    private void WriteEmptyWorldAsset(string path)
    {
        var persistence = _documentPersistence
            ?? throw new InvalidOperationException(
                "World document persistence is not configured.");

        using var ecsWorld = new Engine.ECS.World();

        using var world = new Engine.Worlds.World(
            new ChunkSize(32, 32),
            ecsWorld);

        using var document = new EditorDocument(world);

        persistence.Save(path, document);
    }

    private static void WriteUiDocumentAsset(
        string name,
        string path)
    {
        var document = new EditorUiDocument(name);

        EditorUiAssetFile.Save(document, path);
    }
}
