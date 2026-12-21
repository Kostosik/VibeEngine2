using Engine.Core.Assets;
using Engine.Editor.Commands;
using Engine.Graphics.Tilemaps;
using Engine.Serialization.Content;

namespace Engine.Editor.Documents;

public sealed class TileSetDocument :
    IEditorUndoRedoDocument, ISelfSavingEditorDocument
{
    public const string TypeId = "vibeengine.tile-set";

    private TileSetDocument(
        string filePath,
        TileSetDefinition definition)
    {
        FilePath = filePath;
        Definition = definition;

        CommandHistory = new EditorCommandHistory();
        CommandHistory.Changed += OnCommandHistoryChanged;
    }

    public string DocumentTypeId => TypeId;

    public string FilePath { get; }

    public string DisplayName =>
        Path.GetFileName(FilePath);

    public TileSetDefinition Definition { get; private set; }

    public EditorCommandHistory CommandHistory { get; }

    public bool CanUndo => CommandHistory.CanUndo;
    public bool CanRedo => CommandHistory.CanRedo;

    public bool IsDirty => CommandHistory.IsDirty;

    public event Action? Changed;

    public static TileSetDocument Open(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var fullPath = Path.GetFullPath(path);

        if (!fullPath.EndsWith(
                ".tileset.json",
                StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                "The file must have a .tileset.json extension.",
                nameof(path));
        }

        var definition =
            JsonTileSetDefinitionSerializer.Deserialize(
                GetAssetPath(fullPath),
                File.ReadAllBytes(fullPath));

        return new TileSetDocument(
            fullPath,
            definition);
    }

    public void UpdateDefinition(
        TileSetDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);

        var contents =
            JsonTileSetDefinitionSerializer.Serialize(definition);

        // Проверяем, что изменённое определение можно прочитать
        // тем же сериализатором, который используется при загрузке.
        _ = JsonTileSetDefinitionSerializer.Deserialize(
            GetAssetPath(FilePath),
            contents);

        if (contents.AsSpan().SequenceEqual(
                JsonTileSetDefinitionSerializer
                    .Serialize(Definition)))
        {
            return;
        }

        CommandHistory.Execute(
            new ReplaceDocumentStateCommand<TileSetDefinition>(
                Definition,
                definition,
                CloneDefinition,
                ApplyDefinition));
    }

    private TileSetDefinition CloneDefinition(
    TileSetDefinition definition)
    {
        var contents =
            JsonTileSetDefinitionSerializer.Serialize(definition);

        return JsonTileSetDefinitionSerializer.Deserialize(
            GetAssetPath(FilePath),
            contents);
    }

    private void ApplyDefinition(
        TileSetDefinition definition)
    {
        Definition = definition;
    }

    private void OnCommandHistoryChanged()
    {
        Changed?.Invoke();
    }

    public void Undo()
    {
        CommandHistory.Undo();
    }

    public void Redo()
    {
        CommandHistory.Redo();
    }

    public void Save()
    {
        var contents =
            JsonTileSetDefinitionSerializer.Serialize(Definition);

        _ = JsonTileSetDefinitionSerializer.Deserialize(
            GetAssetPath(FilePath),
            contents);

        var directory = Path.GetDirectoryName(FilePath)
            ?? throw new InvalidOperationException(
                "Could not determine the TileSet directory.");

        var temporaryPath = Path.Combine(
            directory,
            $".{Path.GetFileName(FilePath)}.{Guid.NewGuid():N}.tmp");

        try
        {
            File.WriteAllBytes(temporaryPath, contents);

            File.Move(
                temporaryPath,
                FilePath,
                overwrite: true);
        }
        finally
        {
            // Убираем временный файл при ошибке сохранения.
            try
            {
                if (File.Exists(temporaryPath))
                {
                    File.Delete(temporaryPath);
                }
            }
            catch
            {
                // Не маскируем исходную ошибку сохранения.
            }
        }

        CommandHistory.MarkSaved();
    }

    public void MarkSaved()
    {
        CommandHistory.MarkSaved();
    }

    private static AssetPath GetAssetPath(string fullPath) =>
        new(Path.GetFileName(fullPath));
}