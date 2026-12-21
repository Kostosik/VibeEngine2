using Engine.Core.Time;
using System.Diagnostics;

namespace Engine.Core.Application;

public sealed class GameLoop :
    IGameLoopController,
    IFrameTimingGameLoop,
    IGameLoopDiagnostics
{
    public IFrameTimingRecorder? FrameTimingRecorder
    {
        get;
        set;
    }

    private readonly IApplication _application;
    private readonly IClock _clock;
    private bool _shutdownRequested;
    private bool _paused;
    private bool _stepRequested;
    private readonly SimulationOverloadPolicy _overloadPolicy;
    public bool IsPaused => _paused;
    private bool _isExecuting;
    private readonly Duration _tickDuration;
    private readonly Duration _maxFrameDelta;
    private readonly int _maxFixedStepsPerFrame;

    private Duration _elapsed = Duration.Zero;
    private Duration _accumulator = Duration.Zero;
    private SimulationRate _simulationRate;
    private Tick _tick = Tick.Zero;

    private bool _initialized;
    private bool _shutdown;

    public GameLoop(
        IApplication application,
        SimulationRate simulationRate)
        : this(
            application,
            simulationRate,
            new GameLoopOptions())
    {
    }

    public GameLoop(
    IApplication application,
    SimulationRate simulationRate,
    GameLoopOptions options)
    : this(
        application,
        simulationRate,
        new StopwatchClock(),
        (options ?? throw new ArgumentNullException(
            nameof(options))).MaxFrameDelta,
        options.MaxFixedStepsPerFrame,
        options.OverloadPolicy)
    {
    }

    public GameLoop(
        IApplication application,
        SimulationRate simulationRate,
        IClock clock,
        Duration maxFrameDelta,
        int maxFixedStepsPerFrame)
        : this(
            application,
            simulationRate,
            clock,
            maxFrameDelta,
            maxFixedStepsPerFrame,
            SimulationOverloadPolicy.DropBacklog)
    {
    }

    public GameLoop(
    IApplication application,
    SimulationRate simulationRate,
    IClock clock,
    Duration maxFrameDelta,
    int maxFixedStepsPerFrame,
    SimulationOverloadPolicy overloadPolicy)
    {
        ArgumentNullException.ThrowIfNull(application);
        ArgumentNullException.ThrowIfNull(clock);

        if (!simulationRate.IsValid)
        {
            throw new ArgumentOutOfRangeException(
                nameof(simulationRate));
        }

        if (maxFrameDelta.Value <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxFrameDelta),
                "Maximum frame delta must be greater than zero.");
        }

        if (maxFixedStepsPerFrame <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxFixedStepsPerFrame),
                "Maximum fixed steps per frame must be greater than zero.");
        }

        if (!Enum.IsDefined(overloadPolicy))
        {
            throw new ArgumentOutOfRangeException(
                nameof(overloadPolicy));
        }

        _application = application;
        _clock = clock;
        _simulationRate = simulationRate;
        _tickDuration = simulationRate.TickDuration;

        _maxFrameDelta = maxFrameDelta;
        _maxFixedStepsPerFrame = maxFixedStepsPerFrame;
        _overloadPolicy = overloadPolicy;
    }

    public bool IsInitialized =>
        _initialized;

    public bool IsShutdown =>
        _shutdown;

    public Tick Tick =>
        _tick;

    public Duration Elapsed =>
        _elapsed;

    public Duration Accumulator =>
        _accumulator;

    public Duration MaxFrameDelta =>
        _maxFrameDelta;

    public int MaxFixedStepsPerFrame =>
        _maxFixedStepsPerFrame;
    public SimulationOverloadPolicy OverloadPolicy =>
    _overloadPolicy;


    /// <summary>
    /// Statistics of the last successfully completed update.
    /// </summary>
    public GameLoopStatistics LastUpdateStatistics
    {
        get;
        private set;
    }

    public double InterpolationAlpha
    {
        get
        {
            if (_paused)
            {
                return 1.0;
            }

            if (_tickDuration.IsZero)
            {
                return 0.0;
            }

            var alpha =
                _accumulator.TotalSeconds /
                _tickDuration.TotalSeconds;

            return System.Math.Clamp(
                alpha,
                0.0,
                1.0);
        }
    }

    public void Initialize()
    {
        EnterExecution();

        try
        {
            InitializeCore();
        }
        finally
        {
            ExitExecution();
        }
    }

    private void InitializeCore()
    {
        if (_initialized)
        {
            throw new InvalidOperationException(
                "Game loop has already been initialized.");
        }

        if (_shutdown)
        {
            throw new InvalidOperationException(
                "Game loop has already been shut down.");
        }

        try
        {
            _application.Initialize();

            _clock.Restart();

            _initialized = true;
        }
        catch
        {
            // Экземпляр с неудачной инициализацией нельзя запускать повторно.
            _shutdown = true;

            try
            {
                _application.Shutdown();
            }
            catch
            {
                // Не подменяем исходную ошибку инициализации.
            }

            try
            {
                _clock.Stop();
            }
            catch
            {
                // Ошибка остановки часов также не должна
                // подменять первоначальную ошибку.
            }

            throw;
        }
    }


    public void Update()
    {
        EnterExecution();

        try
        {
            EnsureInitialized();

            var delta =
                new Duration(_clock.Elapsed);

            _clock.Restart();

            UpdateCore(delta);
        }
        finally
        {
            ExitExecution();
        }
    }

    public void Update(Duration delta)
    {
        EnterExecution();

        try
        {
            UpdateCore(delta);
        }
        finally
        {
            ExitExecution();
        }
    }

    private void UpdateCore(Duration delta)
    {
        EnsureInitialized();

        if (delta.IsNegative)
        {
            throw new ArgumentOutOfRangeException(
                nameof(delta),
                "Frame delta cannot be negative.");
        }
        var inputDelta = delta;
        if (delta.Value >
            _maxFrameDelta.Value)
        {
            delta = _maxFrameDelta;
        }

        _elapsed += delta;

        if (!_paused)
        {
            _accumulator += delta;
        }

        var timingRecorder = FrameTimingRecorder;

        if (timingRecorder?.IsCapturing == true)
        {
            timingRecorder.BeginUpdate();
        }

        var frameTime =
            new TimeSnapshot(
                delta,
                _elapsed,
                _tick);

        if (timingRecorder?.IsCapturing == true)
        {
            var startTimestamp = Stopwatch.GetTimestamp();
            var applicationFailed = false;

            try
            {
                _application.Update(frameTime);
            }
            catch
            {
                applicationFailed = true;
                throw;
            }
            finally
            {
                try
                {
                    timingRecorder.RecordUpdate(
                        Stopwatch.GetElapsedTime(startTimestamp));
                }
                catch when (applicationFailed)
                {
                    // Preserve the original application exception.
                }
            }
        }
        else
        {
            _application.Update(frameTime);
        }
        // Не начинаем FixedUpdate, если во время Update
        // было запрошено завершение приложения.
        var fixedSteps = 0;
        var droppedSimulationTime = Duration.Zero;
        var isOverloaded = false;

        if (!_shutdownRequested && !_shutdown)
        {
            if (_paused)
            {
                if (_stepRequested)
                {
                    _stepRequested = false;

                    ExecuteFixedStep();

                    fixedSteps++;
                }
            }
            else
            {
                while (!_shutdownRequested &&
                       !_shutdown &&
                       !_paused &&
                       _accumulator.Value >= _tickDuration.Value &&
                       fixedSteps < _maxFixedStepsPerFrame)
                {
                    _accumulator -= _tickDuration;

                    ExecuteFixedStep();

                    fixedSteps++;
                }

                if (!_shutdownRequested &&
                    !_shutdown &&
                    !_paused &&
                    fixedSteps == _maxFixedStepsPerFrame &&
                    _accumulator.Value >= _tickDuration.Value)
                {
                    isOverloaded = true;

                    var previousAccumulator = _accumulator;

                    HandleSimulationOverload();

                    droppedSimulationTime =
                        previousAccumulator - _accumulator;
                }
            }
        }

        LastUpdateStatistics = new GameLoopStatistics(
            inputDelta,
            delta,
            fixedSteps,
            droppedSimulationTime,
            _accumulator,
            isOverloaded);
    }

    public void Render()
    {
        EnterExecution();

        try
        {
            RenderCore();
        }
        finally
        {
            ExitExecution();
        }
    }

    private void RenderCore()
    {
        EnsureInitialized();

        var timingRecorder = FrameTimingRecorder;

        if (timingRecorder?.IsCapturing == true)
        {
            var startTimestamp = Stopwatch.GetTimestamp();
            var applicationFailed = false;

            try
            {
                _application.Render(InterpolationAlpha);
            }
            catch
            {
                applicationFailed = true;
                throw;
            }
            finally
            {
                try
                {
                    timingRecorder.RecordRender(
                        Stopwatch.GetElapsedTime(startTimestamp));
                }
                catch when (applicationFailed)
                {
                    // Preserve the original application exception.
                }
            }

            return;
        }

        _application.Render(InterpolationAlpha);
    }
    /// <summary>
    /// Requests shutdown after the current game-loop update completes.
    /// </summary>
    public void RequestShutdown()
    {
        if (!_initialized || _shutdown)
        {
            return;
        }

        _shutdownRequested = true;
        _stepRequested = false;
    }

    public void Shutdown()
    {
        EnterExecution();

        try
        {
            ShutdownCore();
        }
        finally
        {
            ExitExecution();
        }
    }

    private void ShutdownCore()
    {
        if (!_initialized)
        {
            throw new InvalidOperationException(
                "Game loop has not been initialized.");
        }

        if (_shutdown)
        {
            throw new InvalidOperationException(
                "Game loop has already been shut down.");
        }
        _shutdownRequested = true;
        Exception? clockStopException = null;

        try
        {
            _clock.Stop();
        }
        catch (Exception exception)
        {
            clockStopException = exception;
        }

        try
        {
            _application.Shutdown();
        }
        catch when (clockStopException is not null)
        {
            // Сохраняем исходную ошибку часов,
            // даже если завершение приложения тоже завершилось ошибкой.
        }
        finally
        {
            _shutdown = true;
        }

        if (clockStopException is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo
                .Capture(clockStopException)
                .Throw();
        }
    }
    private void EnterExecution()
    {
        if (_isExecuting)
        {
            throw new InvalidOperationException(
                "Game loop does not support reentrant execution.");
        }

        _isExecuting = true;
    }

    private void ExitExecution()
    {
        _isExecuting = false;
    }

    private void EnsureInitialized()
    {
        if (!_initialized)
        {
            throw new InvalidOperationException(
                "Game loop must be initialized before use.");
        }

        if (_shutdown)
        {
            throw new InvalidOperationException(
                "Game loop has already been shut down.");
        }
    }

    public void Pause()
    {
        EnsureInitialized();

        if (_paused)
        {
            return;
        }

        _paused = true;
        _stepRequested = false;
        _accumulator = Duration.Zero;
    }

    public void Resume()
    {
        EnsureInitialized();

        if (!_paused)
        {
            return;
        }

        _paused = false;
        _stepRequested = false;
    }

    public bool RequestStep()
    {
        EnsureInitialized();

        if (!_paused || _shutdownRequested)
        {
            return false;
        }

        _stepRequested = true;

        return true;
    }

    private void HandleSimulationOverload()
    {
        switch (_overloadPolicy)
        {
            case SimulationOverloadPolicy.DropBacklog:
                {
                    _accumulator = Duration.Zero;
                    break;
                }

            case SimulationOverloadPolicy.DropExcessTicks:
                {
                    var remainingTicks =
                        _accumulator.Value.Ticks %
                        _tickDuration.Value.Ticks;

                    _accumulator = new Duration(
                        TimeSpan.FromTicks(remainingTicks));

                    break;
                }

            case SimulationOverloadPolicy.PreserveBacklog:
                {
                    break;
                }

            default:
                {
                    throw new InvalidOperationException(
                        "Unsupported simulation overload policy.");
                }
        }
    }

    private void ExecuteFixedStep()
    {
        _tick++;

        var simulationTime =
            new SimulationTime(
                _simulationRate.SimulationDelta,
                _tick);

        var timingRecorder = FrameTimingRecorder;

        if (timingRecorder?.IsCapturing == true)
        {
            var startTimestamp = Stopwatch.GetTimestamp();
            var applicationFailed = false;

            try
            {
                _application.FixedUpdate(simulationTime);
            }
            catch
            {
                applicationFailed = true;
                throw;
            }
            finally
            {
                try
                {
                    timingRecorder.RecordFixedUpdate(
                        Stopwatch.GetElapsedTime(startTimestamp));
                }
                catch when (applicationFailed)
                {
                    // Preserve the original application exception.
                }
            }

            return;
        }

        _application.FixedUpdate(simulationTime);
    }
}