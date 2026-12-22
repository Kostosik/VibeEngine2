using Engine.Audio.Data;

namespace Engine.Audio.Resources;

internal sealed class PendingAudioLoad : IDisposable
{
    private readonly CancellationTokenSource _cancellation = new();
    private int _releaseStarted;
    private readonly List<Task<IAudioBuffer>> _waiters = [];

    public bool HasWaiters
    {
        get
        {
            _waiters.RemoveAll(
                static task => task.IsCompleted);

            return _waiters.Count > 0;
        }
    }
    public CancellationToken CancellationToken =>
        _cancellation.Token;

    public Task<AudioData> Preparation { get; }

    public TaskCompletionSource<IAudioBuffer> Completion { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public PendingAudioLoad(
        Func<CancellationToken, Task<AudioData>> prepare)
    {
        ArgumentNullException.ThrowIfNull(prepare);

        try
        {
            Preparation = prepare(_cancellation.Token);
        }
        catch
        {
            _cancellation.Dispose();

            throw;
        }
    }

    public void CancelAndRelease()
    {
        Completion.TrySetCanceled();

        CancelPreparationAndRelease();
    }

    public void CancelPreparationAndRelease()
    {
        if (Interlocked.Exchange(
                ref _releaseStarted, 1) != 0)
        {
            return;
        }

        _ = CancelPreparationCoreAsync();
    }

    private async Task CancelPreparationCoreAsync()
    {
        try
        {
            await _cancellation.CancelAsync()
                .ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            System.Diagnostics.Trace.TraceError(
                "Audio preparation cancellation failed: {0}",
                exception);
        }

        try
        {
            await Preparation.ConfigureAwait(false);
        }
        catch
        {
            // Результат подготовки больше не используется.
            // Исключение задачи наблюдается.
        }
        finally
        {
            Dispose();
        }
    }

    public ValueTask<IAudioBuffer> WaitAsync(
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var task = Completion.Task.WaitAsync(
            cancellationToken);

        _waiters.Add(task);

        return new ValueTask<IAudioBuffer>(task);
    }

    public void Cancel()
    {
        _cancellation.Cancel();
    }

    public void Dispose()
    {
        _cancellation.Dispose();
    }
}