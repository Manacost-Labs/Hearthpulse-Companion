#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;
#else
using Hearthpulse.UI.Infrastructure;
#endif
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Stats;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main;
#else
namespace Hearthpulse.UI.Main;
#endif

internal enum StatsPage { Battlegrounds, Constructed, Arena, Brawl }

/// <summary>
/// A live window retains at most one mode's input. Leaving for Home keeps a clean page reusable, but a
/// history change drops the rows even when the page is hidden. Offscreen renders share one eager read.
/// </summary>
internal sealed class StatisticsHistory(HistoryStore history)
{
    private readonly LatestWork _load = new();
    private readonly LatestWork[] _builds = Enum.GetValues<StatsPage>().Select(_ => new LatestWork()).ToArray();
    private Task? _loading;
    private int _revision = -1;
    private string? _scope;
    private bool _dirty;
    private IReadOnlyList<GameRecord>? _games;

    public StatsPage? Visible { get; private set; }

    public void Show(string page)
    {
        StatsPage? next = page switch
        {
            "Battlegrounds" => StatsPage.Battlegrounds,
            ConstructedPage.Standard or ConstructedPage.Wild => StatsPage.Constructed,
            "Arena" => StatsPage.Arena,
            "Brawl" => StatsPage.Brawl,
            _ => null,
        };
        if (Visible == next)
        {
            return;
        }

        CancelRead();
        if (Visible is { } previous && _builds[(int)previous].Cancel())
        {
            _dirty = true;
        }

        Visible = next;
    }

    private void CancelRead()
    {
        _load.Cancel();
        _loading = null;
    }

    public void Invalidate() => _dirty = true;

    public Task RefreshAsync(BackgroundWork background, string? scope, Action<IReadOnlyList<GameRecord>> loaded,
        IReadOnlyList<GameRecord>? deckGames = null)
    {
        var revision = history.Revision;
        if (_revision != revision || (scope is not null && scope != _scope))
        {
            CancelRead();
            foreach (var build in _builds)
            {
                build.Cancel();
            }

            _games = null;
            _revision = revision;
            _scope = scope;
        }

        if (scope is null)
        {
            return Task.CompletedTask;
        }

        if (_games is not null)
        {
            if (_dirty)
            {
                _dirty = false;
                loaded(_games);
            }

            return Task.CompletedTask;
        }

        // Reloads and navigation can ask for the same page while its read is still in the queue.
        if (_loading is { IsCompleted: false })
        {
            return _loading;
        }

        return _loading = _load.RunAsync(background, token => scope == "All"
            ? history.Recent(int.MaxValue, cancellationToken: token)
            : history.ForStats(scope, deckGames, token), games =>
        {
            if (history.Revision == revision)
            {
                _games = games;
                _dirty = false;
                loaded(games);
            }
        });
    }

    public bool TryGet(StatsPage page, string? scope, out IReadOnlyList<GameRecord> games)
    {
        games = _games ?? [];
        if (scope == "All")
        {
            return true;
        }

        if (Visible != page || scope != _scope || _games is null || _revision != history.Revision)
        {
            if (Visible is null)
            {
                _dirty = true;
            }

            return false;
        }

        return true;
    }

    public Task BuildAsync(StatsPage page, BackgroundWork background, Func<CancellationToken, Action> build) =>
        _builds[(int)page].RunAsync(background, build, apply => apply());
}
