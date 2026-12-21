using Engine.Core.Math;
using Engine.Graphics.Commands;
using Engine.UI.Core;
using Engine.UI.Layout;
using Engine.UI.Styling;

namespace Engine.UI.Controls;

public sealed class UiTooltip : UiPanel
{
    private readonly UiOverlayLayer _overlay;
    private readonly UiWidget? _target;
    private readonly UiLabel _label;

    private double _hoverTime;

    public UiTooltip(
    UiOverlayLayer overlay,
    UiWidget target,
    string text)
    : this(overlay, new UiTheme())
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(text);

        _target = target;
        Text = text;

        _overlay.AddChild(this);
    }

    internal UiTooltip(
        UiOverlayLayer overlay,
        UiTheme theme)
    {
        ArgumentNullException.ThrowIfNull(overlay);
        ArgumentNullException.ThrowIfNull(theme);

        _overlay = overlay;

        Padding = theme.TooltipPadding;
        Background = theme.TooltipBackground;
        Border = theme.TooltipBorder;

        HorizontalAlignment =
            UiHorizontalAlignment.Left;

        VerticalAlignment =
            UiVerticalAlignment.Top;

        IsHitTestVisible = false;
        ZIndex = 20000;

        _label = new UiLabel
        {
            FontSize = theme.TooltipFontSize,
            Color = theme.TooltipText,

            HorizontalAlignment =
                UiHorizontalAlignment.Left,

            VerticalAlignment =
                UiVerticalAlignment.Center
        };

        AddChild(_label);

        Visible = false;
    }

    public string Text
    {
        get => _label.Text;
        set => _label.Text = value;
    }
    public UiColor Border { get; set; }
    public double ShowDelay { get; set; } = 0.5;

    public new Vector2 Offset { get; set; } =
        new(
            8.0f,
            8.0f);

    public void Hide()
    {
        _hoverTime = 0.0;
        Visible = false;
    }

    protected override void OnRender(
    UiRenderContext context)
    {
        base.OnRender(context);

        if (Border != UiColor.Transparent)
        {
            context.DrawRectangle(
                Bounds,
                Border,
                filled: false,
                layer: 1);
        }
    }

    public override void Update(
        double deltaSeconds)
    {
        if (_target is null)
        {
            base.Update(deltaSeconds);
            return;
        }
        if (!_target.Visible ||
            !_target.Enabled ||
            !_target.IsHovered)
        {
            Hide();
            return;
        }

        _hoverTime +=
            Math.Max(
                0.0,
                deltaSeconds);

        if (!Visible &&
            _hoverTime >= ShowDelay)
        {
            Show();
        }

        if (Visible)
        {
            UpdatePosition();
        }

        base.Update(
            deltaSeconds);
    }

    private void Show()
    {
        Visible = true;

        UpdatePosition();
    }

    private void UpdatePosition()
    {
        if (_target is null)
        {
            return;
        }
        var targetBounds =
            _target.Bounds;

        var overlayBounds =
            _overlay.Bounds;

        var size =
            DesiredSize;

        var x =
            targetBounds.X +
            Offset.X;

        var y =
            targetBounds.Bottom +
            Offset.Y;

        if (size.X > 0.0f &&
            x + size.X >
            overlayBounds.Right)
        {
            x =
                targetBounds.Right -
                size.X -
                Offset.X;
        }

        if (size.Y > 0.0f &&
            y + size.Y >
            overlayBounds.Bottom)
        {
            y =
                targetBounds.Y -
                size.Y -
                Offset.Y;
        }

        x =
            MathF.Max(
                overlayBounds.X,
                MathF.Min(
                    x,
                    overlayBounds.Right -
                    size.X));

        y =
            MathF.Max(
                overlayBounds.Y,
                MathF.Min(
                    y,
                    overlayBounds.Bottom -
                    size.Y));

        _overlay.SetPosition(
            this,
            new Vector2(
                x,
                y));
    }
}