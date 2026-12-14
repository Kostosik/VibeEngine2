using Engine.Editor;
using Engine.Editor.Documents;
using Engine.Editor.Documents.Persistence;
using Engine.Editor.Persistence;
using Engine.Worlds;
using Engine.Worlds.Spatial;

namespace Engine.Tests.Editor;

public sealed class EditorSessionPersistenceTests
{
    [Fact]
    public void LoadSession_RestoresMixedDocumentsAndActiveDocument()
    {
        var editor = new EditorContext();

        var staleDocument = new TestSessionDocument(
            Path.GetFullPath("stale.ui"));

        editor.Session.Open(staleDocument);

        var worldPath = Path.GetFullPath("scene.world");
        var uiPath = Path.GetFullPath("screen.ui");

        var state = new EditorSessionState(
            new[] { worldPath, uiPath },
            uiPath);

        var persistence = new TestSessionPersistence(state);
        var files = new TestDocumentOpenService(editor);

        editor.LoadSession(
            persistence,
            files,
            "session.json");

        Assert.Equal(2, editor.Session.AllDocuments.Count);

        Assert.DoesNotContain(
            staleDocument,
            editor.Session.AllDocuments);

        Assert.Equal(
            new[] { worldPath, uiPath },
            editor.Session.AllDocuments.Select(
                document => document.FilePath));

        Assert.IsType<EditorDocument>(
            editor.Session.AllDocuments[0]);

        Assert.IsType<TestSessionDocument>(
            editor.Session.AllDocuments[1]);

        Assert.Equal(
            uiPath,
            editor.Session.ActiveEditorDocument?.FilePath);
    }

    [Fact]
    public void CaptureSessionState_IncludesNonWorldDocuments()
    {
        var editor = new EditorContext();

        var worldPath = Path.GetFullPath("scene.world");
        var uiPath = Path.GetFullPath("screen.ui");

        editor.OpenDocument(
            CreateWorld(),
            worldPath);

        var uiDocument = new TestSessionDocument(uiPath);

        editor.Session.Open(uiDocument);
        editor.Session.Activate(uiDocument);

        var state = editor.CaptureSessionState();

        Assert.Equal(
            new[] { worldPath, uiPath },
            state.DocumentPaths);

        Assert.Equal(
            uiPath,
            state.ActiveDocumentPath);

        editor.Session.DiscardAll();
    }

    [Fact]
    public void LoadSession_RestoresDocumentsAndActiveDocument()
    {
        var editor = new EditorContext();

        var staleDocument = editor.OpenDocument(
            CreateWorld(),
            Path.GetFullPath("stale.world"));

        var firstPath = Path.GetFullPath("first.world");
        var secondPath = Path.GetFullPath("second.world");

        var state = new EditorSessionState(
            new[] { firstPath, secondPath },
            firstPath);

        var sessionPersistence =
            new TestSessionPersistence(state);

        IEditorDocumentOpenService files =
            new TestDocumentOpenService(editor);

        editor.LoadSession(
            sessionPersistence,
            files,
            "session.json");

        Assert.Equal(
            2,
            editor.Session.Documents.Count);

        Assert.DoesNotContain(
            staleDocument,
            editor.Session.Documents);

        Assert.Equal(
            new[] { firstPath, secondPath },
            editor.Session.Documents.Select(
                document => document.FilePath));

        Assert.Equal(
            firstPath,
            editor.ActiveDocument?.FilePath);
    }

    [Fact]
    public void LoadSession_WhenRestoreFails_PreservesPreviouslyOpenDocuments()
    {
        var editor = new EditorContext();

        var existingDocument = editor.OpenDocument(
            CreateWorld(),
            Path.GetFullPath("existing.world"));

        var state = new EditorSessionState(
            new[]
            {
            Path.GetFullPath("first.world"),
            Path.GetFullPath("second.world")
            },
            Path.GetFullPath("first.world"));

        var persistence = new TestSessionPersistence(state);
        var files = new FailingDocumentFileService(editor);

        Assert.Throws<IOException>(
            () => editor.LoadSession(
                persistence,
                files,
                "session.json"));

        Assert.Single(editor.Session.Documents);

        Assert.Same(
            existingDocument,
            editor.Session.Documents[0]);

        Assert.Same(
            existingDocument,
            editor.ActiveDocument);
    }

    [Fact]
    public void LoadSession_WhenDocumentRestoreFails_ClearsPartiallyRestoredSession()
    {
        var editor = new EditorContext();

        var firstPath = Path.GetFullPath("first.world");
        var secondPath = Path.GetFullPath("second.world");

        var state = new EditorSessionState(
            new[] { firstPath, secondPath },
            firstPath);

        var persistence = new TestSessionPersistence(state);
        var files = new FailingDocumentFileService(editor);

        Assert.Throws<IOException>(
            () => editor.LoadSession(
                persistence,
                files,
                "session.json"));

        Assert.Empty(editor.Session.Documents);
        Assert.Empty(editor.Session.AllDocuments);
        Assert.Null(editor.ActiveDocument);
        Assert.Null(editor.Session.ActiveEditorDocument);
    }

    [Fact]
    public void CaptureSessionState_StoresOpenFilePathsAndActiveDocument()
    {
        var editor =
            new EditorContext();

        var first =
            editor.OpenDocument(
                CreateWorld(),
                Path.GetFullPath(
                    "first.world"));

        var second =
            editor.OpenDocument(
                CreateWorld(),
                Path.GetFullPath(
                    "second.world"));

        editor.Session.Activate(
            first);

        var state =
            editor.CaptureSessionState();

        Assert.Equal(
            new[]
            {
                Path.GetFullPath("first.world"),
                Path.GetFullPath("second.world")
            },
            state.DocumentPaths);

        Assert.Equal(
            Path.GetFullPath("first.world"),
            state.ActiveDocumentPath);

        editor.Session.DiscardAll();
    }

    [Fact]
    public void JsonPersistence_RoundTripsSessionState()
    {
        var path =
            Path.Combine(
                Path.GetTempPath(),
                $"{Guid.NewGuid():N}.json");

        try
        {
            var state =
                new EditorSessionState(
                    new[]
                    {
                        Path.GetFullPath("first.world"),
                        Path.GetFullPath("second.world")
                    },
                    Path.GetFullPath("second.world"));

            var persistence =
                new JsonEditorSessionPersistence();

            persistence.Save(
                path,
                state);

            var loaded =
                persistence.Load(
                    path);

            Assert.Equal(
                state.DocumentPaths,
                loaded.DocumentPaths);

            Assert.Equal(
                state.ActiveDocumentPath,
                loaded.ActiveDocumentPath);
        }
        finally
        {
            File.Delete(
                path);
        }
    }

    [Fact]
    public void CaptureSessionState_IgnoresUntitledDocument()
    {
        var editor =
            new EditorContext();

        var world =
            CreateWorld();

        editor.OpenDocument(
            world);

        var state =
            editor.CaptureSessionState();

        Assert.Empty(
            state.DocumentPaths);

        Assert.Null(
            state.ActiveDocumentPath);

        editor.Session.DiscardAll();
    }

    private static World CreateWorld()
    {
        return new World(
            new ChunkSize(16, 16),
            new Engine.ECS.World());
    }

    private sealed class TestSessionPersistence
    : IEditorSessionPersistence
    {
        private readonly EditorSessionState _state;

        public TestSessionPersistence(EditorSessionState state)
        {
            _state = state;
        }

        public void Save(string path, EditorSessionState state)
        {
        }

        public EditorSessionState Load(string path)
        {
            return _state;
        }
    }

    private sealed class TestDocumentOpenService :
    IEditorDocumentOpenService
    {
        private readonly EditorContext _editor;

        public TestDocumentOpenService(EditorContext editor)
        {
            _editor = editor;
        }

        public IEditorDocument Open(string path)
        {
            return _editor.OpenDocument(
                CreateWorld(),
                path);
        }
    }

    private sealed class FailingDocumentFileService
        : IEditorDocumentOpenService
    {
        private readonly EditorContext _editor;
        private int _openCount;

        public FailingDocumentFileService(EditorContext editor)
        {
            _editor = editor;
        }

        public IEditorDocument Open(string path)
        {
            _openCount++;

            if (_openCount == 2)
            {
                throw new IOException(
                    "Simulated document restore failure.");
            }

            var world = new World(
                new ChunkSize(16, 16),
                new Engine.ECS.World());

            return _editor.OpenDocument(world, path);
        }

        public void Save(EditorDocument document)
        {
            throw new NotSupportedException();
        }

        public void SaveAs(EditorDocument document, string path)
        {
            throw new NotSupportedException();
        }
    }

    private sealed class TestSessionDocument : IEditorDocument
    {
        public TestSessionDocument(string path)
        {
            FilePath = path;
        }

        public string DocumentTypeId => "test.ui";

        public string DisplayName => Path.GetFileName(FilePath!);

        public string? FilePath { get; }

        public bool IsDirty => false;

        public void MarkSaved()
        {
        }
    }

    private sealed class TestDocumentPersistence :
    IEditorDocumentPersistence
    {
        public void Save(
            string path,
            EditorDocument document)
        {
        }

        public World Load(string path)
        {
            return CreateWorld();
        }
    }
}