using Engine.Core.Diagnostics;
using Engine.Core.Math;
using Engine.Editor.Assets;
using Engine.Editor.Documents;
using Engine.Editor.UI.Authoring;
using Engine.Editor.UI.Dialogs;
using Engine.Editor.UI.Inspection;
using Engine.Editor.UI.Workspace;
using Engine.Graphics.Commands;
using Engine.Graphics.Resources;
using Engine.Input;
using Engine.Tooling.Debugging;
using Engine.Tooling.Validation;
using Engine.UI.Controls;
using Engine.UI.Core;
using Engine.UI.Input;
using Engine.UI.Layout;

namespace Engine.Editor.UI.Shell;

public sealed class EditorMainShell :
    UiPanel
{
    private readonly InspectorPropertyEditorRegistry? _propertyEditors;
    private AnimationClipEditorPanelView? _animationClipWorkspaceView;
    private SpriteAnimationEditorPanelView?
    _spriteAnimationWorkspaceView;
    private readonly UiButton _validateButton;
    private readonly UiButton _playButton;
    private readonly UiButton _stopButton;
    private readonly UiButton _restartButton;
    private readonly UiButton _hotReloadButton;
    private readonly UiButton _closeButton;
    private readonly UiButton _toolsButton;
    private readonly EditorAssetPickerDialog? _assetPickerDialog;
    private readonly EditorUiActionPickerDialog? _actionPickerDialog;
    private TilemapEditorPanelView? _tilemapWorkspaceView;
    private readonly UiPanel _menuBar;
    private readonly UiPanel _toolbar;
    private bool _isGameRunning;
    private readonly DebugConsole? _debugConsole;
    private readonly UiPanel _workspace;
    private readonly UiLabel _documentLabel;
    public event Action<EditorAssetEntry>? AssetActivated;
    private readonly EditorWorkspaceView _workspaceView;
    private readonly UiOverlayLayer _overlays;
    private readonly ITextureResourceManager _assetPreviewTextures;
    private readonly ITextureManager? _filePreviewTextureManager;
    private EditorUiWorkspaceView _uiWorkspaceView;
    private ScriptDefinitionEditorPanelView?
    _scriptDefinitionWorkspaceView;
    private TileSetEditorPanelView? _tileSetWorkspaceView;
    private ParticleEffectEditorPanelView? _particleEffectWorkspaceView;
    public event Action? NewProjectRequested;
    public event Action? OpenProjectRequested;
    public event Action? OpenProjectInIdeRequested;
    public event Action? PlayRequested;
    public event Action? StopRequested;
    public event Action? RestartRequested;
    public event Action? HotReloadRequested;
    private EditorUiElement? _uiElementClipboard;
    private EditorUiDocument? _uiElementClipboardSourceDocument;
    private Guid _uiElementClipboardParentId;
    private int _uiElementPasteCount;
    private PrefabDocumentView? _prefabDocumentView;
    public bool CanPasteUiElement =>
    IsUiMode && _uiElementClipboard is not null;
    public UiWidget ConsoleOutputWidget =>
    _workspaceView.Console.ConsoleOutputWidget;
    public HierarchyPanelView Hierarchy => _workspaceView.Hierarchy;
    public string ConsoleSelectedText =>
        _workspaceView.Console.SelectedText;

    public bool IsUiMode =>
        Editor.Session.ActiveEditorDocument
            is EditorUiDocument;

    public bool CanUndo =>
    Editor.Session.ActiveEditorDocument switch
    {
        EditorUiDocument document =>
            document.CommandHistory.CanUndo,

        EditorDocument document =>
            document.CommandHistory.CanUndo,
        TilemapDocument document =>
            document.CanUndo,
        PrefabDocument document =>
            document.CommandHistory.CanUndo,
        IEditorUndoRedoDocument document =>
            document.CanUndo,
        _ => false
    };

    public bool CanRedo =>
        Editor.Session.ActiveEditorDocument switch
        {
            EditorUiDocument document =>
                document.CommandHistory.CanRedo,

            EditorDocument document =>
                document.CommandHistory.CanRedo,
            TilemapDocument document =>
                document.CanRedo,
            PrefabDocument document =>
                document.CommandHistory.CanRedo,
            IEditorUndoRedoDocument document =>
                document.CanRedo,
            _ => false
        };

    public event Action? OpenRequested;
    public event Action? SaveRequested;
    public event Action? SaveAllRequested;
    public event Action? SaveAsRequested;
    public event Action? CloseRequested;
    public event Action<UiRect>? ToolsRequested;
    public event Action<UiRect>? ViewRequested;
    public event Action<UiRect>? EditRequested;
    public event Action<string?>? AssetCreationRequested;
    private readonly UiScrollView _documentTabs;

    public EditorMainShell(
        EditorContext editor,
        ITextureResourceManager assetPreviewTextures,
        EditorUiDocument? uiDocument, 
        UiOverlayLayer overlays, 
        DebugConsole? console = null, 
        InspectorPropertyEditorRegistry? propertyEditors = null, 
        ITextureManager? filePreviewTextureManager = null, UiFocusManager? focus = null)
    {
        ArgumentNullException.ThrowIfNull(
            editor);

        ArgumentNullException.ThrowIfNull(
            assetPreviewTextures);
        _debugConsole = console;
        Editor =
            editor;
        _overlays = overlays;
        _assetPreviewTextures = assetPreviewTextures;
        _filePreviewTextureManager = filePreviewTextureManager;
        Background =
            new UiColor(
                24,
                24,
                24,
                255);
        _propertyEditors = propertyEditors;
        HorizontalAlignment =
            UiHorizontalAlignment.Stretch;

        VerticalAlignment =
            UiVerticalAlignment.Stretch;

        var menuBar =
            CreateMenuBar();

        _menuBar = menuBar.Panel;
        _toolsButton = menuBar.ToolsButton;

        var toolbar =
            CreateToolbar();

        _toolbar = toolbar.Panel;
        _validateButton = toolbar.ValidateButton;
        _playButton = toolbar.PlayButton;
        _stopButton = toolbar.StopButton;
        _restartButton = toolbar.RestartButton;
        _hotReloadButton = toolbar.HotReloadButton;
        _closeButton = toolbar.CloseButton;

        _documentTabs = new UiScrollView
        {
            Background = new UiColor(28, 28, 28, 255),

            HorizontalAlignment = UiHorizontalAlignment.Stretch,
            VerticalAlignment = UiVerticalAlignment.Top,

            HorizontalScrolling = true,
            VerticalScrolling = false,

            ShowHorizontalScrollBar = true,
            ShowVerticalScrollBar = false,

            ScrollBarThickness = 10.0f,
            ScrollSpeed = 48.0f
        };

        _workspace =
            new UiPanel
            {
                Background =
                    new UiColor(
                        18,
                        18,
                        18,
                        255),

                HorizontalAlignment =
                    UiHorizontalAlignment.Stretch,

                VerticalAlignment =
                    UiVerticalAlignment.Stretch
            };
        _assetPickerDialog =
            focus is null
                ? null
                : new EditorAssetPickerDialog(
                    editor,
                    overlays,
                    focus);
        _actionPickerDialog =
    focus is null
        ? null
        : new EditorUiActionPickerDialog(
            overlays,
            focus);
        _workspaceView = new EditorWorkspaceView(
            editor,
            overlays,
            assetPreviewTextures,
            console,
            propertyEditors,
            filePreviewTextureManager,
            _assetPickerDialog,
            focus);

        _workspaceView.AssetActivated +=
    entry => AssetActivated?.Invoke(entry);
        _workspaceView.AssetCreationRequested +=
    directory => AssetCreationRequested?.Invoke(directory);
        _uiWorkspaceView =
            CreateUiWorkspaceView(
                uiDocument ??
                new EditorUiDocument(
                    "UI Workspace"));

        _workspace.AddChild(
            _workspaceView);

        _documentLabel =
            new UiLabel(
                "No document")
            {
                FontSize = 14.0f,

                Color =
                    new UiColor(
                        180,
                        180,
                        180,
                        255),

                HorizontalAlignment =
                    UiHorizontalAlignment.Right,

                VerticalAlignment =
                    UiVerticalAlignment.Center
            };

        AddChild(
            _menuBar);
        AddChild(_toolbar);
        AddChild(_documentTabs);
        AddChild(
            _workspace);

        AddChild(
            _documentLabel);
    }
    public EditorContext Editor { get; }

    public EditorUiDocument UiDocument =>
        _uiWorkspaceView.Document;

    public UiTextBox ConsoleInput =>
    _workspaceView.Console.CommandInput;

    public UiPanel Workspace =>
        _workspace;

    private EditorUiWorkspaceView CreateUiWorkspaceView(
        EditorUiDocument document)
    {
        Func<IReadOnlyList<string>, string?, Action<string>, bool>?
            pickAction = null;

        if (_actionPickerDialog is not null)
        {
            pickAction = _actionPickerDialog.Show;
        }

        var view = new EditorUiWorkspaceView(
            document,
            Editor,
            _overlays,
            _assetPreviewTextures,
            _filePreviewTextureManager,
            pickAction, () =>
            {
                CopySelectedUiElement();
            },
elementId =>
{
    PasteUiElement(elementId);
},
() => CanPasteUiElement);


        return view;
    }

    protected override Vector2 MeasureCore(
    UiLayoutContext context,
    Vector2 availableSize)
    {
        const float menuHeight = 32.0f;
        const float toolbarHeight = 36.0f;
        const float documentTabsHeight = 38.0f;
        const float documentHeight = 24.0f;

        _menuBar.Measure(
            context,
            new Vector2(
                availableSize.X,
                menuHeight));

        _toolbar.Measure(
    context,
    new Vector2(
        availableSize.X,
        toolbarHeight));

        _documentTabs.Measure(
            context,
            new Vector2(
                availableSize.X,
                documentTabsHeight));

        var workspaceHeight = MathF.Max(
            0.0f,
            availableSize.Y
                - menuHeight
                - toolbarHeight
                - documentTabsHeight
                - documentHeight);

        _workspace.Measure(
            context,
            new Vector2(
                availableSize.X,
                workspaceHeight));

        _documentLabel.Measure(
            context,
            new Vector2(
                availableSize.X,
                documentHeight));

        return availableSize;
    }

    protected override void ArrangeCore(
    UiRect finalRect)
    {
        const float menuHeight = 32.0f;
        const float toolbarHeight = 36.0f;
        const float documentTabsHeight = 38.0f;
        const float documentHeight = 24.0f;

        _menuBar.Arrange(
            new UiRect(
                finalRect.X,
                finalRect.Y,
                finalRect.Width,
                menuHeight));

        _toolbar.Arrange(
    new UiRect(
        finalRect.X,
        finalRect.Y + menuHeight,
        finalRect.Width,
        toolbarHeight));

        _documentTabs.Arrange(
            new UiRect(
                finalRect.X,
                finalRect.Y + menuHeight + toolbarHeight,
                finalRect.Width,
                documentTabsHeight));

        _workspace.Arrange(
            new UiRect(
                finalRect.X,
                finalRect.Y + menuHeight
                    + toolbarHeight
                    + documentTabsHeight,
                finalRect.Width,
                MathF.Max(
                    0.0f,
                    finalRect.Height
                        - menuHeight
                        - toolbarHeight
                        - documentTabsHeight
                        - documentHeight)));

        _documentLabel.Arrange(
            new UiRect(
                finalRect.X,
                finalRect.Bottom -
                documentHeight,
                finalRect.Width,
                documentHeight));
    }

    private void RestoreViewportIfCurrent(
    UiWidget content)
    {
        if (ReferenceEquals(
                _workspaceView.CenterContent,
                content))
        {
            _workspaceView.SetCenterContent(
                _workspaceView.Viewport);
        }
    }

    private void BindPrefabDocument(PrefabDocument? document)
    {
        if (ReferenceEquals(
                _prefabDocumentView?.Document,
                document))
        {
            return;
        }

        if (_prefabDocumentView is not null)
        {
            RestoreViewportIfCurrent(
                _prefabDocumentView);

            _prefabDocumentView.ReleaseResources();
            _prefabDocumentView = null;
        }

        if (document is null)
        {
            return;
        }

        _prefabDocumentView = new PrefabDocumentView(
            document,
            Editor.ComponentTypes,
            Editor.ComponentDependencies,
            _propertyEditors,
            Editor,
            _filePreviewTextureManager,
            _assetPickerDialog);
    }

    private void BindSpriteAnimationDocument(
    SpriteAnimationDocument? document)
    {
        if (ReferenceEquals(
                _spriteAnimationWorkspaceView?.Document,
                document))
        {
            return;
        }

        if (_spriteAnimationWorkspaceView is not null)
        {
            RestoreViewportIfCurrent(
                _spriteAnimationWorkspaceView);

            _spriteAnimationWorkspaceView.ReleaseResources();

            _spriteAnimationWorkspaceView = null;
        }

        if (document is null)
        {
            return;
        }

        _spriteAnimationWorkspaceView =
            new SpriteAnimationEditorPanelView(
                document,
                Editor,
                _filePreviewTextureManager,
                _assetPickerDialog);
    }

    public void RequestSave()
    {
        SaveRequested?.Invoke();
    }

    public void RequestSaveAll()
    {
        SaveAllRequested?.Invoke();
    }

    private void BindAnimationClipDocument(
    AnimationClipDocument? document)
{
    if (ReferenceEquals(
            _animationClipWorkspaceView?.Document,
            document))
    {
        return;
    }

    if (_animationClipWorkspaceView is not null)
    {
        RestoreViewportIfCurrent(
            _animationClipWorkspaceView);

        _animationClipWorkspaceView.ReleaseResources();

        _animationClipWorkspaceView = null;
    }

    if (document is null)
    {
        return;
    }

    _animationClipWorkspaceView =
        new AnimationClipEditorPanelView(
            document);
}

    private void BindScriptDefinitionDocument(
    ScriptDefinitionDocument? document)
    {
        if (ReferenceEquals(
                _scriptDefinitionWorkspaceView?.Document,
                document))
        {
            return;
        }

        if (_scriptDefinitionWorkspaceView is not null)
        {
            RestoreViewportIfCurrent(
                _scriptDefinitionWorkspaceView);

            _scriptDefinitionWorkspaceView = null;
        }

        if (document is null)
        {
            return;
        }

        _scriptDefinitionWorkspaceView =
            new ScriptDefinitionEditorPanelView(
                document,
                Editor,
                _debugConsole);
    }
    private void BindTilemapDocument(TilemapDocument? document)
    {
        if (ReferenceEquals(
                _tilemapWorkspaceView?.Document,
                document))
        {
            return;
        }

        if (_tilemapWorkspaceView is not null)
        {
            RestoreViewportIfCurrent(_tilemapWorkspaceView);
            _tilemapWorkspaceView.ReleaseResources();
            _tilemapWorkspaceView = null;
        }

        if (document is null)
        {
            return;
        }

        _tilemapWorkspaceView =
            new TilemapEditorPanelView(
                document,
                Editor,
                _assetPickerDialog,
                _filePreviewTextureManager);
    }

    private void BindTileSetDocument(TileSetDocument? document)
    {
        if (ReferenceEquals(
                _tileSetWorkspaceView?.Document,
                document))
        {
            return;
        }

        if (_tileSetWorkspaceView is not null)
        {
            RestoreViewportIfCurrent(_tileSetWorkspaceView);
            _tileSetWorkspaceView.ReleaseResources();
            _tileSetWorkspaceView = null;
        }

        if (document is null)
        {
            return;
        }

        _tileSetWorkspaceView =
            new TileSetEditorPanelView(
                document,
                Editor,
                _filePreviewTextureManager,
                _assetPickerDialog);
    }

    private void BindParticleEffectDocument(
    ParticleEffectDocument? document)
    {
        if (ReferenceEquals(
                _particleEffectWorkspaceView?.Document,
                document))
        {
            return;
        }

        if (_particleEffectWorkspaceView is not null)
        {
            RestoreViewportIfCurrent(
                _particleEffectWorkspaceView);

            _particleEffectWorkspaceView.ReleaseResources();

            _particleEffectWorkspaceView = null;
        }

        if (document is null)
        {
            return;
        }

        _particleEffectWorkspaceView =
            new ParticleEffectEditorPanelView(
                document,
                Editor,
                _filePreviewTextureManager,
                _assetPickerDialog);
    }

    private void BindUiDocument(
    EditorUiDocument document)
    {
        ArgumentNullException.ThrowIfNull(
            document);

        if (ReferenceEquals(
                _uiWorkspaceView.Document,
                document))
        {
            return;
        }

        RestoreViewportIfCurrent(
            _uiWorkspaceView);

        _uiWorkspaceView.ReleaseResources();

        _uiWorkspaceView =
            CreateUiWorkspaceView(
                document);
    }

    public void ReleaseResources()
    {
        BindTilemapDocument(null);
        BindTileSetDocument(null);
        BindScriptDefinitionDocument(null);
        BindSpriteAnimationDocument(null);
        BindAnimationClipDocument(null);
        BindPrefabDocument(null);
        _workspaceView.ReleaseResources();
        _uiWorkspaceView.ReleaseResources();
        BindParticleEffectDocument(null);
    }

    public void Refresh()
    {
        var activeDocument =
            Editor.Session.ActiveEditorDocument;

        var prefabDocument =
    activeDocument as PrefabDocument;

        BindPrefabDocument(prefabDocument);

        var tileSetDocument = activeDocument as TileSetDocument;
        BindTileSetDocument(tileSetDocument);
        var tilemapDocument = activeDocument as TilemapDocument;

        BindTilemapDocument(tilemapDocument);
        var worldDocument =
            activeDocument as EditorDocument;
        _workspaceView.SetWorldEditorContext(
    worldDocument is not null);
        var scriptDefinitionDocument =
    activeDocument as ScriptDefinitionDocument;
        var uiDocument =
            activeDocument as EditorUiDocument;

        var spriteAnimationDocument =
    activeDocument as SpriteAnimationDocument;

        BindSpriteAnimationDocument(spriteAnimationDocument);

        var particleEffectDocument =
            activeDocument as ParticleEffectDocument;
        var animationClipDocument =
    activeDocument as AnimationClipDocument;
        BindParticleEffectDocument(particleEffectDocument);
        BindAnimationClipDocument(
    animationClipDocument);
        BindScriptDefinitionDocument(
    scriptDefinitionDocument);
        RefreshDocumentTabs();

        if (activeDocument is EditorUiDocument activeUiDocument)
        {
            BindUiDocument(activeUiDocument);
        }

        UiWidget centerContent = activeDocument switch
        {
            EditorUiDocument =>
                _uiWorkspaceView,
            TileSetDocument
                when _tileSetWorkspaceView is { } view =>
                view,
            ScriptDefinitionDocument
                when _scriptDefinitionWorkspaceView is { } view =>
                view,

            ParticleEffectDocument
                when _particleEffectWorkspaceView is { } view =>
                view,

            AnimationClipDocument
                when _animationClipWorkspaceView is { } view =>
                view,
            PrefabDocument
                when _prefabDocumentView is { } view =>
                view,
            SpriteAnimationDocument
                when _spriteAnimationWorkspaceView is { } view =>
                view,
            TilemapDocument
when _tilemapWorkspaceView is { } view =>
view,
            _ =>
                _workspaceView.Viewport
        };

        _workspaceView.SetCenterContent(
            centerContent);

        _workspaceView.Visible = true;

        _uiWorkspaceView.Visible =
            uiDocument is not null;
        if (_tileSetWorkspaceView is not null)
        {
            _tileSetWorkspaceView.Visible =
                tileSetDocument is not null;
        }
        if (_tilemapWorkspaceView is not null)
        {
            _tilemapWorkspaceView.Visible =
                tilemapDocument is not null;
        }
        if (_particleEffectWorkspaceView is not null)
        {
            _particleEffectWorkspaceView.Visible =
                particleEffectDocument is not null;
        }
        if (_scriptDefinitionWorkspaceView is not null)
        {
            _scriptDefinitionWorkspaceView.Visible =
                scriptDefinitionDocument is not null;
        }
        if (_animationClipWorkspaceView is not null)
        {
            _animationClipWorkspaceView.Visible =
                animationClipDocument is not null;
        }
        if (_spriteAnimationWorkspaceView is not null)
        {
            _spriteAnimationWorkspaceView.Visible =
                spriteAnimationDocument is not null;
        }
        if (_prefabDocumentView is not null)
        {
            _prefabDocumentView.Visible =
                prefabDocument is not null;
        }
        _validateButton.Enabled =
            worldDocument is not null;

        _closeButton.Enabled =
            activeDocument is not null;

        string documentStatus;

        if (worldDocument is not null)
        {
            documentStatus = BuildDocumentStatus(
                worldDocument,
                worldDocument.IsDirty
                    ? "Unsaved changes"
                    : "Saved");
        }
        else if (tileSetDocument is not null)
        {
            documentStatus =
                $"Tile Set • {tileSetDocument.DisplayName} • " +
                (tileSetDocument.IsDirty
                    ? "Unsaved changes"
                    : "Saved");
        }
        else if (uiDocument is not null)
        {
            documentStatus =
                $"UI • {uiDocument.DisplayName} • " +
                (uiDocument.IsDirty
                    ? "Unsaved changes"
                    : "Saved");
        }
        else if (tilemapDocument is not null)
        {
            documentStatus =
                $"Tilemap • {tilemapDocument.DisplayName} • " +
                (tilemapDocument.IsDirty
                    ? "Unsaved changes"
                    : "Saved");
        }
        else if (particleEffectDocument is not null)
        {
            documentStatus =
                $"Particle Effect • {particleEffectDocument.DisplayName} • " +
                (particleEffectDocument.IsDirty
                    ? "Unsaved changes"
                    : "Saved");
        }
        else if (animationClipDocument is not null)
        {
            documentStatus =
                $"Animation Clip • {animationClipDocument.DisplayName} • " +
                (animationClipDocument.IsDirty
                    ? "Unsaved changes"
                    : "Saved");
        }
        else if (spriteAnimationDocument is not null)
        {
            documentStatus =
                $"Sprite Animation • {spriteAnimationDocument.DisplayName} • " +
                (spriteAnimationDocument.IsDirty
                    ? "Unsaved changes"
                    : "Saved");
        }
        else if (scriptDefinitionDocument is not null)
        {
            documentStatus =
                $"Script Definition • " +
                $"{scriptDefinitionDocument.DisplayName} • " +
                (scriptDefinitionDocument.IsDirty
                    ? "Unsaved changes"
                    : "Saved");
        }
        else
        {
            documentStatus = "No document";
        }

        var projectStatus =
            Editor.ActiveGameProject is { } project
                ? $"Project: {project.Name}"
                : "No project";

        _documentLabel.Text =
            $"{projectStatus} • {documentStatus}";

        UpdateGameControls();

        _workspaceView.Refresh();
        _uiWorkspaceView.Refresh();
    }

    private static string BuildDocumentStatus(
    EditorDocument document,
    string saveState)
    {
        var result =
            document.LastValidationResult;

        if (result is null)
        {
            return
                $"World • {saveState} • Validation: Not run";
        }

        var errors =
            result.Issues.Count(
                static issue =>
                    issue.Severity ==
                    ValidationSeverity.Error);

        var warnings =
            result.Issues.Count(
                static issue =>
                    issue.Severity ==
                    ValidationSeverity.Warning);

        if (errors > 0)
        {
            return
                $"World • {saveState} • Validation: {errors} error(s)";
        }

        if (warnings > 0)
        {
            return
                $"World • {saveState} • Validation: {warnings} warning(s)";
        }

        return
            $"World • {saveState} • Validation: OK";
    }

    private void RefreshDocumentTabs()
    {
        _documentTabs.ClearChildren();

        var documents =
            Editor.Session.AllDocuments;

        if (documents.Count == 0)
        {
            return;
        }

        var activeDocument =
            Editor.Session.ActiveEditorDocument;

        var tabs =
            new UiStackPanel
            {
                Orientation =
                    UiOrientation.Horizontal,

                Spacing = 2.0f,

                HorizontalAlignment =
                    UiHorizontalAlignment.Left,

                VerticalAlignment =
                    UiVerticalAlignment.Stretch
            };

        foreach (var document in documents)
        {
            var name =
                string.IsNullOrWhiteSpace(
                    document.FilePath)
                    ? document.DisplayName
                    : Path.GetFileName(
                        document.FilePath);

            if (string.IsNullOrWhiteSpace(name))
            {
                name = document.DocumentTypeId;
            }

            var isActive =
                ReferenceEquals(
                    document,
                    activeDocument);

            var prefix =
                isActive
                    ? "> "
                    : "  ";

            var dirty =
                document.IsDirty
                    ? " *"
                    : string.Empty;

            var button =
                new UiButton(
                    prefix +
                    name +
                    dirty)
                {
                    Width = 180.0f,
                    Height = 28.0f
                };

            button.Clicked +=
                () =>
                {
                    Editor.Session.Activate(
                        document);

                    Refresh();
                };

            tabs.AddChild(
                button);
        }

        _documentTabs.SetContent(tabs);
    }

    public bool CopySelectedUiElement()
    {
        if (Editor.Session.ActiveEditorDocument
            is not EditorUiDocument document)
        {
            return false;
        }

        if (document.Selection.Count != 1)
        {
            return false;
        }

        var selectedId = document.Selection.Items.First();
        var source = document.GetElement(selectedId);

        // Корневой элемент документа копировать нельзя.
        if (ReferenceEquals(source, document.Root) ||
            source.Parent is null)
        {
            return false;
        }

        _uiElementClipboard =
            EditorUiElementCloner.Clone(source);

        _uiElementClipboardSourceDocument = document;
        _uiElementClipboardParentId = source.Parent.Id;
        _uiElementPasteCount = 0;

        return true;
    }

    public bool PasteUiElement()
    {
        return PasteUiElement(null);
    }

    public bool PasteUiElement(Guid? targetParentId)
    {
        if (Editor.Session.ActiveEditorDocument
            is not EditorUiDocument document ||
            _uiElementClipboard is null)
        {
            return false;
        }

        // В исходном документе стараемся сохранить родителя.
        // При вставке в другой документ используем корень.
        var parentId =
            targetParentId is { } target &&
            document.ContainsElement(target)
                ? target
                : ReferenceEquals(
                    document,
                    _uiElementClipboardSourceDocument) &&
                  document.ContainsElement(_uiElementClipboardParentId)
                    ? _uiElementClipboardParentId
                    : document.Root.Id;

        _uiElementPasteCount++;

        var offsetValue = 20.0f * _uiElementPasteCount;

        var suffix =
            _uiElementPasteCount == 1
                ? " Copy"
                : $" Copy {_uiElementPasteCount}";

        var command = new PasteEditorUiElementCommand(
            document,
            _uiElementClipboard,
            parentId,
            new Vector2(offsetValue, offsetValue),
            suffix);

        document.Execute(command);

        document.Selection.Set(
            command.PastedElement.Id);

        Refresh();

        return true;
    }

    public void DuplicateSelectedUiElement()
    {
        if (Editor.Session.ActiveEditorDocument
            is not EditorUiDocument)
        {
            return;
        }

        _uiWorkspaceView.Hierarchy.DuplicateSelection();
    }

    public bool TryExecuteHierarchyShortcut(
        InputBinding key,
        bool controlDown,
        bool shiftDown,
        bool altDown)
    {
        return _workspaceView.Hierarchy.TryExecuteShortcut(
            key,
            controlDown,
            shiftDown,
            altDown);
    }

    public void Undo()
    {
        switch (Editor.Session.ActiveEditorDocument)
        {
            case EditorUiDocument uiDocument:
                uiDocument.Undo();
                break;

            case EditorDocument:
                Editor.Actions.Execute(
                    "edit.undo",
                    Editor.ActionContext);
                break;
            case TilemapDocument tilemapDocument:
                tilemapDocument.Undo();
                break;
            case PrefabDocument prefabDocument:
                prefabDocument.Undo();
                _prefabDocumentView?.Refresh();
                break;
            case IEditorUndoRedoDocument document:
                document.Undo();
                break;
        }

        Refresh();
    }

    public void Redo()
    {
        switch (Editor.Session.ActiveEditorDocument)
        {
            case EditorUiDocument uiDocument:
                uiDocument.Redo();
                break;

            case EditorDocument:
                Editor.Actions.Execute(
                    "edit.redo",
                    Editor.ActionContext);
                break;
            case TilemapDocument tilemapDocument:
                tilemapDocument.Redo();
                break;
            case PrefabDocument prefabDocument:
                prefabDocument.Redo();
                _prefabDocumentView?.Refresh();
                break;
            case IEditorUndoRedoDocument document:
                document.Redo();
                break;
        }

        Refresh();
    }
    private (UiPanel Panel, UiButton ToolsButton) CreateMenuBar()
    {
        var panel = new UiPanel
        {
            Background = new UiColor(32, 32, 32, 255),
            Padding = new UiThickness(8, 2, 8, 2),
            HorizontalAlignment = UiHorizontalAlignment.Stretch,
            VerticalAlignment = UiVerticalAlignment.Top
        };

        var buttons = new UiStackPanel
        {
            Orientation = UiOrientation.Horizontal,
            Spacing = 4.0f,
            HorizontalAlignment = UiHorizontalAlignment.Left,
            VerticalAlignment = UiVerticalAlignment.Stretch
        };

        UiButton AddMenuButton(
            string text,
            float width,
            Action<UiRect> requested)
        {
            var button = new UiButton(text)
            {
                Width = width,
                Height = 28.0f
            };

            button.Clicked += () =>
                requested(button.Bounds);

            buttons.AddChild(button);

            return button;
        }

        AddMenuButton(
            "Edit",
            64.0f,
            bounds => EditRequested?.Invoke(bounds));

        AddMenuButton(
            "View",
            64.0f,
            bounds => ViewRequested?.Invoke(bounds));

        var toolsButton = AddMenuButton(
            "Tools",
            72.0f,
            bounds => ToolsRequested?.Invoke(bounds));

        panel.AddChild(buttons);

        return (panel, toolsButton);
    }

    private (
        UiPanel Panel,
        UiButton ValidateButton,
        UiButton PlayButton,
        UiButton StopButton,
        UiButton RestartButton,
        UiButton HotReloadButton,
        UiButton CloseButton) CreateToolbar()
    {
        var panel = new UiPanel
        {
            Background = new UiColor(28, 28, 28, 255),
            Padding = new UiThickness(8, 3, 8, 3),
            HorizontalAlignment = UiHorizontalAlignment.Stretch,
            VerticalAlignment = UiVerticalAlignment.Top
        };

        var buttons = new UiStackPanel
        {
            Orientation = UiOrientation.Horizontal,
            Spacing = 6.0f,
            HorizontalAlignment = UiHorizontalAlignment.Left,
            VerticalAlignment = UiVerticalAlignment.Stretch
        };

        UiButton AddButton(
            string text,
            float width,
            Action action)
        {
            var button = new UiButton(text)
            {
                Width = width,
                Height = 30.0f
            };

            button.Clicked += action;
            buttons.AddChild(button);

            return button;
        }

        void AddSeparator()
        {
            buttons.AddChild(new UiPanel
            {
                Width = 1.0f,
                Height = 22.0f,
                Background = new UiColor(70, 70, 70, 255),
                VerticalAlignment = UiVerticalAlignment.Center
            });
        }

        AddButton("New Project", 112.0f,
        () => NewProjectRequested?.Invoke());

        AddButton(
        "Open Project",
        112.0f,
        () => OpenProjectRequested?.Invoke());

        AddButton(
        "Open IDE",
        88.0f,
        () => OpenProjectInIdeRequested?.Invoke());

        AddSeparator();

        var playButton = AddButton(
            "Play",
            64.0f,
            () => PlayRequested?.Invoke());
        var hotReloadButton = AddButton(
    "Hot Reload",
    100.0f,
    () => HotReloadRequested?.Invoke());
        var stopButton = AddButton(
            "Stop",
            64.0f,
            () => StopRequested?.Invoke());

        var restartButton = AddButton(
            "Restart",
            80.0f,
            () => RestartRequested?.Invoke());


        AddButton("Open", 64.0f,
            () => OpenRequested?.Invoke());

        AddButton("Save", 64.0f, RequestSave);

        AddButton("Save All", 84.0f, RequestSaveAll);

        AddButton("Save As", 78.0f,
            () => SaveAsRequested?.Invoke());

        var closeButton = AddButton(
            "Close",
            64.0f,
            () => CloseRequested?.Invoke());

        AddSeparator();

        var validateButton = AddButton(
            "Validate",
            80.0f,
            () =>
            {
                var document =
                    Editor.Session.ActiveEditorDocument as EditorDocument;

                if (document is null)
                {
                    return;
                }

                Editor.Actions.Execute(
                    "validation.validate",
                    Editor.ActionContext);

                var result =
                    document.LastValidationResult;

                if (result is null)
                {
                    _debugConsole?.WriteError(
                        "Validation did not produce a result.");

                    Refresh();
                    return;
                }

                if (result.Issues.Count == 0)
                {
                    _debugConsole?.WriteLine(
                        $"Validation passed for '{document.DisplayName}'.");
                }
                else
                {
                    _debugConsole?.Write(
                        result.IsValid
                            ? DiagnosticLevel.Warning
                            : DiagnosticLevel.Error,
                        $"Validation finished for '{document.DisplayName}' " +
                        $"with {result.Issues.Count} issue(s).");

                    foreach (var issue in result.Issues)
                    {
                        var level =
                            issue.Severity switch
                            {
                                ValidationSeverity.Info =>
                                    DiagnosticLevel.Info,

                                ValidationSeverity.Warning =>
                                    DiagnosticLevel.Warning,

                                ValidationSeverity.Error =>
                                    DiagnosticLevel.Error,

                                _ =>
                                    DiagnosticLevel.Info
                            };

                        _debugConsole?.Write(
                            level,
                            $"[{issue.Code}] {issue.Message}",
                            issue.Code);
                    }
                }

                Refresh();
            });

        panel.AddChild(buttons);

        return (
            panel,
            validateButton,
            playButton,
            stopButton,
            restartButton,
            hotReloadButton,
            closeButton);
    }


    public void SetGameRunning(bool isRunning)
    {
        if (_isGameRunning == isRunning)
        {
            return;
        }

        _isGameRunning = isRunning;

        UpdateGameControls();
    }

    private void UpdateGameControls()
    {
        var hasProject =
            Editor.ActiveGameProject is not null;

        _playButton.Enabled =
            hasProject && !_isGameRunning;

        _stopButton.Enabled =
            hasProject && _isGameRunning;

        _restartButton.Enabled =
            hasProject && _isGameRunning;
        _hotReloadButton.Enabled =
    hasProject && !_isGameRunning;
    }
}