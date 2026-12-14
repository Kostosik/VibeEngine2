using Engine.Editor.Documents;

namespace Engine.Editor.Documents.Persistence;

public interface IEditorDocumentOpenService
{
    IEditorDocument Open(string path);
}