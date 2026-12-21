namespace Engine.Editor.Documents;

public interface ISelfSavingEditorDocument : IEditorDocument
{
    void Save();
}