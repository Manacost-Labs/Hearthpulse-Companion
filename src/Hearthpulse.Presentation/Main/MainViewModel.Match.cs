#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;
using Hearthpulse.App.Main.Match;
#else
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Main.Match;
#endif
using Hearthpulse.Core;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main;
#else
namespace Hearthpulse.UI.Main;
#endif

/// <summary>The match page: a History game opened for its replay and details (<c>docs/match-replay.md</c>).</summary>
public sealed partial class MainViewModel
{
    private MatchViewModel? _matchPage;
    private bool _matchOpen;
    private int _matchLoad;
    private string? _openMatchKey;
    private RelayCommand? _openMatch;

    public MatchViewModel MatchPage => _matchPage ??= new MatchViewModel(this);

    /// <summary>True while the match page replaces the History list.</summary>
    public bool MatchOpen { get => _matchOpen; private set => Set(ref _matchOpen, value); }

    /// <summary>Opens the match page of a <see cref="GameRow"/> (or a game key).</summary>
    public RelayCommand OpenMatch => _openMatch ??= new RelayCommand(p =>
    {
        var key = p is GameRow row ? row.Key : p as string;
        if (!string.IsNullOrEmpty(key))
        {
            _ = OpenMatchPageAsync(key);
        }
    });

    /// <summary>Opens a game's match page by its key (also used by the UI render check). False when there is no such game.</summary>
    public Task<bool> OpenMatchPageAsync(string key) => LoadMatchAsync(key, keepPosition: false);

    private readonly LatestWork _neighbourLoad = new();
    private GameNeighbours? _neighbours;

    /// <summary>History order, +1 older and -1 newer. Keep the current tab if possible.</summary>
    public Task<bool> StepMatchAsync(int direction)
    {
        var game = direction > 0 ? _neighbours?.Older : direction < 0 ? _neighbours?.Newer : null;
        return game is null ? Task.FromResult(false) : LoadMatchAsync(game.Key, keepPosition: false, keepTab: true);
    }

    private Task RefreshMatchNeighboursAsync()
    {
        _neighbourLoad.Cancel();
        _neighbours = null;
        if (!MatchOpen || _openMatchKey is not { } key)
        {
            return Task.CompletedTask;
        }

        for (var i = 0; i < _historyGames.Count; i++)
        {
            if (_historyGames[i].Key == key)
            {
                ShowNeighbours(new GameNeighbours(
                    i + 1 < _historyGames.Count ? _historyGames[i + 1] : null,
                    i > 0 ? _historyGames[i - 1] : null, i + 1, _historyGames.Count));
                return Task.CompletedTask;
            }
        }

        MatchPage.SetNeighbours(null, null, string.Empty);
        return key.StartsWith(Core.Replay.MatchPage.FileKeyPrefix, StringComparison.Ordinal)
            ? Task.CompletedTask
            : _neighbourLoad.RunAsync(Background, token => _history.Neighbours(key, token), ShowNeighbours);
    }

    private void ShowNeighbours(GameNeighbours neighbours)
    {
        _neighbours = neighbours;
        string? Tip(GameRecord? game)
        {
            if (game is null)
            {
                return null;
            }

            var row = Row(game);
            return string.Join(GameRow.Separator, new[] { row.Hero, row.Result, row.When }.Where(s => s.Length > 0));
        }

        MatchPage.SetNeighbours(Tip(neighbours.Older), Tip(neighbours.Newer),
            neighbours.Total == 0 ? string.Empty : Loc.F("Match.View.Position", neighbours.Position, neighbours.Total));
    }

    /// <summary>The open match built again in the new language, at the step on screen.</summary>
    private void RebuildMatch()
    {
        if (MatchOpen && _openMatchKey is { } key)
        {
            LoadMatchAsync(key, keepPosition: true).Forget("Match page rebuild");
        }
    }

    /// <summary>
    /// The fights a History game kept (<see cref="Core.Replay.MatchFights.Load"/>; local files, read on a pool thread);
    /// tests give their own.
    /// </summary>
    internal Func<string, IReadOnlyList<Core.Replay.RoundFight>> LoadFights { get; init; } =
        static key => Core.Replay.MatchFights.Load(key, AppPaths.CombatCaptures);

    /// <summary>The game's saved fights; none when they cannot be read (the page opens without them).</summary>
    private IReadOnlyList<Core.Replay.RoundFight> SavedFights(string key)
    {
        try
        {
            return LoadFights(key);
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or System.IO.InvalidDataException or System.Text.Json.JsonException)
        {
            Diag.Error("Reading the game's saved fights failed", ex);
            return [];
        }
    }

    private async Task<bool> LoadMatchAsync(string key, bool keepPosition, bool keepTab = false)
    {
        var load = ++_matchLoad;
        _openMatchKey = key;
        if (!keepPosition)
        {
            MatchPage.BeginLoading();
        }

        if (!MatchOpen)
        {
            MatchPage.OpenedOn = _shownPage;
        }

        MatchOpen = true;
        var cards = _cards;
        // A copy for the pool thread: the loaded metas are added on this thread while the page builds.
        var metas = new Dictionary<string, Core.Constructed.ConstructedMeta>(_constructedMetas, StringComparer.Ordinal);
        Core.Replay.MatchPage? page;
        IReadOnlyList<Core.Replay.RoundFight> fights;
        try
        {
            await RefreshMatchNeighboursAsync().ConfigureAwait(true);
            if (load != _matchLoad)
            {
                return false;
            }

            // A History game's file, else its starred copy; or a library file without a History row (MainViewModel.Library.cs).
            // A History Battlegrounds game also brings the fights this machine kept of it, for the Rounds tab.
            (page, fights) = await Background.RunAsync(() =>
            {
                var built = LoadMatch(key, cards, metas);
                return (built, built is { IsBattlegrounds: true } && !key.StartsWith(Core.Replay.MatchPage.FileKeyPrefix, StringComparison.Ordinal)
                    ? SavedFights(key)
                    : []);
            }).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            Diag.Error("Opening the match page failed", ex);
            page = null;
            fights = [];
        }

        if (load != _matchLoad)
        {
            return false;
        }

        if (page is null)
        {
            CloseMatch();
            return false;
        }

        MatchPage.Show(page, keepPosition, keepTab);
        MatchPage.SetFights(fights, cards, Background);
        var (replay, card, built) = MatchReplayOf(key, page.Game);
        // The shelf can still be reading headers when the page has already loaded the recording.
        if (card is not null)
        {
            card.HasReplay = page.Missing is null;
        }

        MatchPage.SetReplay(page.Missing is null ? replay : null, card, _history);
        var (shelf3D, file3D) = Replay3DFileOf(key, replay);
        MatchPage.SetReplay3D(shelf3D, file3D);
        RefreshMatchProfile();
        if (built && card is { FileName: { } file })
        {
            await FillHeaderCardAsync(card, file).ConfigureAwait(true);
        }

        return true;
    }

    private async Task FillHeaderCardAsync(LibraryCard card, string file)
    {
        var files = LibraryFiles;
        var uploads = LibraryUploads;
        var starred = await Background.RunAsync(() =>
        {
            var saved = files.SavedNames().Contains(file);
            uploads.All();
            return saved;
        }).ConfigureAwait(true);
        card.Starred = starred;
        card.SiteUrl = SiteUrlOf(LibraryLinks(), card);
    }

    /// <summary>
    /// The opened game's replay file name (its bookmarks are kept by it) and its library card (the header's star and
    /// Share): a History game's file, or a Saved or Imported file opened without a History row.
    /// </summary>
    /// <returns>Built: the card was made here, not found among the library's.</returns>
    private (string? Replay, LibraryCard? Card, bool Built) MatchReplayOf(string key, Core.Data.GameRecord game)
    {
        if (key.StartsWith(Core.Replay.MatchPage.FileKeyPrefix, StringComparison.Ordinal))
        {
            var rest = key[Core.Replay.MatchPage.FileKeyPrefix.Length..];
            var slash = rest.IndexOf('/', StringComparison.Ordinal);
            if (slash < 0)
            {
                return (null, null, false);
            }

            var name = rest[(slash + 1)..];
            return (name, Library.AllCards.FirstOrDefault(c => c.FileName == name && c.HistoryKey is null && c.Shelf.ToString() == rest[..slash]), false);
        }

        if (game.Replay is not { Length: > 0 } replay)
        {
            return (null, null, false);
        }

        return Library.AllCards.FirstOrDefault(c => c.HistoryKey == key && c.FileName == replay) is { } card
            ? (replay, card, false)
            : (replay, LibraryCardOf(game, Core.Replay.ReplayShelf.Recent, replay, key), true);
    }

    /// <summary>While Back closes a game opened on another page than History: that page, where the window returns.</summary>
    public string? LeavingMatchFor { get; private set; }

    /// <summary>The match page's Back: to the page the game was opened on.</summary>
    internal void LeaveMatch()
    {
        LeavingMatchFor = MatchPage.OpenedOn is "Overview" or "Battlegrounds" ? MatchPage.OpenedOn : null;
        CloseMatch();
        LeavingMatchFor = null;
    }

    internal void CloseMatch()
    {
        _matchLoad++;
        _neighbourLoad.Cancel();
        _neighbours = null;
        _openMatchKey = null;
        MatchOpen = false;
        RefreshMatchProfile();
        _matchPage?.Clear();
        _matchPage?.SetNeighbours(null, null, string.Empty);
    }
}
