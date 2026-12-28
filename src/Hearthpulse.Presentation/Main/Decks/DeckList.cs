#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;
#else
using Hearthpulse.UI.Infrastructure;
#endif
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Stats;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main.Decks;
#else
namespace Hearthpulse.UI.Main.Decks;
#endif

/// <summary>Full families belong to the deck page. A period or format only filters the table.</summary>
internal sealed class DeckList(HistoryStore history)
{
    internal sealed record Catalog(IReadOnlyList<DeckFamily> Families, IReadOnlyList<MergeSuggestion>? Suggestions);

    internal sealed record Result(Catalog Catalog, IReadOnlyList<DeckFamily> Shown, IReadOnlyList<MergeSuggestion> Suggestions, bool Any);

    private readonly LatestWork _load = new();
    private readonly LatestWork _build = new();
    private IReadOnlyList<GameRecord>? _games;
    private Catalog? _catalog;
    private int _revision = -1;
    private int? _loading;
    private (string? Format, StatsPeriod Period)? _table;

    public IReadOnlyList<GameRecord>? CurrentGames => _revision == history.DeckRevision ? _games : null;
    public bool CanBuild => _games is not null;
    public bool NeedsTable(string format, StatsPeriod period) => _table != (format, period);

    public bool CancelTable()
    {
        if (_table is not { Format: not null } || !_build.Cancel())
        {
            return false;
        }

        _table = null;
        return true;
    }

    public void Invalidate()
    {
        _build.Cancel();
        _table = null;
        _catalog = null;
    }

    public void SetGames(IReadOnlyList<GameRecord> games)
    {
        Invalidate();
        _games = games;
    }

    public async Task RefreshAsync(BackgroundWork background, bool redraw, Action rebuild)
    {
        var revision = history.DeckRevision;
        if (_revision == revision)
        {
            if (redraw)
            {
                rebuild();
            }

            return;
        }

        if (_loading == revision)
        {
            return;
        }

        _loading = revision;
        Invalidate();
        _games = null;
        try
        {
            await _load.RunAsync(background, history.WithDecks, games =>
            {
                if (history.DeckRevision == revision)
                {
                    _revision = revision;
                    SetGames(games);
                    rebuild();
                }
            }).ConfigureAwait(true);
        }
        finally
        {
            if (_loading == revision)
            {
                _loading = null;
            }
        }
    }

    public Task BuildAsync(BackgroundWork background, string? format, StatsPeriod period, Action<Result> apply)
    {
        var games = _games ?? [];
        var previous = _catalog;
        _table = (format, period);
        return _build.RunAsync(background, token => Build(games, previous, format, period, token), data =>
        {
            _catalog = data.Catalog;
            apply(data);
        });
    }

    private Result Build(IReadOnlyList<GameRecord> games, Catalog? previous, string? format, StatsPeriod period, CancellationToken token)
    {
        if (previous is null)
        {
            var versions = DeckFamilies.Versions(games);
            token.ThrowIfCancellationRequested();
            previous = new Catalog(DeckFamilies.Build(versions, history.DeckFamilies()), null);
        }

        if (format is null)
        {
            return new Result(previous, [], [], false);
        }

        token.ThrowIfCancellationRequested();
        if (previous.Suggestions is null)
        {
            previous = previous with { Suggestions = DeckFamilies.Suggest(previous.Families, history.DismissedDeckPairs()) };
        }

        token.ThrowIfCancellationRequested();
        var all = ConstructedPage.Decks(previous.Families, format);
        var shown = all;
        // The families already exclude abandoned games. Keep the same instances for the period intersection.
        if (StatsFilter.Start(period, DateTime.Now) is { } start)
        {
            var played = new HashSet<GameRecord>(games.Where(g => g.StartedAt >= start), ReferenceEqualityComparer.Instance);
            shown = DeckFamilies.In(all, played);
        }

        return new Result(previous, shown, ConstructedPage.Suggestions(previous.Suggestions, format), all.Count > 0);
    }
}
