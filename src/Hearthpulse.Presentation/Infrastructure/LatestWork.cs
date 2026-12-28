#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Infrastructure;
#else
namespace Hearthpulse.UI.Infrastructure;
#endif

/// <summary>One replaceable calculation. Never use for writes, uploads or other work that must be delivered.</summary>
internal sealed class LatestWork
{
    private readonly Lock _gate = new();
    private CancellationTokenSource? _pending;

    public bool Cancel()
    {
        lock (_gate)
        {
            if (_pending is null)
            {
                return false;
            }

            _pending.Cancel();
            _pending = null;
            return true;
        }
    }

    /// <summary>Skips superseded queue entries before they start and checks again on the caller's context.</summary>
    public async Task RunAsync<T>(BackgroundWork background, Func<CancellationToken, T> build, Action<T> apply) where T : class
    {
        using var request = new CancellationTokenSource();
        var token = request.Token;
        lock (_gate)
        {
            _pending?.Cancel();
            _pending = request;
        }

        try
        {
            var result = await background.RunAsync(() => token.IsCancellationRequested ? null : build(token)).ConfigureAwait(true);
            // Tests and offscreen renders can finish on separate threads. Keep the check and commit together.
            lock (_gate)
            {
                if (result is not null && !token.IsCancellationRequested)
                {
                    _pending = null;
                    apply(result);
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // A newer selection owns the result.
        }
        finally
        {
            lock (_gate)
            {
                if (_pending == request)
                {
                    _pending = null;
                }
            }
        }
    }
}
