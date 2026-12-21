using Engine.Editor.Documents;
using Engine.Editor.Documents.Persistence;
using Engine.Editor.UI.Authoring;
using Engine.Editor.UI.Dialogs;

namespace Engine.Editor.UI.Services;

internal sealed class EditorDocumentSaveService
{
    private readonly IEditorDocumentFileService? _documentFiles;
    private readonly IEditorFileDialogService _fileDialogs;

    public EditorDocumentSaveService(
        IEditorDocumentFileService? documentFiles,
        IEditorFileDialogService fileDialogs)
    {
        ArgumentNullException.ThrowIfNull(fileDialogs);

        _documentFiles = documentFiles;
        _fileDialogs = fileDialogs;
    }

    public bool CanSave(IEditorDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        return document is
            ISelfSavingEditorDocument or
            EditorUiDocument or
            EditorDocument;
    }

    public bool CanSaveAs(IEditorDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        return document is EditorUiDocument or EditorDocument;
    }

    public bool TrySave(IEditorDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        switch (document)
        {
            case ISelfSavingEditorDocument selfSavingDocument:
                selfSavingDocument.Save();
                return true;

            case EditorUiDocument uiDocument:
                return TrySaveUiDocument(uiDocument);

            case EditorDocument worldDocument:
                return TrySaveWorldDocument(worldDocument);

            default:
                throw new NotSupportedException(
                    $"Saving document type '{document.DocumentTypeId}' " +
                    "is not supported.");
        }
    }

    public bool TrySaveAs(IEditorDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        var initialDirectory = document.FilePath is string filePath
            ? Path.GetDirectoryName(Path.GetFullPath(filePath))
            : null;

        switch (document)
        {
            case EditorUiDocument uiDocument:
                {
                    var path = _fileDialogs.ShowSaveUiFile(initialDirectory);

                    return path is not null &&
                           TrySaveUiDocument(uiDocument, path);
                }

            case EditorDocument worldDocument:
                {
                    var files = _documentFiles
                        ?? throw new InvalidOperationException(
                            "Document file service is not configured.");

                    var path = _fileDialogs.ShowSaveFile(initialDirectory);

                    if (path is null)
                        return false;

                    files.SaveAs(worldDocument, path);
                    return true;
                }

            default:
                throw new NotSupportedException(
                    $"Save As is not supported for '{document.DocumentTypeId}'.");
        }
    }

    private bool TrySaveUiDocument(
        EditorUiDocument document,
        string? destinationPath = null)
    {
        ArgumentNullException.ThrowIfNull(document);

        var path = destinationPath ?? document.FilePath;

        if (path is null)
        {
            path = _fileDialogs.ShowSaveUiFile();

            if (path is null)
            {
                return false;
            }
        }

        var normalizedPath = Path.GetFullPath(path);

        EditorUiAssetFile.Save(
            document,
            normalizedPath);

        document.SetFilePath(normalizedPath);
        document.MarkSaved();

        return true;
    }

    private bool TrySaveWorldDocument(
        EditorDocument document)
    {
        var files = _documentFiles
            ?? throw new InvalidOperationException(
                "Document file service is not configured.");

        if (document.FilePath is null)
        {
            var path = _fileDialogs.ShowSaveFile();

            if (path is null)
            {
                return false;
            }

            files.SaveAs(document, path);
        }
        else
        {
            files.Save(document);
        }

        return true;
    }
}