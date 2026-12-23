using Engine.Audio.Data;

namespace Engine.Audio.Resources;

internal sealed class PendingAudioLoad : IDisposable
{
    private readonly CancellationTokenSource _cancellation = new();
    private Task? _releaseTask;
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

    public Task CancelAndRelease()
    {
        Completion.TrySetCanceled();

        return CancelPreparationAndRelease();
    }

    public Task CancelPreparationAndRelease()
    {
        return _releaseTask ??=
            CancelPreparationCoreAsync();
    }

    private async Task CancelPreparationCoreAsync()
    {
        try
        {
            try
            {
                await _cancellation.CancelAsync()
                    .ConfigureAwait(false);
            }
            finally
            {
                try
                {
                    await Preparation
                        .ConfigureAwait(false);
                }
                catch
                {
                    // Результат отменённой подготовки
                    // больше не используется.
                    // Исключение задачи наблюдается.
                }
            }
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

    public void Dispose()
    {
        _cancellation.Dispose();
    }
}