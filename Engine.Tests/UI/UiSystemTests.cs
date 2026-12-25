using Engine.Input;
using Engine.Tests.UI.Helpers;
using Engine.UI.Controls;
using Engine.UI.Core;

namespace Engine.Tests.UI;

public sealed class UiSystemTests
{
    [Fact]
    public void Update_PreservesModalConsumptionUntilNextFrame()
    {
        using var graphics =
            new RecordingGraphicsDevice(
                new TestFontManager());

        using var ui = new UiSystem(
            graphics,
            800,
            600);

        ui.BlockedDevices =
            InputDeviceCategory.Keyboard |
            InputDeviceCategory.Mouse;

        var widget = new UpdateWidget
        {
            UpdateAction = () =>
            {
                ui.BlockedDevices =
                    InputDeviceCategory.None;
            }
        };

        ui.Root.AddChild(widget);

        ui.Update(0.016);

        Assert.Equal(
            InputDeviceCategory.None,
            ui.BlockedDevices);

        Assert.Equal(
            InputDeviceCategory.Keyboard |
            InputDeviceCategory.Mouse,
            ui.ConsumedDevices);

        ui.Update(0.016);

        Assert.Equal(
            InputDeviceCategory.None,
            ui.ConsumedDevices);
    }

    [Fact]
    public void Dispose_ClearsWidgetsAndPreservesGraphics()
    {
        using var graphics =
            new RecordingGraphicsDevice(
                new TestFontManager());

        var ui = new UiSystem(
            graphics,
            800,
            600);

        var widget = new UiPanel();
        var overlay = new UiPanel();

        ui.Root.AddChild(widget);
        ui.AddOverlay(overlay);

        ui.Dispose();

        Assert.Empty(ui.Root.Children);
        Assert.Empty(ui.Overlays.Children);

        Assert.Null(widget.Parent);
        Assert.Null(overlay.Parent);

        Assert.False(graphics.IsDisposed);

        ui.Dispose();

        Assert.False(graphics.IsDisposed);
    }

    [Fact]
    public void DisposedSystem_RejectsLifecycleOperations()
    {
        using var graphics =
            new RecordingGraphicsDevice(
                new TestFontManager());

        var ui = new UiSystem(
            graphics,
            800,
            600);

        ui.Dispose();

        Assert.Throws<ObjectDisposedException>(
            () => ui.Update(0.016));

        Assert.Throws<ObjectDisposedException>(
            ui.Render);

        Assert.Throws<ObjectDisposedException>(
            () => ui.Resize(1024, 768));
    }

    [Fact]
    public void Dispose_WhenWidgetDetachingThrows_ContinuesCleanup()
    {
        using var graphics =
            new RecordingGraphicsDevice(
                new TestFontManager());

        var ui = new UiSystem(
            graphics,
            800,
            600);

        var throwing = new ThrowingWidget();
        var normal = new UiPanel();

        ui.Root.AddChild(throwing);
        ui.Root.AddChild(normal);

        var exception =
            Assert.Throws<AggregateException>(
                ui.Dispose);

        Assert.Single(
            exception.Flatten().InnerExceptions);

        Assert.Empty(ui.Root.Children);

        Assert.Null(throwing.Parent);
        Assert.Null(normal.Parent);

        Assert.False(graphics.IsDisposed);

        ui.Dispose();
    }

    private sealed class ThrowingWidget : UiWidget
    {
        protected override void OnDetachingFromTree()
        {
            throw new InvalidOperationException(
                "Widget detaching failed.");
        }
    }

    private sealed class UpdateWidget : UiWidget
    {
        public Action? UpdateAction { get; init; }

        public override void Update(double deltaSeconds)
        {
            base.Update(deltaSeconds);

            UpdateAction?.Invoke();
        }
    }
}