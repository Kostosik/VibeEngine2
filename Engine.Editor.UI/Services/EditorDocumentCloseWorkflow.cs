using Engine.Editor.Documents;
using Engine.Editor.UI.Dialogs;
using Engine.Editor.UI.Shell;

namespace Engine.Editor.UI.Services;

internal sealed class EditorDocumentCloseWorkflow : IDisposable
{
    private readonly EditorDocumentCloseDialog _dialog;
    private readonly EditorDocumentSaveService _saveService;
    private readonly EditorErrorDialog _errorDialog;
    private readonly Action _markUiDirty;

    private readonly HashSet<IEditorDocument> _documents = new();
    private readonly HashSet<IEditorDocument> _approvedDiscards = new();

    private Action<IReadOnlyCollection<IEditorDocument>>? _operation;
    private IEditorDocument? _currentDocument;
    private bool _closingAfterDecision;

    public bool IsActive => _operation is not null;

    public EditorDocumentCloseWorkflow(
        EditorDocumentCloseDialog dialog,
        EditorDocumentSaveService saveService,
        EditorErrorDialog errorDialog,
        Action markUiDirty)
    {
        _dialog = dialog;
        _saveService = saveService;
        _errorDialog = errorDialog;
        _markUiDirty = markUiDirty;

        _dialog.SaveRequested += Save;
        _dialog.DiscardRequested += Discard;
        _dialog.Closed += OnDialogClosed;
    }

    public bool RequestClose(
        IEnumerable<IEditorDocument> documents,
        Action<IReadOnlyCollection<IEditorDocument>> operation)
    {
        if (IsActive)
            return false;

        _documents.UnionWith(documents);
        _operation = operation;

        Continue();

        return true;
    }

    private void Continue()
    {
        if (_operation is null)
            return;

        foreach (var document in _documents)
        {
            if (!document.IsDirty ||
                _approvedDiscards.Contains(document))
                continue;

            _currentDocument = document;
            _dialog.ShowFor(document);
            return;
        }

        var operation = _operation;
        var approvedDiscards = _approvedDiscards.ToArray();

        Reset();

        operation(approvedDiscards);
        _markUiDirty();
    }

    private void Save()
    {
        if (_currentDocument is not { } document)
            return;

        try
        {
            if (!_saveService.TrySave(document))
                return;

            CloseAfterDecision();
            _markUiDirty();
            Continue();
        }
        catch (Exception exception)
        {
            _errorDialog.ShowError(exception.Message);
        }
    }

    private void Discard()
    {
        if (_currentDocument is not { } document)
            return;

        try
        {
            _approvedDiscards.Add(document);

            CloseAfterDecision();
            Continue();
        }
        catch (Exception exception)
        {
            _errorDialog.ShowError(exception.Message);
        }
    }

    private void CloseAfterDecision()
    {
        _closingAfterDecision = true;

        try
        {
            _dialog.Close();
        }
        finally
        {
            _closingAfterDecision = false;
        }
    }

    private void OnDialogClosed()
    {
        _currentDocument = null;

        if (!_closingAfterDecision)
            Reset();
    }

    private void Reset()
    {
        _operation = null;
        _currentDocument = null;

        _documents.Clear();
        _approvedDiscards.Clear();
    }

    public void Dispose()
    {
        _dialog.SaveRequested -= Save;
        _dialog.DiscardRequested -= Discard;
        _dialog.Closed -= OnDialogClosed;

        Reset();
        _dialog.Close();
    }
}