namespace Engine.Editor.Documents;

public interface IEditorUndoRedoDocument
{
    bool CanUndo { get; }
    bool CanRedo { get; }

    void Undo();
    void Redo();
}