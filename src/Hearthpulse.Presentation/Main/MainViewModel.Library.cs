#if HEARTHPULSE_WPF
using Hearthpulse.App.Main.Home;
using Hearthpulse.App.Main.Match;
using Hearthpulse.App.Overlay;
#else
using Hearthpulse.UI.Main.Home;
using Hearthpulse.UI.Main.Match;
using Hearthpulse.UI.Overlay;
#endif
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Constructed;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Memory;
using Hearthpulse.Core.Replay;
using Hearthpulse.Core.Stats;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main;
#else
namespace Hearthpulse.UI.Main;
#endif

/// <summary>
/// The History page as the replay library (<c>docs/replay-library.md</c>): the cards of each tab, the star, Share, import
/// and delete, and opening a card's match page (a History game, or a file without a row).
/// </summary>
public sealed partial class MainViewModel
{
    private ReplayLibraryViewModel? _library;
    private IReadOnlyList<GameRecord> _libraryGames = [];
    private string _libraryFilter = "All";
    private int _libraryLoad;
    private Task _libraryTask = Task.CompletedTask;
    private Task _libraryAction = Task.CompletedTask;

    public ReplayLibraryViewModel Library => _library ??= new ReplayLibraryViewModel(this, LibraryFiles);

    /// <summary>The library's folders (from the constructor's data folder); tests give their own.</summary>
    internal ReplayLibrary LibraryFiles { get; init; }

    /// <summary>Replays uploaded to the site, by file name (plan 2.2).</summary>
    internal ReplayUploads LibraryUploads { get; init; }

    // A shelf can open before the first history read. Invalidate its confirmation and outstanding read
    // synchronously, before the new mode waits for history.
    private void InvalidateLibraryFilter()
    {
        ++_libraryLoad;
        _library?.BeginLoading();
    }

    /// <summary>History's games for the current filter (from <c>ApplyHistoryFilter</c>): the library shows its tab again.</summary>
    private void ShowLibrary(IReadOnlyList<GameRecord> games)
    {
        _libraryGames = games;
        if (_libraryFilter != HistoryFilter)
        {
            _libraryFilter = HistoryFilter;
            Library.ClearStatus();
        }

        ShowLibraryTab();
    }

    /// <summary>Builds the cards of the open tab: Recent at once from the History rows (their headers follow), Saved and Imported from their folders.</summary>
    internal void ShowLibraryTab(string? select = null)
    {
        var load = ++_libraryLoad;
        var library = Library;
        library.Refresh();
        if (library.IsRecent)
        {
            var cards = _libraryGames.Select(g => LibraryCardOf(g, ReplayShelf.Recent, g.Replay, g.Key)).ToList();
            library.SetCards(cards);
            _libraryTask = FillRecentAsync(load, cards);
            _libraryTask.Forget("Library headers");
        }
        else
        {
            library.BeginLoading();
            _libraryTask = LoadShelfAsync(load, library.IsSaved ? ReplayShelf.Saved : ReplayShelf.Imported, select);
            _libraryTask.Forget("Library folder");
        }
    }

    /// <summary>
    /// What the Recent cards show beyond their rows, off the UI thread: the cards played, which the list's columns leave
    /// out, then the files' headers (whether a file is left, a board the row does not hold) and the stars.
    /// </summary>
    private async Task FillRecentAsync(int load, IReadOnlyList<LibraryCard> cards)
    {
        var files = LibraryFiles;
        var uploads = LibraryUploads;
        var cardDb = _cards;
        var played = await Task.Run(() => PlayedTables(cards.Where(c => c.IsConstructed).Select(c => c.Game).OfType<GameRecord>().ToList(), cardDb)).ConfigureAwait(true);
        if (load != _libraryLoad)
        {
            return;
        }

        foreach (var card in cards)
        {
            if (card.HistoryKey is { } key && played.TryGetValue(key, out var table))
            {
                card.SetTable(() => table);
            }
        }

        var read = await Task.Run(() =>
        {
            var saved = files.SavedNames();
            var headers = cards.Select(c => c.FileName is { } name
                ? files.Header(ReplayShelf.Recent, name) ?? (saved.Contains(name) ? files.Header(ReplayShelf.Saved, name) : null)
                : null).ToList();
            var fuller = cards.Select((c, i) => c is { IsBattlegrounds: true, Game: { } game } && HeaderBoardSaysMore(game, headers[i]?.Summary)).ToList();
            PruneBookmarks(files);
            uploads.All();
            return (Saved: saved, Headers: headers, Fuller: fuller, Imported: files.Imported.Names().Count);
        }).ConfigureAwait(true);
        if (load != _libraryLoad)
        {
            return;
        }

        var links = LibraryLinks();
        for (var i = 0; i < cards.Count; i++)
        {
            var card = cards[i];
            card.Starred = card.FileName is { } name && read.Saved.Contains(name);
            card.HasReplay = read.Headers[i] is not null;
            card.SiteUrl = SiteUrlOf(links, card);
            if (read.Fuller[i] || card is { IsBattlegrounds: true, Game.FinalBoard: null or "" })
            {
                SetBoard(card, read.Headers[i]?.Summary);
            }
        }

        Library.SavedCount = read.Saved.Count;
        Library.ImportedCount = read.Imported;
    }

    /// <summary>The played cards of Constructed games by their keys: only what a row shows is kept.</summary>
    private Dictionary<string, HomeTable> PlayedTables(IReadOnlyList<GameRecord> games, Core.Cards.CardDb cards) =>
        _history.WithCards(games).ToDictionary(g => g.Key, g => HomeTable.Of(g, cards), StringComparer.Ordinal);

    /// <summary>Rows of older games hold their minions without shields, taunts and the rest: the replay's header has them.</summary>
    private static bool HeaderBoardSaysMore(GameRecord game, ReplaySummary? summary) =>
        summary?.FinalBoard.Any(m => m.Keywords.Count > 0) == true && BattlegroundsStats.FinalBoard(game).All(m => m.Marks == 0);

    /// <summary>A board only the replay holds; without one the row says it was not saved.</summary>
    private void SetBoard(LibraryCard card, ReplaySummary? summary)
    {
        var cards = _cards;
        card.SetTable(() => HomeTable.OfBoard((summary?.FinalBoard ?? [])
            .Select(m => new BgBoardMinion(m.CardId, m.Attack, m.Health, m.Golden) { Marks = Core.Battlegrounds.MinionFaces.MarksOf(m.Keywords) }), cards));
    }

    private async Task LoadShelfAsync(int load, ReplayShelf shelf, string? select)
    {
        var files = LibraryFiles;
        var cardDb = _cards;
        var uploads = LibraryUploads;
        var read = await Task.Run(() =>
        {
            var saved = files.SavedNames();
            var names = shelf == ReplayShelf.Saved ? saved.ToList() : files.Imported.Names().ToList();
            // A file of these folders may have been put there by hand: its card shows only what the import filter keeps.
            var headers = names.Select(n => files.CheckedHeader(shelf, n, cardDb)).ToList();
            var owned = shelf == ReplayShelf.Saved ? _history.WithReplayFiles(names) : [];
            uploads.All();
            var played = PlayedTables(owned.Where(g => !g.IsBattlegrounds).ToList(), cardDb);
            return (Owned: owned, Played: played, Saved: saved, Names: names, Headers: headers, Imported: shelf == ReplayShelf.Imported ? names.Count : files.Imported.Names().Count);
        }).ConfigureAwait(true);
        if (load != _libraryLoad)
        {
            return;
        }

        var links = LibraryLinks();
        // Newest game first; a starred History game keeps its row (and opens by it).
        var rows = read.Owned.GroupBy(g => g.Replay!, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var cards = new List<LibraryCard>();
        LibraryCard? selected = null;
        for (var i = 0; i < read.Names.Count; i++)
        {
            var name = read.Names[i];
            var (header, readable) = read.Headers[i];
            if (!readable)
            {
                // Refused by the filter: shown so that it can be deleted (Imported) or unstarred (Saved), never as a game.
                var damaged = new LibraryCard(shelf, name, null, battlegrounds: false)
                {
                    Title = Loc.T("Library.Damaged"),
                    Caption = name,
                    SortKey = name,
                };
                damaged.HasReplay = shelf == ReplayShelf.Saved;
                damaged.Starred = read.Saved.Contains(name);
                cards.Add(damaged);
                continue;
            }

            var row = shelf == ReplayShelf.Saved ? rows.GetValueOrDefault(name) : null;
            var game = row ?? Core.Replay.MatchPage.RecordOf(header, name);
            if (!FilterMatch(game, HistoryFilter))
            {
                continue;
            }

            var card = LibraryCardOf(game, shelf, name, row?.Key);
            card.Starred = read.Saved.Contains(name);
            card.SiteUrl = SiteUrlOf(links, card);
            if (card.IsConstructed)
            {
                // A file's header does not list the cards played; its match page does.
                var table = row is not null && read.Played.TryGetValue(row.Key, out var played) ? played : HomeTable.Empty with { Missing = Loc.T("Library.CardsInMatch") };
                card.SetTable(() => table);
            }
            else if (row is not { FinalBoard.Length: > 0 } || HeaderBoardSaysMore(row, header?.Summary))
            {
                SetBoard(card, header?.Summary);
            }

            cards.Add(card);
            if (name == select)
            {
                selected = card;
            }
        }

        cards.Sort((a, b) => string.CompareOrdinal(b.SortKey, a.SortKey));
        Library.SavedCount = read.Saved.Count;
        Library.ImportedCount = read.Imported;
        Library.SetCards(cards, selected);
    }

    /// <summary>A card from a History row or a file's game.</summary>
    private LibraryCard LibraryCardOf(GameRecord g, ReplayShelf shelf, string? fileName, string? historyKey)
    {
        var cards = _cards;
        var dated = g.StartedAt != DateTime.MinValue;
        var at = GameWords.Local(g.StartedAt);
        var place = GameWords.PlaceOf(g);
        var title = GameWords.NameOf(g, cards);
        var opponentClass = OverlayViewModel.ClassName(g.OpponentClass);
        var archetype = g.OpponentArchetype is { Length: > 0 } saved ? ArchetypeNames.DisplaySaved(saved) : string.Empty;
        var card = new LibraryCard(shelf, fileName, historyKey, g.IsBattlegrounds)
        {
            HeroCardId = HeroOf(g),
            Title = title,
            Caption = GameWords.Join(LibraryFacts(g, title, archetype.Length > 0 ? archetype : opponentClass)),
            ModeText = ModeOf(g),
            OpponentHeroCardId = g.IsBattlegrounds ? string.Empty
                : g.OpponentHeroCardId is { Length: > 0 } hero ? hero : DeckString.ClassHero(g.OpponentClass) ?? string.Empty,
            Opponent = !g.IsBattlegrounds && opponentClass.Length > 0 ? Loc.F("Main.Game.Vs", opponentClass) : string.Empty,
            OpponentTip = g.IsBattlegrounds ? string.Empty : OpponentTip(g, opponentClass),
            OpponentArchetype = g.IsBattlegrounds ? string.Empty : archetype,
            Place = place > 0 ? place.ToString(System.Globalization.CultureInfo.CurrentCulture) : string.Empty,
            Result = place > 0 ? Ordinal(place) : ResultText(g.Result),
            ResultKey = GameWords.ResultKeyOf(g),
            Rating = ChangeText(g.RatingDelta),
            RatingValue = g.RatingDelta ?? 0,
            When = dated ? When(g.StartedAt) : string.Empty,
            Time = dated ? at.ToString("HH:mm", System.Globalization.CultureInfo.CurrentCulture) : string.Empty,
            Date = dated ? at.Date : null,
            SortKey = SortKeyOf(g, fileName),
            Record = g,
            Game = historyKey is null ? null : g,
            Profile = ProfileOf(historyKey, g),
        };
        if (g is { IsBattlegrounds: true, FinalBoard.Length: > 0 })
        {
            card.SetTable(() => HomeTable.Of(g, cards));
        }

        return card;
    }

    /// <summary>
    /// The class where the deck's name does not say it, the mode (not for solo Battlegrounds), the format, the opponent,
    /// the turns, the tavern tier, the length, the rank last: what a narrow row cuts first is on the match page.
    /// </summary>
    private static IEnumerable<string> LibraryFacts(GameRecord g, string title, string opponent)
    {
        var playerClass = OverlayViewModel.ClassName(g.PlayerClass);
        if (!g.IsBattlegrounds && playerClass.Length > 0 && !RowText.NameHasClass(title, playerClass))
        {
            yield return playerClass;
        }

        if (g.Mode != "Battlegrounds")
        {
            yield return ModeOf(g);
        }

        // Only where the player picked a format: the log calls an Arena game Wild, which says nothing there.
        if (StatsFilter.HasFormat(g) && g.Format is { Length: > 0 } format && Loc.Or("Match.Format." + format, string.Empty) is { Length: > 0 } picked)
        {
            yield return picked;
        }

        if (!g.IsBattlegrounds && opponent.Length > 0)
        {
            yield return Loc.F("Main.Game.Vs", opponent);
        }

        if (g.Turns > 0)
        {
            yield return Loc.P("Main.Game.Turns", g.Turns);
        }

        if (g is { IsBattlegrounds: true, TavernTier: > 0 })
        {
            yield return Loc.F("Match.Bg.Card.Tier", g.TavernTier);
        }

        foreach (var length in GameWords.LengthOf(g))
        {
            yield return length;
        }

        if (!g.IsBattlegrounds && RankInfo.Localize(g.Rank) is { Length: > 0 } rank)
        {
            yield return rank;
        }
    }

    /// <summary>A History game's profile marker (only a History row was ever sent: a file's game has none).</summary>
    private ProfileMarker? ProfileOf(string? historyKey, GameRecord g) =>
        historyKey is null || _uploader is not { } uploader ? null : ProfileMarker.Of(uploader.SyncOf(g), uploader.Active);

    /// <summary>Re-reads the shown cards' profile markers: a game was sent, sending was turned on or off, the account changed.</summary>
    private void RefreshProfileMarkers()
    {
        foreach (var card in _library?.Cards ?? [])
        {
            if (card.Game is { } game)
            {
                card.Profile = ProfileOf(card.HistoryKey, game);
            }
        }

        RefreshMatchProfile();
    }

    /// <summary>The open History game's profile marker in the match header; none for a file without a History row.</summary>
    private void RefreshMatchProfile()
    {
        if (_matchPage is null)
        {
            return;
        }

        _matchPage.HeaderProfile = _uploader is not null && MatchOpen && _openMatchKey is { } key && !key.StartsWith(Core.Replay.MatchPage.FileKeyPrefix, StringComparison.Ordinal)
            && _history.Game(key) is { } game
                ? ProfileOf(key, game)
                : null;
    }

    private static string SortKeyOf(GameRecord g, string? fileName) =>
        g.StartedAt != DateTime.MinValue ? g.StartedAt.ToString("yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture) : fileName ?? string.Empty;

    /// <summary>A keyword as the match page names it; Venomous has its own Battlegrounds string.</summary>
    internal static string Keyword(string keyword) =>
        keyword == "ELUSIVE" ? Loc.T("Pool.Mechanic.ELUSIVE") : keyword == "VENOMOUS" ? Loc.T("Match.Bg.Keyword.Venomous") : Loc.Or("Match.Keyword." + keyword, keyword);

    /// <summary>Opens a card's match page: by its History row when it has one, else from its file. True when the page opened.</summary>
    internal Task<bool> OpenLibraryCard(LibraryCard card) =>
        card.HistoryKey is { } key ? OpenMatchPageAsync(key)
        : card.FileName is { } name ? LoadMatchAsync(LibraryFileKey(card.Shelf, name), keepPosition: false)
        : Task.FromResult(false);

    /// <summary>The key of a file opened without a History row: its shelf and name.</summary>
    private static string LibraryFileKey(ReplayShelf shelf, string name) => $"{Core.Replay.MatchPage.FileKeyPrefix}{shelf}/{name}";

    /// <summary>Builds the match page for a key: a History game (its file, else its starred copy) or a library file.</summary>
    private Core.Replay.MatchPage? LoadMatch(string key, Core.Cards.CardDb cards, IReadOnlyDictionary<string, ConstructedMeta> metas)
    {
        ConstructedMeta? MetaOf(GameRecord game) =>
            ConstructedMeta.FormatKeyOf(game.Format) is { } format && metas.TryGetValue(format, out var meta) ? meta : null;

        if (key.StartsWith(Core.Replay.MatchPage.FileKeyPrefix, StringComparison.Ordinal))
        {
            var rest = key[Core.Replay.MatchPage.FileKeyPrefix.Length..];
            var slash = rest.IndexOf('/', StringComparison.Ordinal);
            if (slash < 0 || !Enum.TryParse<ReplayShelf>(rest[..slash], out var shelf))
            {
                return null;
            }

            // Saved and Imported files are opened through the import filter (MatchPage.LoadFile).
            var name = rest[(slash + 1)..];
            return Core.Replay.MatchPage.LoadFile(LibraryFiles.Load(shelf, name), name, cards, MetaOf, ArchetypeNames);
        }

        return _history.Game(key) is { } game
            ? Core.Replay.MatchPage.Load(game, LibraryFiles.Load(ReplayShelf.Recent, game.Replay), cards, MetaOf(game), ArchetypeNames)
            : null;
    }

    internal void ToggleLibraryStar(LibraryCard card, string name)
    {
        if (!card.Starred)
        {
            if (LibraryFiles.Star(card.Shelf, name))
            {
                card.Starred = true;
                Library.SavedCount++;
            }
            else
            {
                Library.Failed(Loc.T("Library.Star.Failed"));
            }
        }
        else if (LibraryFiles.IsLastCopy(name))
        {
            ReplayLibraryViewModel.Ask(card, Loc.T("Library.Star.ConfirmLast"), Loc.T("Library.ConfirmYes"), () => Unstar(card, name));
        }
        else
        {
            Unstar(card, name);
        }
    }

    private void Unstar(LibraryCard card, string name)
    {
        var last = LibraryFiles.IsLastCopy(name);
        if (!LibraryFiles.Unstar(name))
        {
            return;
        }

        card.Starred = false;
        card.HasReplay = !last;
        if (last)
        {
            ForgetBookmarks(name);
        }
        Library.SavedCount = Math.Max(0, Library.SavedCount - 1);
        if (Library.IsSaved)
        {
            Library.Remove(card);
        }
    }

    internal void DeleteImported(LibraryCard card, string name)
    {
        if (LibraryFiles.DeleteImported(name))
        {
            ForgetBookmarks(name);
            Library.Remove(card);
            Library.ImportedCount = Math.Max(0, Library.ImportedCount - 1);
        }
    }

    /// <summary>The replay's last file is gone: its bookmarks go too (off the UI thread).</summary>
    private void ForgetBookmarks(string name)
    {
        var history = _history;
        Task.Run(() => history.RemoveBookmarks(name)).Forget("Replay bookmarks");
    }

    /// <summary>
    /// Bookmarks of replays with no file left on any shelf (History's trim, a file deleted by hand) are taken off; on
    /// the pool thread while the library loads.
    /// </summary>
    private void PruneBookmarks(ReplayLibrary files)
    {
        try
        {
            foreach (var name in _history.BookmarkedReplays()
                .Where(n => !files.Recent.Contains(n) && !files.Saved.Contains(n) && !files.Imported.Contains(n)))
            {
                _history.RemoveBookmarks(name);
            }
        }
        catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or System.IO.IOException or UnauthorizedAccessException)
        {
            Diag.Error("Tidying replay bookmarks failed", ex);
        }
    }

    internal void ImportLibraryFile(string path)
    {
        _libraryAction = ImportAsync(path);
        _libraryAction.Forget("Replay import");
    }

    /// <summary>Ends when the library's last load, import and share have (tests wait on it).</summary>
    internal async Task LibraryIdleAsync()
    {
        while (true)
        {
            var (load, action, batch) = (_libraryTask, _libraryAction, _batchTask);
            await Task.WhenAll(load, action, batch).ConfigureAwait(true);
            if (load == _libraryTask && action == _libraryAction && batch == _batchTask)
            {
                return;
            }
        }
    }

    private async Task ImportAsync(string path)
    {
        var cards = _cards;
        var files = LibraryFiles;
        ReplayImportResult result;
        try
        {
            result = await Task.Run(() => files.Import(path, cards)).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            // Anything the import did not expect: the player gets "could not be read", the log the reason.
            Diag.Error("Replay import failed", ex);
            result = ReplayImportResult.Refused(ReplayImportError.Unreadable);
        }

        Library.ImportFinished();
        if (!result.Ok)
        {
            Library.Failed(Loc.F("Library.ImportError", Loc.T("Library.ImportError." + result.Error)));
            return;
        }

        var text = result.Added.Count > 0
            ? result.FromLog ? Loc.P("Library.Imported.Log", result.Added.Count) : Loc.T("Library.Imported.One")
            : result.Already > 0 ? Loc.T("Library.Imported.Already") : Loc.T("Library.Imported.None");
        Library.ShowTab("Imported");
        ShowLibraryTab(select: result.Added.FirstOrDefault());
        Library.Succeeded(text);
    }

    /// <summary>
    /// Shows a History game's card selected (from a deck page): Recent tab, the game added on top when it is older than
    /// the cards listed. Null when there is no such game.
    /// </summary>
    public LibraryCard? SelectLibraryCard(string key)
    {
        if (!Library.IsRecent)
        {
            Library.ShowTab("Recent");
            ShowLibraryTab();
        }

        // The game sent here must show: the search is cleared first.
        Library.ResetSearch();
        var card = Library.AllCards.FirstOrDefault(c => c.HistoryKey == key);
        if (card is null && _history.Game(key) is { } game)
        {
            card = LibraryCardOf(game, ReplayShelf.Recent, game.Replay, game.Key);
            Library.SetCards([card, .. Library.AllCards]);
            FillRecentAsync(_libraryLoad, [card]).Forget("Library headers");
        }

        Library.Select(card);
        return card;
    }
}
