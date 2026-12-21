namespace Engine.Core.Systems;

/// <summary>
/// Executes a prebuilt system execution plan.
/// </summary>
/// <remarks>
/// Batches must execute in their specified order.
/// Systems within a batch may execute concurrently
/// when their access to shared state permits it.
///
/// Each system must execute exactly once
/// during a successful execution pass.
///
/// Execution must not return or throw until
/// all work started by the strategy has completed.
///
/// The execution plan must not be modified.
/// Execution callbacks must not be retained
/// for use after this method completes.
/// </remarks>
public interface ISystemExecutionStrategy
{
    void Execute<TSystem>(
        IReadOnlyList<IReadOnlyList<TSystem>> batches,
        Action<TSystem> execute)
        where TSystem : class;
}