using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Replay;
using Hearthpulse.Core.Share;
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Main;
using Hearthpulse.UI.Main.Match;
using Hearthpulse.UI.Main.Share;

namespace Hearthpulse.Tests;

/// <summary>
/// The match header's toolbar (owner, 2026-12-17: «эти кнопки должны быть лучше и чтобы они работали»): Screenshot, Deck,
/// Favourite, Share, Board and Open, each wired to what it does and saying in its tooltip why it cannot when it is disabled.
/// The views only draw the picture and touch the clipboard; everything else is here, shared by both apps.
/// </summary>
public sealed class MatchHeaderToolsTests : IDisposable
{
    private const string Code = "AAECAQcAAAAA";

    private readonly string _folder = TestDataFolder.Scratch("hp-match-tools");
    private readonly ReplayStore _store;

    public MatchHeaderToolsTests() => _store = new ReplayStore(Path.Combine(_folder, "replays"));

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        TestDataFolder.TryDelete(_folder);
    }

    private MainViewModel Main()
    {
        Directory.CreateDirectory(_folder);
        var files = new ReplayLibrary(_store, Path.Combine(_folder, "saved"), Path.Combine(_folder, "imported"));
        return new MainViewModel(TestHistory.At(Path.Combine(_folder, $"{Guid.NewGuid():N}.db")), new AppSettings(), TestDataFolder.App) { LibraryFiles = files, Background = BackgroundWork.Inline };
    }

    /// <summary>The Constructed game of <see cref="MatchTimelineTests.Events"/>, its replay saved; <paramref name="deckCode"/> as recorded.</summary>
    private (MatchViewModel Model, string Name) Opened(MainViewModel main, string? deckCode = Code)
    {
        var game = MatchTimelineTests.Game(null) with { DeckCode = deckCode };
        var name = _store.Save(game.Key, ReplayFile.Write(new ReplayHeader(), MatchTimelineTests.Events));
        Assert.NotNull(name);
        var model = new MatchViewModel(main);
        model.Show(MatchPage.Load(game with { Replay = name }, _store, CardDb.Empty, null));
        return (model, name);
    }

    [Fact]
    public void Screenshot_saves_the_step_or_the_tab_in_its_folder_under_a_new_name_and_says_where()
    {
        var (model, _) = Opened(Main());
        var shots = Path.Combine(_folder, "Pictures", "Hearthpulse");
        model.ScreenshotFolder = shots;

        // Replay: the step's table.
        Assert.True(model.CanScreenshot);
        Assert.Equal(string.Empty, model.ScreenshotTab);
        Assert.Equal(Loc.T("Match.Tool.ScreenshotStepTip"), model.ScreenshotTip);
        model.SaveScreenshot([1, 2, 3]);
        var first = Path.Combine(shots, "Hearthpulse Step 1.png");
        Assert.Equal([1, 2, 3], File.ReadAllBytes(first));
        Assert.Equal(Loc.F("Match.Export.Saved", first), model.HeaderStatus);
        Assert.Equal("Win", model.HeaderStatusKey);
        Assert.True(model.HasHeaderStatusFolder);

        // Again: a new file, the first one kept.
        model.SaveScreenshot([4]);
        Assert.Equal([4], File.ReadAllBytes(Path.Combine(shots, "Hearthpulse Step 1 (2).png")));
        Assert.Equal([1, 2, 3], File.ReadAllBytes(first));

        // Another tab: the tab itself, named after it.
        model.ShowDecks = true;
        Assert.True(model.CanScreenshot);
        Assert.Equal("Decks", model.ScreenshotTab);
        Assert.Equal(Loc.T("Match.Tool.ScreenshotTabTip"), model.ScreenshotTip);
        Assert.Equal("Hearthpulse Decks.png", model.ScreenshotFileName);
        model.SaveScreenshot([5]);
        Assert.True(File.Exists(Path.Combine(shots, "Hearthpulse Decks.png")));
        model.ShowAnalysis = true;
        Assert.Equal("Analysis", model.ScreenshotTab);

        // A folder that cannot be made (a file holds its name): said, in the header.
        var blocked = Path.Combine(_folder, "blocked");
        File.WriteAllText(blocked, string.Empty);
        model.ScreenshotFolder = blocked;
        model.SaveScreenshot([6]);
        Assert.Equal(Loc.F("Match.Tool.ScreenshotFailed", blocked), model.HeaderStatus);
        Assert.Equal("Loss", model.HeaderStatusKey);
        Assert.False(model.HasHeaderStatusFolder);
    }

    [Fact]
    public void A_screenshot_name_keeps_no_character_a_file_name_cannot_hold_and_never_overwrites()
    {
        Assert.Equal("a-b-c.png", MatchViewModel.SafeFileName("a/b:c"));
        Assert.Equal("Hearthpulse.png", MatchViewModel.SafeFileName("  "));

        Directory.CreateDirectory(_folder);
        Assert.Equal(Path.Combine(_folder, "x.png"), MatchViewModel.FreePath(_folder, "x.png"));
        File.WriteAllText(Path.Combine(_folder, "x.png"), string.Empty);
        File.WriteAllText(Path.Combine(_folder, "x (2).png"), string.Empty);
        Assert.Equal(Path.Combine(_folder, "x (3).png"), MatchViewModel.FreePath(_folder, "x.png"));
    }

    [Fact]
    public void Screenshot_waits_for_the_game_to_load()
    {
        var model = new MatchViewModel(Main());
        Assert.False(model.CanScreenshot);
        Assert.Equal(Loc.T("Match.Tool.ScreenshotNone"), model.ScreenshotTip);
    }

    [Fact]
    public void Deck_asks_the_view_for_the_clipboard_and_reports_in_the_header()
    {
        var (model, _) = Opened(Main());
        Assert.True(model.CanCopyDeck);
        Assert.Equal(Code, model.DeckCode);
        Assert.Equal(Loc.T("Match.Tool.DeckTip"), model.CopyDeckTip);

        // No view listening: never a silent nothing.
        model.CopyDeckCode.Execute(null);
        Assert.Equal(Loc.T("Main.Meta.ClipboardBusy"), model.HeaderStatus);
        Assert.Equal("Loss", model.HeaderStatusKey);

        var copied = new List<string>();
        model.CopyTextRequested += text =>
        {
            copied.Add(text);
            model.DeckCodeCopied(copied: true);
        };
        model.CopyDeckCode.Execute(null);
        Assert.Equal([Code], copied);
        Assert.Equal(Loc.T("Match.Tool.DeckCopied"), model.HeaderStatus);
        Assert.Equal("Win", model.HeaderStatusKey);
        Assert.False(model.HasHeaderStatusFolder);
    }

    [Fact]
    public void Deck_is_disabled_and_says_why_without_a_code()
    {
        var (model, _) = Opened(Main(), deckCode: null);
        Assert.False(model.CanCopyDeck);
        Assert.Equal(Loc.T("Match.Tool.DeckNone"), model.CopyDeckTip);
        var copied = 0;
        model.CopyTextRequested += _ => copied++;
        model.CopyDeckCode.Execute(null);
        Assert.Equal(0, copied);
        Assert.Empty(model.HeaderStatus);

        var battlegrounds = new MatchViewModel(Main());
        var game = MatchTimelineTests.Game(null) with { Key = "bg-tools", Mode = "Battlegrounds", GameType = "GT_BATTLEGROUNDS", DeckCode = Code };
        battlegrounds.Show(MatchPage.Load(game, _store, CardDb.Empty, null));
        Assert.False(battlegrounds.CanCopyDeck);
        Assert.Equal(Loc.T("Match.Tool.DeckBattlegrounds"), battlegrounds.CopyDeckTip);
    }

    [Fact]
    public void Board_opens_the_final_board_picture_of_a_battlegrounds_game_and_says_why_it_cannot_otherwise()
    {
        var main = Main();
        var (constructed, _) = Opened(main);
        Assert.False(constructed.CanShareBoard);
        Assert.Equal(Loc.T("Match.Tool.BoardConstructed"), constructed.ShareBoardTip);
        Assert.Null(constructed.BoardShare());

        // A Battlegrounds game without its board: a game opened from its replay file alone has none.
        var unrecorded = new MatchViewModel(main);
        unrecorded.Show(MatchPage.Load(MatchTimelineTests.Game(null) with { Key = "bg-board", Mode = "Battlegrounds", GameType = "GT_BATTLEGROUNDS" }, _store, CardDb.Empty, null));
        Assert.False(unrecorded.CanShareBoard);
        Assert.Equal(Loc.T("Match.Tool.BoardNone"), unrecorded.ShareBoardTip);
        Assert.Null(unrecorded.BoardShare());

        var game = BoardShareScene.Game(duos: true, minions: 2);
        var saved = new MatchViewModel(main);
        var raised = new List<string?>();
        saved.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        saved.Show(MatchPage.Load(game, _store, CardDb.Empty, null));
        Assert.Contains(nameof(MatchViewModel.CanShareBoard), raised);
        Assert.True(saved.CanShareBoard);
        Assert.Equal(Loc.T("Match.Tool.BoardTip"), saved.ShareBoardTip);

        // The picture: the player's board, no BattleTag to show, named after the day.
        var share = saved.BoardShare();
        Assert.NotNull(share);
        Assert.Equal(ShareKind.Board, share.Kind);
        Assert.Equal(2, share.Board!.Minions.Count);
        Assert.False(share.CanSign);
        Assert.Equal(string.Empty, share.BattleTag);
        Assert.Equal(Loc.T("Growth.Board.Title"), share.Title);
        Assert.Equal(Loc.F("Growth.Board.FileName", game.StartedAt), share.FileName);
    }

    [Fact]
    public void Favourite_toggles_the_star_keeps_it_and_shows_it_filled()
    {
        var main = Main();
        var (model, name) = Opened(main);

        // No file: disabled, and why.
        Assert.False(model.CanStarHeader);
        Assert.False(model.CanShareHeader);
        Assert.False(model.CanOpenHeader);
        Assert.Equal(Loc.T("Match.Tool.NoFile"), model.HeaderStarTip);
        Assert.Equal(Loc.T("Match.Tool.NoFile"), model.ShareHeaderTip);
        Assert.Equal(Loc.T("Match.Tool.NoFile"), model.HeaderOpenTip);

        var raised = new List<string?>();
        model.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        var card = new LibraryCard(ReplayShelf.Recent, name, MatchTimelineTests.Game(name).Key, battlegrounds: false) { HasReplay = true };
        model.SetReplay(name, card, null);
        Assert.True(model.CanStarHeader);
        Assert.Contains(nameof(MatchViewModel.CanStarHeader), raised);
        Assert.Equal(card.StarTip, model.HeaderStarTip);
        Assert.False(model.HeaderStarred);
        Assert.Equal("\U000F04D2", model.HeaderStarGlyph);
        Assert.Equal(Loc.T("Match.Tool.Star"), model.HeaderStarLabel);

        raised.Clear();
        model.ToggleHeaderStar.Execute(null);
        Assert.True(model.HeaderStarred);
        Assert.Equal("\U000F04CE", model.HeaderStarGlyph);
        Assert.Equal(Loc.T("Match.Tool.Starred"), model.HeaderStarLabel);
        Assert.Contains(nameof(MatchViewModel.HeaderStarGlyph), raised);
        Assert.Contains(nameof(MatchViewModel.HeaderStarLabel), raised);
        // Kept: a copy in Saved, which outlives the Recent file.
        Assert.True(main.LibraryFiles.Saved.Contains(name));

        model.ToggleHeaderStar.Execute(null);
        Assert.False(model.HeaderStarred);
        Assert.Equal("\U000F04D2", model.HeaderStarGlyph);
        Assert.False(main.LibraryFiles.Saved.Contains(name));
    }

    [Fact]
    public async Task An_unknown_local_hero_never_borrows_the_last_games_banner()
    {
        var main = Main();
        main.PageShown("History");
        var game = MatchTimelineTests.Game(null) with
        {
            HeroCardId = "", PlayerClass = "", DeckCode = null, OpponentHeroCardId = "HERO_03cd",
        };
        main.History.Add(game);
        Assert.True(await main.OpenMatchPageAsync(game.Key));
        Assert.Equal("HERO_03cd", main.PageHero);
        Assert.Empty(main.MatchPage.Header!.Local.HeroCardId);
    }

    [Fact]
    public async Task Recent_rows_on_home_and_the_deck_page_open_the_match_even_without_a_recording()
    {
        var main = Main();
        var game = MatchTimelineTests.Game(null);
        main.History.Add(game);
        await main.RefreshAsync();
        main.OpenMatch.Execute(Assert.Single(main.Recent));
        Assert.True(main.MatchOpen);
        Assert.NotEmpty(main.MatchPage.Missing);
        Assert.Equal(main.MatchPage.Missing, main.MatchPage.TabTip);
        main.MatchPage.Back.Execute(null);
        Assert.False(main.MatchOpen);
        main.DeckPage.OpenMatch.Execute(game.Key);
        Assert.True(main.MatchOpen);
        Assert.NotEmpty(main.MatchPage.Missing);
        Assert.False(main.MatchPage.CanShareHeader);
    }

    [Fact]
    public async Task Opening_a_match_before_the_library_finishes_reading_headers_enables_the_file_actions()
    {
        var main = Main();
        var (_, name) = Opened(main);
        var game = MatchTimelineTests.Game(name);
        main.History.Add(game);
        var card = new LibraryCard(ReplayShelf.Recent, name, game.Key, battlegrounds: false) { HasReplay = false };
        main.Library.SetCards([card]);
        Assert.True(await main.OpenMatchPageAsync(game.Key));
        Assert.True(main.MatchPage.ShowReplay);
        Assert.True(main.MatchPage.CanShareHeader);
        Assert.True(main.MatchPage.CanOpenHeader);
        _store.Delete(name);
        Assert.True(await main.OpenMatchPageAsync(game.Key));
        Assert.False(main.MatchPage.CanShareHeader);
        Assert.False(main.MatchPage.CanOpenHeader);
        Assert.False(main.MatchPage.ShowReplay);
        Assert.NotEmpty(main.MatchPage.Missing);
    }

    [Fact]
    public async Task Share_reaches_the_window_s_clipboard_from_the_match_page()
    {
        var main = Main();
        var (model, name) = Opened(main);
        var card = new LibraryCard(ReplayShelf.Recent, name, MatchTimelineTests.Game(name).Key, battlegrounds: false) { HasReplay = true };
        model.SetReplay(name, card, null);
        string? shared = null;
        main.Library.ShareFileRequested += path =>
        {
            shared = path;
            main.Library.ShareDone(copied: true);
        };

        Assert.True(model.CanShareHeader);
        Assert.Equal(Loc.T("Library.Share"), model.ShareHeaderTip);
        model.ShareHeader.Execute(null);
        await main.LibraryIdleAsync();

        Assert.NotNull(shared);
        Assert.Equal(Loc.T("Library.Shared"), model.HeaderStatus);
        Assert.True(File.Exists(shared));
        Assert.StartsWith("hearthpulse-replay-", Path.GetFileName(shared), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Open_needs_an_account_and_says_so_and_is_disabled_for_someone_else_s_game()
    {
        var main = Main();
        var (model, name) = Opened(main);
        var card = new LibraryCard(ReplayShelf.Recent, name, MatchTimelineTests.Game(name).Key, battlegrounds: false) { HasReplay = true };
        model.SetReplay(name, card, null);

        Assert.True(model.CanOpenHeader);
        Assert.Equal(Loc.T("Match.Tool.Open"), model.HeaderOpenLabel);
        Assert.Equal(model.HeaderBrowserTip, model.HeaderOpenTip);
        Assert.Contains("hearthpulse.net", model.HeaderOpenTip, StringComparison.Ordinal);

        // Signed out: not uploaded, and the line says what it takes.
        model.ViewHeaderInBrowser.Execute(null);
        await main.LibraryIdleAsync();
        Assert.Equal(Loc.T("Library.Site.SignIn"), main.Library.Status);
        Assert.Equal(Loc.T("Library.Site.SignIn"), model.HeaderStatus);
        Assert.False(card.OnSite);

        var imported = new LibraryCard(ReplayShelf.Imported, "game.hpr", null, battlegrounds: false) { HasReplay = true };
        model.SetReplay("game.hpr", imported, null);
        Assert.False(model.CanOpenHeader);
        Assert.Equal(Loc.T("Match.Tool.OpenImported"), model.HeaderOpenTip);
        Assert.True(model.CanStarHeader);
    }

    [Theory]
    [InlineData("src/Hearthpulse.App/Main/MainWindow.Clipboard.cs", "src/Hearthpulse.App/Main/Match/ReplayLibraryView.xaml.cs", "src/Hearthpulse.App/Main/Match/MatchView.Export.cs")]
    [InlineData("src/Hearthpulse.UI/Main/MainView.Clipboard.cs", "src/Hearthpulse.UI/Main/Match/ReplayLibraryView.axaml.cs", "src/Hearthpulse.UI/Main/Match/MatchView.Export.cs")]
    public void The_clipboard_is_wired_for_the_window_not_only_the_history_page(string window, string library, string match)
    {
        // Share from the match header did nothing until History had been opened once: its library view held the handler.
        var shell = File.ReadAllText(Path.Combine(RepoFiles.Root, window));
        Assert.Contains("ShareFileRequested += OnShareFile", shell, StringComparison.Ordinal);
        Assert.Contains("CopyLinkRequested += OnCopyLink", shell, StringComparison.Ordinal);
        Assert.DoesNotContain("ShareFileRequested +=", File.ReadAllText(Path.Combine(RepoFiles.Root, library)), StringComparison.Ordinal);

        // The header's Screenshot saves without a dialog; its Deck copies the code.
        var export = File.ReadAllText(Path.Combine(RepoFiles.Root, match));
        Assert.Contains("CopyTextRequested += OnCopyText", export, StringComparison.Ordinal);
        Assert.Contains("DeckCodeCopied(copied: true)", export, StringComparison.Ordinal);
        Assert.Contains("model.SaveScreenshot(png)", export, StringComparison.Ordinal);
        Assert.DoesNotContain("SaveFilePicker", export, StringComparison.Ordinal);
        Assert.DoesNotContain("SaveFileDialog", export, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("src/Hearthpulse.App/Main/Match/MatchView.xaml")]
    [InlineData("src/Hearthpulse.UI/Main/Match/MatchView.axaml")]
    public void Every_tab_has_a_panel_for_the_screenshot(string file)
    {
        var text = File.ReadAllText(Path.Combine(RepoFiles.Root, file));
        foreach (var tab in new[] { "Decks", "Analysis", "Rounds", "Lobby" })
        {
            Assert.Matches($"Name=\"Shot{tab}\"", text);
        }
    }
}
