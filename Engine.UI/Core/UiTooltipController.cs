using Engine.Core.Math;
using Engine.UI.Controls;
using Engine.UI.Input;
using Engine.UI.Layout;
using Engine.UI.Styling;

namespace Engine.UI.Core;

internal sealed class UiTooltipController
{
    private readonly UiOverlayLayer _overlay;
    private readonly UiTooltip _tooltip;
    private readonly UiTheme _theme;

    private UiWidget? _target;
    private double _hoverTime;

    public UiTooltipController(
        UiOverlayLayer overlay,
        UiTheme theme)
    {
        _overlay = overlay;
        _theme = theme;

        _tooltip = new UiTooltip(
            overlay,
            theme);
    }

    public void Update(
        UiInputRouter input,
        UiLayoutContext layout,
        double deltaSeconds)
    {
        var target = ResolveTarget(
            input.HoveredWidget);

        if (target is null ||
            input.IsPointerBusy)
        {
            Reset();
            return;
        }

        if (!ReferenceEquals(_target, target))
        {
            Reset();
            _target = target;
        }

        _hoverTime += Math.Max(
            0.0,
            deltaSeconds);

        if (_hoverTime < _theme.TooltipShowDelay)
        {
            return;
        }

        _tooltip.Text = target.Tooltip!;

        Show(
            layout,
            input.PointerPosition);
    }

    private static UiWidget? ResolveTarget(
        UiWidget? widget)
    {
        while (widget is not null)
        {
            if (!widget.Visible ||
                !widget.Enabled)
            {
                return null;
            }

            if (!string.IsNullOrWhiteSpace(
                    widget.Tooltip))
            {
                return widget;
            }

            widget = widget.Parent;
        }

        return null;
    }

    private void Show(
        UiLayoutContext layout,
        Vector2 pointer)
    {
        var bounds = _overlay.Bounds;

        _tooltip.Measure(
            layout,
            bounds.Size);

        var size = _tooltip.DesiredSize;

        if (size.X > bounds.Width ||
            size.Y > bounds.Height)
        {
            Hide();
            return;
        }

        var position =
            pointer + _theme.TooltipOffset;

        if (position.Y + size.Y > bounds.Bottom)
        {
            position = new Vector2(
                position.X,
                pointer.Y -
                size.Y -
                _theme.TooltipOffset.Y);
        }

        position = new Vector2(
            Math.Clamp(
                position.X,
                bounds.X,
                bounds.Right - size.X),
            Math.Clamp(
                position.Y,
                bounds.Y,
                bounds.Bottom - size.Y));

        var localPosition = new Vector2(
            position.X - bounds.X,
            position.Y - bounds.Y);

        if (_tooltip.Parent is null)
        {
            _overlay.Show(
                _tooltip,
                localPosition);
        }
        else
        {
            _overlay.SetPosition(
                _tooltip,
                localPosition);

            _tooltip.Visible = true;
        }
    }

    private void Hide()
    {
        _tooltip.Visible = false;

        if (ReferenceEquals(
                _tooltip.Parent,
                _overlay))
        {
            _overlay.Hide(_tooltip);
        }
    }

    public void Reset()
    {
        Hide();

        _target = null;
        _hoverTime = 0.0;
    }
}