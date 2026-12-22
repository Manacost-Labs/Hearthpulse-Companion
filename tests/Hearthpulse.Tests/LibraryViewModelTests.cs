using Hearthpulse.Core;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Replay;
using Hearthpulse.UI.Main;
using Hearthpulse.UI.Main.Home;
using Hearthpulse.UI.Main.Match;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Tests;

/// <summary>
/// The History page as the replay library (shared view model, Avalonia build): cards from History rows and replay
/// headers, the star into Saved, import into Imported, delete with a question, the mode filter on every tab.
/// </summary>
public sealed class LibraryViewModelTests : IDisposable
{
    private readonly string _dir = TestDataFolder.Scratch("hp-library-vm");
    private readonly HistoryStore _history;
    private readonly ReplayLibrary _files;
    private readonly string _bgReplay;

    public LibraryViewModelTests()
    {
        Directory.CreateDirectory(_dir);
        _history = TestHistory.At(Path.Combine(_dir, "history.db"));
        _files = new ReplayLibrary(new ReplayStore(Path.Combine(_dir, "replays")), Path.Combine(_dir, "saved"), Path.Combine(_dir, "imported"));
        var start = new DateTime(2026, 10, 28, 12, 0, 0);
        _bgReplay = _files.Recent.Save("20261028090000|me#1|GT_BATTLEGROUNDS", ReplayFile.WriteBattlegrounds(
            new ReplayHeader
            {
                Summary = new ReplaySummary
                {
                    Mode = "Battlegrounds",
                    HeroCardId = "TB_BaconShop_HERO_50",
                    Placement = 2,
                    HeroPowers = ["TB_BaconShop_HP_061"],
                    Trinkets = ["BG30_MagicItem_544", "BG30_MagicItem_545", "BG30_MagicItem_546"],
                    FinalBoard = [new ReplayBgMinion("BG21_001", 5, 7, true, ["TAUNT", "DIVINE_SHIELD", "REBORN", "WINDFURY", "POISONOUS", "STEALTH"])],
                    FinalHand = ["BGS_004", "BGS_039", "BGS_061", "BG_CS2_065"],
                },
            },
            new BattlegroundsReplayData(), ["T 1 30"]))!;
        _history.Add(new GameRecord
        {
            Key = "20261028090000|me#1|GT_BATTLEGROUNDS",
            StartedAt = start,
            EndedAt = start.AddMinutes(18),
            Mode = "Battlegrounds",
            PlayerName = "Me#1234",
            HeroCardId = "TB_BaconShop_HERO_50",
            Placement = 2,
            Turns = 14,
            TavernTier = 6,
            RatingBefore = 6100,
            RatingAfter = 6132,
            Replay = _bgReplay,
        });
        _history.Add(new GameRecord
        {
            Key = "20261028100000|me#1|GT_RANKED",
            StartedAt = start.AddHours(1),
            EndedAt = start.AddHours(1).AddMinutes(7),
            Mode = "Ranked",
            PlayerName = "Me#1234",
            OpponentName = "Rival#4321",
            HeroCardId = "HERO_08",
            PlayerClass = "MAGE",
            OpponentHeroCardId = "HERO_01",
            OpponentClass = "WARRIOR",
            Result = "Win",
            Turns = 9,
        });
    }

    public void Dispose() => TestDataFolder.TryDelete(_dir);

    private async Task<MainViewModel> Open()
    {
        var vm = new MainViewModel(_history, new AppSettings(), TestDataFolder.App) { LibraryFiles = _files };
        await vm.RefreshAsync();
        await vm.LibraryIdleAsync();
        return vm;
    }

    private string ImportFile()
    {
        var path = Path.Combine(_dir, "shared.hpr");
        ReplayImportTests.Write(path, ReplayImportTests.Constructed());
        return path;
    }

    [Fact]
    public async Task History_keeps_the_saved_board_when_the_replay_is_gone()
    {
        var game = Hearthpulse.Core.Share.BoardShareScene.Game(duos: true, minions: 7);
        _history.Add(game);
        var vm = await Open();
        var card = Assert.Single(vm.Library.Cards, c => c.HistoryKey == game.Key);

        Assert.True(card.NoReplay);
        Assert.Equal(7, card.Table.Minions.Count);
        var first = card.Table.Minions[0];
        Assert.Equal((46, 52), (first.Face.Attack, first.Face.Health));
        Assert.True(first.Face.Has(FaceMarks.Taunt | FaceMarks.DivineShield));
        Assert.Contains("46/52", first.Tip, StringComparison.Ordinal);
        Assert.True(card.Table.Minions[5].Face.Golden);
        Assert.True(card.Table.Minions[5].Face.Has(FaceMarks.Venomous));
    }

    [Fact]
    public async Task Recent_cards_come_from_history_with_the_board_from_the_replay_header()
    {
        var vm = await Open();

        Assert.True(vm.Library.IsRecent);
        Assert.Equal(2, vm.Library.Cards.Count);
        var bg = vm.Library.Cards.Single(c => c.IsBattlegrounds);
        Assert.Equal("20261028090000|me#1|GT_BATTLEGROUNDS", bg.HistoryKey);
        Assert.True(bg.HasReplay);
        Assert.False(bg.Starred);
        var minion = Assert.Single(bg.Table.Minions);
        Assert.Equal((5, 7, true), (minion.Face.Attack, minion.Face.Health, minion.Face.Golden));
        Assert.Equal(
            FaceMarks.Taunt | FaceMarks.DivineShield | FaceMarks.Reborn | FaceMarks.Windfury | FaceMarks.Poisonous | FaceMarks.Stealth,
            minion.Face.Marks);
        Assert.Equal("+32", bg.Rating);
        Assert.Equal(("2", string.Empty, true), (bg.Place, bg.ResultGlyph, bg.Won));
        Assert.Equal($"{bg.Caption}, {bg.Time}", bg.CaptionNarrow);

        // A game without a replay file: the card opens, but there is nothing to star or share.
        var ranked = vm.Library.Cards.Single(c => !c.IsBattlegrounds);
        Assert.False(ranked.HasReplay);
        Assert.True(ranked.NoReplay);
        Assert.Equal("HERO_01", ranked.OpponentHeroCardId);
        Assert.Contains("Rival", ranked.OpponentTip, StringComparison.Ordinal);
        Assert.DoesNotContain("#4321", ranked.OpponentTip, StringComparison.Ordinal);
        Assert.DoesNotContain("Rival", ranked.Opponent + ranked.Caption + ranked.Title, StringComparison.Ordinal);
        Assert.Equal(Loc.F("Main.Game.Vs", Hearthpulse.UI.Overlay.OverlayViewModel.ClassName("WARRIOR")), ranked.Opponent);
        // No place: a check, a cross or a dash on the plate instead.
        Assert.Equal((string.Empty, "\U000F012C"), (ranked.Place, ranked.ResultGlyph));
        Assert.Contains(ranked.Opponent, ranked.Caption.Replace('\u00A0', ' '), StringComparison.Ordinal);
    }

    /// <summary>A row of an older game holds its minions without their marks; the replay's header has them.</summary>
    [Fact]
    public async Task The_replays_board_brings_the_marks_an_older_row_does_not_hold()
    {
        var game = new DateTime(2026, 10, 28, 12, 30, 0);
        _history.Add(new GameRecord
        {
            Key = "20261028123000|me#1|GT_BATTLEGROUNDS",
            StartedAt = game,
            EndedAt = game.AddMinutes(18),
            Mode = "Battlegrounds",
            PlayerName = "Me#1234",
            HeroCardId = "TB_BaconShop_HERO_50",
            Placement = 2,
            Replay = _bgReplay,
            FinalBoard = """[{"id":"BG21_001","atk":5,"hp":7,"gold":true}]""",
        });

        var vm = await Open();
        var card = vm.Library.Cards.Single(c => c.HistoryKey == "20261028123000|me#1|GT_BATTLEGROUNDS");

        Assert.Contains(TokenPart.ShieldBubble, TokenGeometry.PartsOf(Assert.Single(card.Table.Minions).Face));

        vm.Library.ToggleStar.Execute(card);
        vm.Library.SetTab.Execute("Saved");
        await vm.LibraryIdleAsync();
        var saved = Assert.Single(vm.Library.Cards);
        Assert.Equal(card.HistoryKey, saved.HistoryKey);
        Assert.Contains(TokenPart.ShieldBubble, TokenGeometry.PartsOf(Assert.Single(saved.Table.Minions).Face));
    }

    /// <summary>
    /// A plain Battlegrounds card's caption is the turns, the tier and the length (the board and the place say the mode),
    /// and the search still finds the card by its mode.
    /// </summary>
    [Fact]
    public async Task A_battlegrounds_caption_leaves_out_the_mode_and_the_search_still_finds_it()
    {
        var vm = await Open();
        var bg = vm.Library.Cards.Single(c => c.IsBattlegrounds);

        Assert.Equal(string.Join(", ", Loc.P("Main.Game.Turns", 14), Loc.F("Match.Bg.Card.Tier", 6), Loc.F("Library.Minutes", 18)).Replace('\u00A0', ' '), bg.Caption.Replace('\u00A0', ' '));
        vm.Library.Search = Loc.T("Main.Mode.Battlegrounds");
        Assert.Same(bg, Assert.Single(vm.Library.Cards));
    }

    /// <summary>
    /// A Constructed caption ends with the rank, so a caption too long for its row loses the rank before the turns; the
    /// search still finds the card by its rank.
    /// </summary>
    [Fact]
    public async Task A_constructed_caption_puts_the_turns_before_the_rank()
    {
        var start = new DateTime(2026, 10, 28, 15, 0, 0);
        _history.Add(new GameRecord
        {
            Key = "20261028150000|me#1|GT_RANKED",
            StartedAt = start,
            EndedAt = start.AddMinutes(9),
            Mode = "Ranked",
            PlayerName = "Me#1234",
            HeroCardId = "HERO_04",
            PlayerClass = "PALADIN",
            Rank = "Platinum 4",
            Result = "Loss",
            Turns = 12,
        });
        var vm = await Open();
        var card = vm.Library.Cards.Single(c => c.HistoryKey == "20261028150000|me#1|GT_RANKED");

        var turns = Loc.P("Main.Game.Turns", 12);
        var rank = Hearthpulse.Core.Memory.RankInfo.Localize("Platinum 4")!;
        var caption = card.Caption.Replace('\u00A0', ' ');
        Assert.EndsWith(", " + rank, caption, StringComparison.Ordinal);
        Assert.True(caption.IndexOf(turns, StringComparison.Ordinal) is > 0 and var at && at < caption.Length - rank.Length, caption);
        vm.Library.Search = rank;
        Assert.Same(card, Assert.Single(vm.Library.Cards));
    }

    /// <summary>
    /// G-2 in History: a deck named after its class ("Priest 2", what the client calls a deck nobody named) does not say
    /// the class twice under its name; another name keeps the class (Q6 of the release cleanup QA).
    /// </summary>
    [Fact]
    public async Task A_deck_named_after_its_class_leaves_the_class_out_of_its_caption()
    {
        var start = new DateTime(2026, 10, 28, 16, 0, 0);
        string Class(string id) => Hearthpulse.UI.Overlay.OverlayViewModel.ClassName(id);
        GameRecord Game(string key, int hour, string playerClass, string deck) => new()
        {
            Key = key, StartedAt = start.AddHours(hour), EndedAt = start.AddHours(hour).AddMinutes(8), Mode = "Ranked", PlayerName = "Me#1234",
            PlayerClass = playerClass, DeckName = deck, Result = "Win", Turns = 9,
        };
        _history.Add(Game("20261028160000|me#1|GT_RANKED", 0, "PRIEST", Class("PRIEST") + " 2"));
        _history.Add(Game("20261028170000|me#1|GT_RANKED", 1, "ROGUE", "Cycle Rogue"));
        var vm = await Open();

        var named = vm.Library.Cards.Single(c => c.HistoryKey == "20261028160000|me#1|GT_RANKED");
        Assert.DoesNotContain(Class("PRIEST"), named.Caption.Split(", "));
        var other = vm.Library.Cards.Single(c => c.HistoryKey == "20261028170000|me#1|GT_RANKED");
        Assert.StartsWith(Class("ROGUE") + ", ", other.Caption, StringComparison.Ordinal);
    }

    /// <summary>A list of hundreds shows a dozen: a row's table is made when the row first asks for it, once.</summary>
    [Fact]
    public void A_table_is_made_when_its_row_is_shown()
    {
        var card = new LibraryCard(ReplayShelf.Recent, "a.hpr", "key", battlegrounds: true) { Title = "Hero" };
        Assert.Same(HomeTable.Empty, card.Table);
        var raised = new List<string?>();
        card.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        var made = 0;

        card.SetTable(() =>
        {
            made++;
            return new HomeTable([], [], string.Empty, "Not saved");
        });

        Assert.Equal((0, true), (made, raised.Contains(nameof(LibraryCard.Table))));
        Assert.Equal("Not saved", card.Table.Missing);
        Assert.Same(card.Table, card.Table);
        Assert.Equal(1, made);
    }

    /// <summary>
    /// The list's columns leave the played cards out: they are read after the rows are up, six of them in the order they
    /// were first played. A game that kept none says so.
    /// </summary>
    [Fact]
    public async Task A_constructed_row_shows_the_cards_the_player_played()
    {
        var start = new DateTime(2026, 10, 28, 15, 0, 0);
        _history.Add(new GameRecord
        {
            Key = "20261028150000|me#1|GT_RANKED", StartedAt = start, EndedAt = start.AddMinutes(9), Mode = "Ranked", PlayerName = "Me#1234", PlayerClass = "MAGE",
            Result = "Win", Turns = 9, CardsPlayed = GameCards.TurnsJson([.. Enumerable.Range(1, 8).Select(i => new CardTurn($"T{i}", i))]),
        });
        var cards = Core.Cards.CardDb.Parse("enUS", new MemoryStream(System.Text.Encoding.UTF8.GetBytes("[" + string.Join(',', Enumerable.Range(1, 8).Select(i => $$"""{"id":"T{{i}}","dbfId":{{i}},"name":"Card {{i}}","cost":{{i}},"type":"SPELL","set":"CORE","collectible":true}""")) + "]")));
        var vm = new MainViewModel(_history, new AppSettings(), TestDataFolder.App) { LibraryFiles = _files };
        vm.SetCards(cards);
        await vm.RefreshAsync();
        await vm.LibraryIdleAsync();

        var table = vm.Library.Cards.Single(c => c.HistoryKey == "20261028150000|me#1|GT_RANKED").Table;
        Assert.Equal(["Card 1", "Card 2", "Card 3", "Card 4", "Card 5", "Card 6"], table.Cards.Select(c => c.Name));
        Assert.Equal("+2", table.More);
        var without = vm.Library.Cards.Single(c => c.HistoryKey == "20261028100000|me#1|GT_RANKED").Table;
        Assert.Equal((false, Loc.T("Main.Home.NoCards")), (without.HasCards, without.Missing));
    }

    /// <summary>The first listed game of a day carries its heading, which counts the games the list shows, not the day's all.</summary>
    [Fact]
    public async Task A_days_heading_stands_on_its_first_listed_game()
    {
        var earlier = new DateTime(2026, 10, 27, 20, 0, 0);
        _history.Add(new GameRecord
        {
            Key = "20261027200000|me#1|GT_RANKED", StartedAt = earlier, EndedAt = earlier.AddMinutes(9), Mode = "Ranked", PlayerName = "Me#1234", PlayerClass = "MAGE", Result = "Loss", Turns = 9,
        });
        var vm = await Open();

        Assert.Equal([true, false, true], vm.Library.Cards.Select(c => c.HasDay));
        var day = vm.Library.Cards[0].Day!;
        Assert.Equal(GameWords.DayTitle(new DateTime(2026, 10, 28), DateTime.Today), day.Title);
        Assert.Equal(string.Join(", ", Loc.P("Stats.Games", 2), "1–0", Loc.F("Main.Home.Day.AvgPlace", 2.0)), day.Summary);

        // Only the older game of the day passes: the heading comes down to it, about it alone.
        vm.Library.Search = Loc.T("Main.Mode.Battlegrounds");
        var bg = Assert.Single(vm.Library.Cards);
        Assert.Equal((day.Title, string.Join(", ", Loc.P("Stats.Games", 1), Loc.F("Main.Home.Day.AvgPlace", 2.0))), (bg.Day!.Title, bg.Day.Summary));

        // The search looks in the heading too.
        vm.Library.Search = GameWords.DayTitle(earlier.Date, DateTime.Today);
        Assert.Equal("20261027200000|me#1|GT_RANKED", Assert.Single(vm.Library.Cards).HistoryKey);
    }

    [Fact]
    public async Task The_star_copies_into_saved_and_the_last_copy_asks_before_it_goes()
    {
        var vm = await Open();
        var bg = vm.Library.Cards.Single(c => c.IsBattlegrounds);

        vm.Library.ToggleStar.Execute(bg);

        Assert.True(bg.Starred);
        Assert.Equal(1, vm.Library.SavedCount);
        Assert.True(_files.Saved.Contains(_bgReplay));

        vm.Library.SetTab.Execute("Saved");
        await vm.LibraryIdleAsync();
        var saved = Assert.Single(vm.Library.Cards);
        Assert.Equal(bg.HistoryKey, saved.HistoryKey);

        // The History file is trimmed away: the starred copy is the last one, so taking the star off asks first.
        _files.Recent.Delete(_bgReplay);
        vm.Library.ToggleStar.Execute(saved);
        Assert.True(saved.Confirming);
        Assert.Equal(Loc.T("Library.Star.ConfirmLast"), saved.ConfirmText);
        Assert.True(_files.Saved.Contains(_bgReplay));

        vm.Library.Confirm.Execute(saved);

        Assert.False(saved.Confirming);
        Assert.False(_files.Saved.Contains(_bgReplay));
        Assert.Empty(vm.Library.Cards);
        Assert.Equal(0, vm.Library.SavedCount);
    }

    [Fact]
    public async Task A_trimmed_history_game_opens_from_its_starred_copy()
    {
        var vm = await Open();
        var bg = vm.Library.Cards.Single(c => c.IsBattlegrounds);
        vm.Library.ToggleStar.Execute(bg);
        _files.Recent.Delete(_bgReplay);

        Assert.True(await vm.OpenLibraryCard(bg));

        Assert.True(vm.MatchOpen);
        Assert.Equal(string.Empty, vm.MatchPage.Missing);
    }

    /// <summary>A game recorded without the player's BattleTag opens with "You" at its header's own side, not a blank.</summary>
    [Fact]
    public async Task A_game_without_the_players_name_opens_with_You()
    {
        var start = new DateTime(2026, 10, 28, 17, 0, 0);
        _history.Add(new GameRecord
        {
            Key = "20261028170000||GT_RANKED", StartedAt = start, EndedAt = start.AddMinutes(8), Mode = "Ranked", PlayerClass = "MAGE", Result = "Win", Turns = 9,
        });
        var vm = await Open();

        Assert.True(await vm.OpenLibraryCard(vm.Library.Cards.Single(c => c.HistoryKey == "20261028170000||GT_RANKED")));

        Assert.Equal(Loc.T("Match.You"), vm.MatchPage.Header!.Local.Name);
    }

    [Fact]
    public async Task An_import_lands_in_imported_selected_with_a_status()
    {
        var vm = await Open();

        vm.Library.ImportPath(ImportFile());
        await vm.LibraryIdleAsync();

        Assert.True(vm.Library.IsImported);
        var card = Assert.Single(vm.Library.Cards);
        Assert.Same(card, vm.Library.SelectedCard);
        Assert.Null(card.HistoryKey);
        Assert.True(card.CanDelete);
        Assert.Equal(Loc.T("Library.Imported.One"), vm.Library.Status);
        Assert.Equal("Win", vm.Library.StatusKey);
        Assert.Equal(1, vm.Library.ImportedCount);
        // Not in History and not in the stats.
        Assert.Equal(2, _history.GameCount());

        // The imported game opens from its file, with "You" and "Opponent" for names.
        Assert.True(await vm.OpenLibraryCard(card));
        Assert.Equal(string.Empty, vm.MatchPage.Missing);
        Assert.Equal(Loc.T("Match.You"), vm.MatchPage.Header!.Local.Name);

        vm.CloseMatch();
        vm.Library.ImportPath(ImportFile());
        await vm.LibraryIdleAsync();
        Assert.Equal(Loc.T("Library.Imported.Already"), vm.Library.Status);
        Assert.Single(vm.Library.Cards);
    }

    [Fact]
    public async Task A_refused_import_says_why_and_keeps_nothing()
    {
        var vm = await Open();
        var path = Path.Combine(_dir, "bad.hpr");
        ReplayImportTests.Write(path, "HPR4\n{\"kind\":\"constructed\"}\nE 1 L PLAY 1 http://evil MINION\n");

        vm.Library.ImportPath(path);
        await vm.LibraryIdleAsync();

        Assert.Equal(Loc.F("Library.ImportError", Loc.T("Library.ImportError.Damaged")), vm.Library.Status);
        Assert.Equal("Loss", vm.Library.StatusKey);
        Assert.True(vm.Library.CanImport);
        Assert.True(vm.Library.IsRecent);
        Assert.Empty(_files.Imported.Names());

        await vm.Library.PasteAsync(null);
        Assert.Equal(Loc.F("Library.ImportError", Loc.T("Library.ImportError.Clipboard")), vm.Library.Status);

        // The next tab clears the status.
        vm.Library.SetTab.Execute("Saved");
        Assert.Equal(string.Empty, vm.Library.Status);
    }

    [Fact]
    public async Task Deleting_an_imported_game_asks_and_the_mode_filter_applies_to_imported()
    {
        var vm = await Open();
        vm.Library.ImportPath(ImportFile());
        await vm.LibraryIdleAsync();
        var card = Assert.Single(vm.Library.Cards);

        vm.SetHistoryFilter.Execute("Battlegrounds");
        await vm.LibraryIdleAsync();
        Assert.Empty(vm.Library.Cards);
        Assert.Equal(Loc.T("Library.Empty.Filter"), vm.Library.EmptyText);

        vm.SetHistoryFilter.Execute("All");
        await vm.LibraryIdleAsync();
        card = Assert.Single(vm.Library.Cards);
        vm.Library.Delete.Execute(card);
        Assert.Equal(Loc.T("Library.ConfirmDelete"), card.ConfirmText);
        vm.Library.Cancel.Execute(card);
        Assert.False(card.Confirming);
        Assert.Single(_files.Imported.Names());

        vm.Library.Delete.Execute(card);
        vm.Library.Confirm.Execute(card);

        Assert.Empty(vm.Library.Cards);
        Assert.Empty(_files.Imported.Names());
        Assert.Equal(Loc.T("Library.Empty.Imported"), vm.Library.EmptyText);
    }

    [Fact]
    public async Task Share_makes_the_neutral_copy_and_asks_the_view_for_the_clipboard()
    {
        var vm = await Open();
        string? shared = null;
        vm.Library.ShareFileRequested += path => shared = path;
        var bg = vm.Library.Cards.Single(c => c.IsBattlegrounds);

        vm.Library.Share.Execute(bg);
        await vm.LibraryIdleAsync();

        Assert.NotNull(shared);
        Assert.StartsWith("hearthpulse-replay-", Path.GetFileName(shared), StringComparison.Ordinal);
        Assert.EndsWith("-battlegrounds.hpr", shared, StringComparison.Ordinal);
        vm.Library.ShareDone(copied: true);
        Assert.Equal(Loc.T("Library.Shared"), vm.Library.Status);
        Assert.False(vm.Library.HasStatusFolder);
        vm.Library.ShareDone(copied: false);
        Assert.Equal(Loc.T("Main.Meta.ClipboardBusy"), vm.Library.Status);
    }

    [Fact]
    public async Task A_deck_page_link_selects_the_game_on_recent()
    {
        var vm = await Open();
        vm.Library.SetTab.Execute("Imported");

        var card = vm.SelectLibraryCard("20261028100000|me#1|GT_RANKED");

        Assert.True(vm.Library.IsRecent);
        Assert.NotNull(card);
        Assert.Same(card, vm.Library.SelectedCard);
    }

    [Fact]
    public async Task Cards_of_files_put_in_imported_by_hand_show_only_what_the_filter_keeps()
    {
        Directory.CreateDirectory(_files.Imported.Directory);
        // The app's own Constructed file (ranks in the header, a rating change in the summary) and a broken one.
        ReplayImportTests.Write(Path.Combine(_files.Imported.Directory, "20261028184107-handmade0001.hpr"), ReplayImportTests.Constructed());
        ReplayImportTests.Write(Path.Combine(_files.Imported.Directory, "20261028190000-handmade0002.hpr"),
            "HPR4\n{\"kind\":\"constructed\",\"localRank\":\"Legend 7\"}\nE 1 L PLAY 1 http://evil MINION\n");
        var vm = await Open();

        vm.Library.SetTab.Execute("Imported");
        await vm.LibraryIdleAsync();

        Assert.Equal(2, vm.Library.Cards.Count);
        var game = vm.Library.Cards.Single(c => c.FileName == "20261028184107-handmade0001.hpr");
        Assert.Equal(string.Empty, game.Rating);
        Assert.DoesNotContain("Legend", game.Caption, StringComparison.Ordinal);
        var broken = vm.Library.Cards.Single(c => c.FileName == "20261028190000-handmade0002.hpr");
        Assert.Equal(Loc.T("Library.Damaged"), broken.Title);
        Assert.False(broken.HasReplay);
        Assert.True(broken.CanDelete);
        Assert.True(await vm.OpenLibraryCard(broken));
        Assert.Equal(Loc.T("Match.Missing.Unreadable"), vm.MatchPage.Missing);
    }
}
