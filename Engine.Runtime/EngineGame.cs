using Engine.Core.Application;
using Engine.Core.Systems;
using Engine.Core.Time;
using Engine.Input;

namespace Engine.Runtime;

/// <summary>
/// Base class for a user-defined game.
/// The host creates EngineRuntime and supplies it to the game.
/// </summary>
public abstract class EngineGame : Application
{
    private bool _initializationStarted;
    private bool _initialized;
    private bool _shutdown;
    private IUiRuntime? _ui;
    private int _uiViewportWidth;
    private int _uiViewportHeight;
    protected EngineGame(EngineRuntime runtime)
    {
        ArgumentNullException.ThrowIfNull(runtime);
        Runtime = runtime;
    }

    protected InputActionMap InputActions =>
    Runtime.Services.InputActions;

    /// <summary>
    /// The engine runtime available to the game.
    /// </summary>
    public EngineRuntime Runtime { get; }

    /// <summary>
    /// The optional user interface runtime owned by the game.
    /// </summary>
    protected IUiRuntime? Ui => _ui;

    /// <summary>
    /// Configure game-specific systems before runtime initialization.
    /// </summary>
    protected virtual void ConfigureRuntime()
    {
    }

    /// <summary>
    /// Creates an optional user interface after runtime initialization.
    /// Ownership of the returned instance is transferred to the game.
    /// </summary>
    protected virtual IUiRuntime? CreateUi()
    {
        return null;
    }

    /// <summary>
    /// Called after the engine runtime has been initialized.
    /// </summary>
    protected virtual void OnInitialize()
    {
    }

    /// <summary>
    /// Called once per frame, before the engine update systems.
    /// </summary>
    protected virtual void OnUpdate(TimeSnapshot time)
    {
    }

    /// <summary>
    /// Called before the engine fixed-update systems.
    /// </summary>
    protected virtual void OnFixedUpdate(SimulationTime time)
    {
    }

    /// <summary>
    /// Called after the engine fixed-update systems
    /// have successfully completed the simulation step.
    /// </summary>
    protected virtual void OnAfterFixedUpdate(SimulationTime time)
    {
    }

    /// <summary>
    /// Called for rendering while the host's graphics frame is active.
    /// </summary>
    protected virtual void OnRender(double interpolationAlpha)
    {
    }

    /// <summary>
    /// Called before the engine runtime is shut down.
    /// </summary>
    protected virtual void OnShutdown()
    {
    }

    public sealed override void Initialize()
    {
        if (_initializationStarted)
        {
            throw new InvalidOperationException(
                "Game initialization has already been started.");
        }

        if (_shutdown)
        {
            throw new InvalidOperationException(
                "The game has already been shut down.");
        }

        _initializationStarted = true;

        try
        {
            ConfigureRuntime();

            Runtime.Initialize();

            if (Runtime.Services.HasGraphics)
            {
                _ui = CreateUi();

                SynchronizeUiViewport();
            }

            OnInitialize();

            _initialized = true;
        }
        catch
        {
            try
            {
                OnShutdown();
            }
            catch
            {
                // Preserve the original initialization exception.
            }
            finally
            {
                try
                {
                    DisposeUi();
                }
                catch
                {
                    // Preserve the original initialization exception.
                }
                finally
                {
                    ShutdownRuntimeSafely();

                    _shutdown = true;
                }
            }

            throw;
        }
    }

    public sealed override void Update(TimeSnapshot time)
    {
        EnsureActive();

        var deltaSeconds = time.Delta.TotalSeconds;

        if (!Runtime.Services.HasInput)
        {
            UpdateUi(deltaSeconds);
        }
        else
        {
            var input = Runtime.Services.Input;

            if (_ui is IInputConsumption consumption &&
                input is IPhasedInput phasedInput)
            {
                phasedInput.UpdateBackend();

                UpdateUi(deltaSeconds);

                phasedInput.UpdateActions(
                    consumption.ConsumedDevices);
            }
            else
            {
                input.Update();

                UpdateUi(deltaSeconds);
            }
        }

        OnUpdate(time);

        Runtime.Update(
            new SystemContext(time));
    }

    public sealed override void FixedUpdate(SimulationTime time)
    {
        EnsureActive();

        OnFixedUpdate(time);

        Runtime.FixedUpdate(
            new FixedSystemContext(time));

        OnAfterFixedUpdate(time);
    }

    public sealed override void Render(double interpolationAlpha)
    {
        EnsureActive();

        if (!Runtime.Services.HasGraphics)
        {
            return;
        }

        OnRender(interpolationAlpha);

        if (Runtime.Services.HasRenderingServices)
        {
            Runtime.RenderTilemaps();
            Runtime.RenderSprites();
            Runtime.RenderParticles();
        }

        if (_ui is not null)
        {
            SynchronizeUiViewport();

            _ui.Render();
        }
    }

    public sealed override void Shutdown()
    {
        if (!_initialized || _shutdown)
        {
            return;
        }

        _initialized = false;
        _shutdown = true;

        List<Exception>? errors = null;

        try
        {
            OnShutdown();
        }
        catch (Exception exception)
        {
            (errors ??= new()).Add(exception);
        }

        try
        {
            DisposeUi();
        }
        catch (Exception exception)
        {
            (errors ??= new()).Add(exception);
        }
        finally
        {
            ShutdownRuntimeSafely();
        }

        if (errors is { Count: 1 })
        {
            System.Runtime.ExceptionServices
                .ExceptionDispatchInfo
                .Capture(errors[0])
                .Throw();
        }

        if (errors is { Count: > 1 })
        {
            throw new AggregateException(errors);
        }
    }

    private void EnsureActive()
    {
        if (!_initialized || _shutdown)
        {
            throw new InvalidOperationException(
                "The game must be initialized and running.");
        }
    }
    private void UpdateUi(double deltaSeconds)
    {
        if (_ui is null)
        {
            return;
        }

        SynchronizeUiViewport();

        _ui.Update(deltaSeconds);
    }
    private void SynchronizeUiViewport()
    {
        if (_ui is null ||
            !Runtime.Services.HasCamera)
        {
            return;
        }

        var viewport =
            Runtime.Services.Camera.ViewportSize;

        var width = (int)viewport.X;
        var height = (int)viewport.Y;

        if (width <= 0 || height <= 0)
        {
            return;
        }

        if (_uiViewportWidth == width &&
            _uiViewportHeight == height)
        {
            return;
        }

        _ui.Resize(width, height);

        _uiViewportWidth = width;
        _uiViewportHeight = height;
    }

    private void DisposeUi()
    {
        var ui = _ui;

        _ui = null;

        ui?.Dispose();
    }
    private void ShutdownRuntimeSafely()
    {
        if (!Runtime.IsInitialized || Runtime.IsShutdown)
        {
            return;
        }

        try
        {
            Runtime.Shutdown();
        }
        catch
        {
            // Preserve the original initialization or shutdown exception.
        }
    }
}