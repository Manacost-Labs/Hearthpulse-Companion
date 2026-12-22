namespace Hearthpulse.Tests;

/// <summary>
/// The synchronization context of a test that returns nothing: counts what the test posted or started, so its end can be
/// waited for. xUnit's own (`AsyncTestSyncContext`, 2.9.3) changes its count and its event apart: two callbacks posted at
/// once can replace the event the runner already waits on, and the run then hangs with no work left
/// (docs/mutation-testing.md, "A run that never ended").
/// </summary>
public sealed class PostedWork(SynchronizationContext? inner) : SynchronizationContext
{
    private readonly Lock _gate = new();
    private int _running;
    private Exception? _failure;
    private TaskCompletionSource<Exception?>? _waiting;

    public override void OperationStarted()
    {
        lock (_gate)
        {
            _running++;
        }
    }

    public override void OperationCompleted()
    {
        lock (_gate)
        {
            if (--_running == 0)
            {
                _waiting?.SetResult(_failure);
                _waiting = null;
            }
        }
    }

    public override void Post(SendOrPostCallback d, object? state)
    {
        OperationStarted();
        if (inner is null)
        {
            ThreadPool.QueueUserWorkItem(_ => Run(d, state));
        }
        else
        {
            inner.Post(_ => Run(d, state), null);
        }
    }

    public override void Send(SendOrPostCallback d, object? state)
    {
        OperationStarted();
        if (inner is null)
        {
            Run(d, state);
        }
        else
        {
            inner.Send(_ => Run(d, state), null);
        }
    }

    /// <summary>Ends when nothing posted or started is left, with the first exception a callback threw.</summary>
    public Task<Exception?> WaitForCompletionAsync()
    {
        lock (_gate)
        {
            if (_running == 0)
            {
                return Task.FromResult(_failure);
            }

            _waiting ??= new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
            return _waiting.Task;
        }
    }

    private void Run(SendOrPostCallback d, object? state)
    {
        try
        {
            d(state);
        }
        catch (Exception ex)
        {
            lock (_gate)
            {
                _failure ??= ex;
            }
        }
        finally
        {
            OperationCompleted();
        }
    }
}
