using Engine.Core.Events;
using Engine.Input;
using Engine.Tests.UI.Helpers;
using Engine.UI.Assets;
using Engine.UI.Controls;
using Engine.UI.Core;
using Engine.UI.Layout;
using Engine.Core.Math;

namespace Engine.Tests.UI;

public sealed class UiSystemTests
{
    [Fact]
    public void Focus_WithoutInputRouter_SupportsProgrammaticFocus()
    {
        using var graphics =
            new RecordingGraphicsDevice(
                new TestFontManager());

        using var ui = new UiSystem(
            graphics,
            800,
            600);

        var button = new UiButton("Test");

        ui.Root.AddChild(button);

        ui.Focus.SetFocus(button);

        Assert.Same(button, ui.Focus.FocusedWidget);
        Assert.True(button.IsFocused);
    }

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
    public void Dispose_ReleasesActionsAndPreservesEventBus()
    {
        using var graphics =
            new RecordingGraphicsDevice(
                new TestFontManager());

        using var events = new EventBus();

        using var ui = new UiSystem(
            graphics,
            800,
            600);

        var runtime = ui.ConfigureActions(events);

        runtime.Register(
            "TestAction",
            () => new TestActionEvent());

        var asset = CreateButtonAsset();

        var instance = ui.AddAsset(asset.Asset);

        var button = Assert.IsType<UiButton>(
            instance.Get(asset.ButtonId));

        ui.Dispose();

        Assert.Null(ui.ActionRuntime);
        Assert.Null(instance.Root.Parent);

        Assert.Throws<ObjectDisposedException>(
            () => runtime.Load(asset.Asset));

        button.Click();

        Assert.Equal(0, events.PendingCount);

        events.Publish(new TestActionEvent());

        Assert.Equal(1, events.PendingCount);

        Assert.False(graphics.IsDisposed);
    }

    [Fact]
    public void AddAsset_RejectsForeignParent()
    {
        using var graphics =
            new RecordingGraphicsDevice(
                new TestFontManager());

        using var events = new EventBus();

        using var first = new UiSystem(
            graphics,
            800,
            600);

        using var second = new UiSystem(
            graphics,
            800,
            600);

        first.ConfigureActions(events);

        var asset = CreateButtonAsset();

        Assert.Throws<InvalidOperationException>(
            () => first.AddAsset(
                asset.Asset,
                second.Root));
    }

    [Fact]
    public void AddAsset_AttachesRootAndPublishesEvent()
    {
        using var graphics =
            new RecordingGraphicsDevice(
                new TestFontManager());

        using var events = new EventBus();

        using var ui = new UiSystem(
            graphics,
            800,
            600);

        var actions = ui.ConfigureActions(events);

        actions.Register(
            "TestAction",
            () => new TestActionEvent());

        var asset = CreateButtonAsset();

        var instance = ui.AddAsset(asset.Asset);

        Assert.Same(ui.Root, instance.Root.Parent);

        Assert.False(instance.Root.ConsumesPointerInput);

        var button = Assert.IsType<UiButton>(
            instance.Get(asset.ButtonId));

        button.Click();

        Assert.Equal(1, events.PendingCount);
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
    private static (UiAsset Asset, Guid ButtonId)
    CreateButtonAsset()
    {
        var rootId = Guid.NewGuid();
        var buttonId = Guid.NewGuid();

        var asset = new UiAsset(
            "TestMenu",
            new Vector2(800, 600),
            new[]
            {
            new UiAssetElement(
                rootId,
                Guid.Empty,
                UiAssetElementType.Root,
                "Root",
                new UiAssetLayout(
                    UiAnchor.TopLeft,
                    Vector2.Zero,
                    new Vector2(800, 600))),

            new UiAssetElement(
                buttonId,
                rootId,
                UiAssetElementType.Button,
                "Button",
                new UiAssetLayout(
                    UiAnchor.Center,
                    Vector2.Zero,
                    new Vector2(200, 50)),
                text: "Test",
                action: "TestAction")
            });

        return (asset, buttonId);
    }

    private sealed record TestActionEvent : IEvent;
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