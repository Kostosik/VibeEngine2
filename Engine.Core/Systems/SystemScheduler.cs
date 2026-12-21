namespace Engine.Core.Systems;

public sealed class SystemScheduler : IDisposable
{
    private bool _disposed;
    private readonly List<SystemRegistration> _registrations = new();
    private readonly ISystemExecutionStrategy _executionStrategy;
    private readonly Dictionary<
        Type,
        SystemRegistration> _registrationsByType = new();

    private SystemExecutionPlan<IUpdateSystem>? _updatePlan;
    private int _isExecuting;
    private int _startedSystemCount;
    private int _completedSystemCount;
    private SystemExecutionPlan<IFixedUpdateSystem>? _fixedUpdatePlan;

    private readonly record struct DispatchState<TContext>(
    SystemScheduler Scheduler,
    TContext Context);

    private static readonly Action<
        DispatchState<SystemContext>,
        IUpdateSystem> s_updateDispatcher =
            static (state, system) =>
                state.Scheduler.ExecuteUpdateSystem(
                    system,
                    state.Context);

    private static readonly Action<
        DispatchState<FixedSystemContext>,
        IFixedUpdateSystem> s_fixedUpdateDispatcher =
            static (state, system) =>
                state.Scheduler.ExecuteFixedUpdateSystem(
                    system,
                    state.Context);

    private bool _built;

    public int SystemCount =>
        _registrations.Count;

    public bool IsBuilt =>
        _built;
    public SystemExecutionStatistics?
    LastUpdateStatistics
    { get; private set; }

    public SystemExecutionStatistics?
        LastFixedUpdateStatistics
    { get; private set; }
    /// <summary>
    /// Raised before a system starts execution.
    /// </summary>
    /// <remarks>
    /// If an observer throws, the system is not executed
    /// and SystemExecuted is not raised for that attempt.
    /// </remarks>
    public event Action<SystemRegistration>? SystemExecuting;

    /// <summary>
    /// Raised after a system execution attempt,
    /// including failed execution.
    /// </summary>
    /// <remarks>
    /// Observer exceptions are propagated unless
    /// the system itself has already failed.
    /// In that case, the original system exception
    /// takes precedence.
    /// </remarks>
    public event Action<SystemRegistration>? SystemExecuted;

    public SystemScheduler(
    ISystemExecutionStrategy? executionStrategy = null)
    {
        _executionStrategy =
            executionStrategy ??
            new SequentialSystemExecutionStrategy();
    }

    public SystemRegistration Add(
        object system,
        SystemPhase phase)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(
            system);

        EnsureNotBuilt();

        var systemType =
            system.GetType();

        if (_registrationsByType.ContainsKey(systemType))
        {
            throw new InvalidOperationException(
                $"System '{systemType.Name}' is already registered.");
        }

        ValidatePhase(
            system,
            phase);

        var registration =
            new SystemRegistration(
                systemType,
                system,
                phase,
                _registrations.Count);

        _registrations.Add(
            registration);

        _registrationsByType.Add(
            systemType,
            registration);

        return registration;
    }

    public void Build()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        EnsureNotBuilt();

        ValidateDependencies();

        var updateRegistrations =
            _registrations
                .Where(registration =>
                    registration.Phase == SystemPhase.Update)
                .ToList();

        var fixedRegistrations =
            _registrations
                .Where(registration =>
                    registration.Phase == SystemPhase.FixedUpdate)
                .ToList();

        var updatePlan =
            SystemExecutionPlan<IUpdateSystem>.Build(
                updateRegistrations);

        var fixedUpdatePlan =
            SystemExecutionPlan<IFixedUpdateSystem>.Build(
                fixedRegistrations);

        foreach (var registration in _registrations)
        {
            registration.Lock();
        }

        _updatePlan = updatePlan;
        _fixedUpdatePlan = fixedUpdatePlan;

        _built = true;
    }

    public void Update(
        SystemContext context)
    {
        EnterExecution();

        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            EnsureBuilt();

            _startedSystemCount = 0;
            _completedSystemCount = 0;

            var successful = false;

            try
            {
                _updatePlan!.Execute(
                    _executionStrategy,
                    new DispatchState<SystemContext>(
                        this,
                        context),
                    s_updateDispatcher);

                successful = true;
            }
            finally
            {
                LastUpdateStatistics =
                    new SystemExecutionStatistics(
                        SystemPhase.Update,
                        _updatePlan!.SystemCount,
                        _startedSystemCount,
                        _completedSystemCount,
                        successful);
            }
        }
        finally
        {
            ExitExecution();
        }
    }

    public void FixedUpdate(
        FixedSystemContext context)
    {
        EnterExecution();

        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            EnsureBuilt();

            _startedSystemCount = 0;
            _completedSystemCount = 0;

            var successful = false;

            try
            {
                _fixedUpdatePlan!.Execute(
                    _executionStrategy,
                    new DispatchState<FixedSystemContext>(
                        this,
                        context),
                    s_fixedUpdateDispatcher);

                successful = true;
            }
            finally
            {
                LastFixedUpdateStatistics =
                    new SystemExecutionStatistics(
                        SystemPhase.FixedUpdate,
                        _fixedUpdatePlan!.SystemCount,
                        _startedSystemCount,
                        _completedSystemCount,
                        successful);
            }
        }
        finally
        {
            ExitExecution();
        }
    }

    private void ExecuteUpdateSystem(
        IUpdateSystem system,
        SystemContext context)
    {
        var registration =
            GetRegistration(system);

        SystemExecuting?.Invoke(registration);

        var systemFailed = false;

        try
        {
            Interlocked.Increment(
                ref _startedSystemCount);

            system.Update(context);

            Interlocked.Increment(
                ref _completedSystemCount);
        }
        catch
        {
            systemFailed = true;
            throw;
        }
        finally
        {
            NotifySystemExecuted(
                registration,
                systemFailed);
        }
    }

    private void ExecuteFixedUpdateSystem(
        IFixedUpdateSystem system,
        FixedSystemContext context)
    {
        var registration =
            GetRegistration(system);

        SystemExecuting?.Invoke(registration);

        var systemFailed = false;

        try
        {
            Interlocked.Increment(
                ref _startedSystemCount);

            system.FixedUpdate(context);

            Interlocked.Increment(
                ref _completedSystemCount);
        }
        catch
        {
            systemFailed = true;
            throw;
        }
        finally
        {
            NotifySystemExecuted(
                registration,
                systemFailed);
        }
    }

    private void NotifySystemExecuted(
    SystemRegistration registration,
    bool systemFailed)
    {
        try
        {
            SystemExecuted?.Invoke(registration);
        }
        catch when (systemFailed)
        {
            // Preserve the original system exception.
        }
    }

    private SystemRegistration GetRegistration(
        object system)
    {
        var systemType =
            system.GetType();

        if (_registrationsByType.TryGetValue(
                systemType,
                out var registration))
        {
            return registration;
        }

        throw new InvalidOperationException(
            $"System '{systemType.Name}' is not registered.");
    }

    private void ValidatePhase(
        object system,
        SystemPhase phase)
    {
        switch (phase)
        {
            case SystemPhase.Update
                when system is not IUpdateSystem:

                throw new ArgumentException(
                    $"System '{system.GetType().Name}' " +
                    "must implement IUpdateSystem.",
                    nameof(system));

            case SystemPhase.FixedUpdate
                when system is not IFixedUpdateSystem:

                throw new ArgumentException(
                    $"System '{system.GetType().Name}' " +
                    "must implement IFixedUpdateSystem.",
                    nameof(system));

            case SystemPhase.Update:
            case SystemPhase.FixedUpdate:
                return;

            default:
                throw new ArgumentOutOfRangeException(
                    nameof(phase),
                    phase,
                    "Unknown system phase.");
        }
    }

    private void ValidateDependencies()
    {
        foreach (var registration in _registrations)
        {
            foreach (var dependency in registration.AfterTypes)
            {
                ValidateDependency(
                    registration,
                    dependency);
            }

            foreach (var dependency in registration.BeforeTypes)
            {
                ValidateDependency(
                    registration,
                    dependency);
            }
        }
    }

    private void ValidateDependency(
    SystemRegistration registration,
    Type dependency)
    {
        if (registration.SystemType == dependency)
        {
            throw new InvalidOperationException(
                $"System '{registration.SystemType.Name}' " +
                "cannot depend on itself.");
        }

        if (!_registrationsByType.TryGetValue(
                dependency,
                out var dependencyRegistration))
        {
            throw new InvalidOperationException(
                $"System '{registration.SystemType.Name}' " +
                $"references '{dependency.Name}', " +
                "but that system is not registered.");
        }

        if (dependencyRegistration.Phase != registration.Phase)
        {
            throw new InvalidOperationException(
                $"System '{registration.SystemType.Name}' " +
                $"cannot depend on '{dependency.Name}' " +
                "because they belong to different phases.");
        }
    }

    private void EnsureNotBuilt()
    {
        if (_built)
        {
            throw new InvalidOperationException(
                "Scheduler has already been built.");
        }
    }

    private void EnterExecution()
    {
        if (Interlocked.CompareExchange(
                ref _isExecuting,
                1,
                0) != 0)
        {
            throw new InvalidOperationException(
                "Scheduler does not support reentrant " +
                "or concurrent execution.");
        }
    }

    private void ExitExecution()
    {
        Interlocked.Exchange(
            ref _isExecuting,
            0);
    }

    private void EnsureBuilt()
    {
        if (!_built)
        {
            throw new InvalidOperationException(
                "Scheduler must be built before execution.");
        }
    }

    public void Dispose()
    {
        if (Interlocked.CompareExchange(
                ref _isExecuting,
                1,
                0) != 0)
        {
            throw new InvalidOperationException(
                "Scheduler cannot be disposed during " +
                "an active operation.");
        }

        try
        {
            if (_disposed)
                return;

            SystemExecuting = null;
            SystemExecuted = null;

            _updatePlan = null;
            _fixedUpdatePlan = null;

            foreach (var registration in _registrations)
            {
                registration.Lock();
            }

            _registrations.Clear();
            _registrationsByType.Clear();

            _built = false;
            _disposed = true;
        }
        finally
        {
            ExitExecution();
        }
    }
}