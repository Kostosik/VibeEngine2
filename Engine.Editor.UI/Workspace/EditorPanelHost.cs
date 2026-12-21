using Engine.Core.Math;
using Engine.Graphics.Commands;
using Engine.UI.Controls;
using Engine.UI.Core;
using Engine.UI.Layout;

namespace Engine.Editor.UI.Workspace;

public sealed class EditorPanelHost : UiPanel
{
    private readonly UiLabel _header;
    private readonly UiPanel _contentHost;

    public EditorPanelHost(string title)
    {
        Background = new UiColor(28, 28, 28, 255);

        Padding = new UiThickness(6.0f);

        HorizontalAlignment =
            UiHorizontalAlignment.Stretch;

        VerticalAlignment =
            UiVerticalAlignment.Stretch;

        ClipChildren = true;

        _header = new UiLabel(title)
        {
            FontSize = 14.0f,

            Color = new UiColor(
                190, 190, 190, 255),

            HorizontalAlignment =
                UiHorizontalAlignment.Stretch,

            VerticalAlignment =
                UiVerticalAlignment.Stretch
        };

        _contentHost = new UiPanel
        {
            HorizontalAlignment =
                UiHorizontalAlignment.Stretch,

            VerticalAlignment =
                UiVerticalAlignment.Stretch,

            ClipChildren = true
        };

        AddChild(_header);
        AddChild(_contentHost);
    }

    public string Title
    {
        get => _header.Text;
        set => _header.Text = value;
    }

    public float HeaderHeight { get; set; } = 22.0f;

    public float HeaderSpacing { get; set; } = 6.0f;

    public void SetContent(UiWidget content)
    {
        ArgumentNullException.ThrowIfNull(content);

        if (_contentHost.Children.Count == 1 &&
            ReferenceEquals(
                _contentHost.Children[0],
                content))
        {
            return;
        }

        if (content.Parent is not null)
        {
            throw new InvalidOperationException(
                "Content already belongs to a parent.");
        }

        _contentHost.ClearChildren();
        _contentHost.AddChild(content);
    }

    protected override Vector2 MeasureCore(
        UiLayoutContext context,
        Vector2 availableSize)
    {
        var horizontalPadding =
            Padding.Left + Padding.Right;

        var verticalPadding =
            Padding.Top + Padding.Bottom;

        var width = MathF.Max(
            0.0f,
            availableSize.X - horizontalPadding);

        var height = MathF.Max(
            0.0f,
            availableSize.Y - verticalPadding);

        var headerHeight = MathF.Min(
            MathF.Max(0.0f, HeaderHeight),
            height);

        var spacing = MathF.Min(
            MathF.Max(0.0f, HeaderSpacing),
            height - headerHeight);

        var contentHeight = MathF.Max(
            0.0f,
            height - headerHeight - spacing);

        _header.Measure(
            context,
            new Vector2(width, headerHeight));

        _contentHost.Measure(
            context,
            new Vector2(width, contentHeight));

        return new Vector2(
            MathF.Max(
                _header.DesiredSize.X,
                _contentHost.DesiredSize.X)
                + horizontalPadding,

            headerHeight
                + spacing
                + _contentHost.DesiredSize.Y
                + verticalPadding);
    }

    protected override void ArrangeCore(
        UiRect finalRect)
    {
        var content = finalRect.Deflate(Padding);

        var headerHeight = MathF.Min(
            MathF.Max(0.0f, HeaderHeight),
            content.Height);

        var spacing = MathF.Min(
            MathF.Max(0.0f, HeaderSpacing),
            content.Height - headerHeight);

        _header.Arrange(
            new UiRect(
                content.X,
                content.Y,
                content.Width,
                headerHeight));

        var contentTop =
            content.Y + headerHeight + spacing;

        _contentHost.Arrange(
            new UiRect(
                content.X,
                contentTop,
                content.Width,
                MathF.Max(
                    0.0f,
                    content.Bottom - contentTop)));
    }
}