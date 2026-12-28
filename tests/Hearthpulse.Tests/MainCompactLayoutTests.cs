using System.ComponentModel;
using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Memory;
using Hearthpulse.UI.Controls;
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Main;

namespace Hearthpulse.Tests;

/// <summary>
/// The Avalonia main pages laid out headless at the compact window's narrowest (420), in compact (860), at the
/// narrowest wide window (900), at the WPF minimum (1040) and at the usual width (1280), in Russian and English: what a
/// player reads there is not cut and does not run into its neighbour (bug-hunt #3, #4, #6, #7, #23-#25, #29, #30 and
/// pixel-hunt #12, #13 of TASK-2026-11-25-polish; AC1 of TASK-2026-11-26-release-cleanup and its QA round). What adapts
/// goes by its own width (i:Tight), not the window's, and gives it back when it widens: two cards side by side stack below
/// 760; a group row narrower than 400 drops its record and bar and wraps its name and games line, a wider one keeps its
/// bar. The KPI captions wrap. Home: <c>MainCompactLayoutTests.Home.cs</c>, Battlegrounds: <c>.Battlegrounds.cs</c>,
/// Standard: <c>.Constructed.cs</c>.
/// </summary>
[Collection(nameof(GlobalLanguage))]
public sealed partial class MainCompactLayoutTests
{
    /// <summary>Headless glyphs are as wide as the font size; the app's fonts average about half of that (BgOwnLayoutTests).</summary>
    private const double GlyphScale = 0.6;

    /// <summary>The width under which a group row and its head are tight (StatsResources.axaml, i:Tight).</summary>
    private const double TightBelow = 400;

    /// <summary>The width under which a pair of tables stands one over the other.</summary>
    private const double PairBelow = 760;

    public MainCompactLayoutTests() => LocBindingTests.Headless.Run(() => Loc.Instance.SetLanguage(Loc.English));

    public static TheoryData<double, string> Widths => new()
    {
        { 420, "ru" },
        { 420, "en" },
        { 860, "ru" },
        { 900, "ru" },
        { 1040, "ru" },
        { 1040, "en" },
        { 1280, "ru" },
    };

    [Theory]
    [MemberData(nameof(Widths))]
    public void Arena_and_brawl_classes_keep_their_names_whole(double width, string language) => OnPage(width, language, "Arena", (view, model, _) =>
    {
        Open(view, "ArenaMore");
        Assert.NotEmpty(model.ArenaClasses);
        Assert.NotEmpty(model.ArenaOpponents);
        PairsStackWhenNarrow(view);
        GroupRowsKeepTheirText(view, model.ArenaClasses.Count + model.ArenaOpponents.Count);

        // The Brawl numbers are built off the UI thread (no BackgroundWork seam): their change is the signal.
        view.ShowPage("Brawl");
        Until(model, () => model.BrawlMine.Count > 0, "the Brawl rows");
        Settle(view);
        var cells = Named<ItemsControl>(view, "BrawlMineCells");
        var texts = cells.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).ToList();
        Assert.Equal(model.BrawlMine.Count * 4, texts.Count); // the class, its games, the record, the win rate
        Assert.All(texts, Whole);
    });

    /// <summary>
    /// A heading as wide as its icon and title, or a little wider, shows the title whole; narrower, it is cut and carries
    /// the whole title as its tip. No rule follows the title any more (TASK-2026-12-05-main-window-banner).
    /// </summary>
    [Fact]
    public void A_heading_is_whole_down_to_its_title_and_cut_with_a_tip_below() => LocBindingTests.Headless.Run(() =>
    {
        var theme = PageRowsPanelAvaloniaTests.Theme();
        try
        {
            const string Text = "Ваши игры в этой Потасовке";
            var title = new FormattedText(Text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold), 14, Brushes.Black).Width; // Graphite: semibold UI font, Size + 1 for a large heading
            foreach (var (width, cut) in new[] { (title + 40, false), (title + 6, false), (title - 6, true) })
            {
                var heading = new Ornament { Text = Text, Size = 13 };
                var window = new Window { Width = width, Height = 120, Content = heading };
                window.Resources["UiFont"] = FontFamily.Default;
                window.Show();
                PageRowsPanelAvaloniaTests.Settle(window);
                Assert.Equal(width, heading.Bounds.Width, 1);
                Assert.Equal(cut ? Text : null, ToolTip.GetTip(heading));
                window.Close();
            }
        }
        finally
        {
            Application.Current!.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
        }
    });

    /// <summary>
    /// The pairs of cards shown on the page (Grid.statsPair): side by side from <see cref="PairBelow"/> wide, else (and
    /// in compact) the second under the first, each as wide as the pair.
    /// </summary>
    private static void PairsStackWhenNarrow(MainView view)
    {
        var pairs = view.GetVisualDescendants().OfType<Grid>().Where(g => g.IsEffectivelyVisible && g.Classes.Contains("statsPair")).ToList();
        Assert.NotEmpty(pairs);
        foreach (var pair in pairs)
        {
            var stacked = Tight(pair, PairBelow) || view.Classes.Contains("compact");
            var left = pair.Children.Single(c => c.Classes.Contains("statsLeft"));
            var right = pair.Children.Single(c => c.Classes.Contains("statsRight"));
            Assert.Equal(stacked, right.Bounds.Top >= left.Bounds.Bottom - 0.5);
            Assert.Equal(stacked, Math.Abs(right.Bounds.Width - pair.Bounds.Width) < 1);
        }
    }

    /// <summary>The element has its <c>tight</c> class exactly when narrower than <paramref name="below"/>.</summary>
    private static bool Tight(Control element, double below)
    {
        var tight = element.Bounds.Width < below;
        Assert.Equal(tight, element.Classes.Contains("tight"));
        return tight;
    }

    /// <summary>
    /// The group rows (and their heads) shown on the page: tight exactly when narrower than
    /// <see cref="TightBelow"/>; tight, the record and the bar are gone and the name and its line wrap, whole; else
    /// they stay one line, cut with the whole text in the tip. Every name and line keeps its tip.
    /// </summary>
    private static void GroupRowsKeepTheirText(MainView view, int expected)
    {
        Assert.True(expected > 0, "no group rows to check");
        var rows = view.GetVisualDescendants().OfType<Border>().Where(b => b.IsEffectivelyVisible && b.Classes.Contains("groupRow")).ToList();
        Assert.Equal(expected, rows.Count);
        var heads = view.GetVisualDescendants().OfType<Border>().Where(b => b.IsEffectivelyVisible && b.Classes.Contains("groupHead")).ToList();
        Assert.NotEmpty(heads);
        foreach (var row in rows.Concat(heads))
        {
            if (Tight(row, TightBelow))
            {
                Assert.DoesNotContain(row.GetVisualDescendants().OfType<Control>(), c => c.Classes.Contains("wide") && c.IsEffectivelyVisible);
            }
        }

        foreach (var row in rows)
        {
            var texts = row.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("groupText")).ToList();
            Assert.Equal(2, texts.Count);
            foreach (var text in texts)
            {
                Assert.Equal(text.Text, ToolTip.GetTip(text));
                if (row.Classes.Contains("tight"))
                {
                    Assert.Equal((TextWrapping.Wrap, TextTrimming.None), (text.TextWrapping, text.TextTrimming));
                    Whole(text);
                }
                else
                {
                    Assert.Equal((TextWrapping.NoWrap, TextTrimming.CharacterEllipsis), (text.TextWrapping, text.TextTrimming));
                }
            }

            // The bar goes with a tight row only: a row of 400 and more keeps it, in compact too (QA Q1).
            var bar = row.GetVisualDescendants().OfType<Panel>().Single(c => c.Classes.Contains("groupBar"));
            Assert.Equal(!row.Classes.Contains("tight"), bar.IsEffectivelyVisible);

            // The win rate stays inside the row.
            var win = row.GetVisualDescendants().OfType<Control>().Single(c => c.Classes.Contains("groupWin"));
            Assert.True(Right(win, row) <= row.Bounds.Width - row.Padding.Right + 0.5, $"win rate ends at {Right(win, row)} in {row.Bounds.Width}");
        }
    }

    /// <summary>
    /// One window narrowed and widened again (1280, 900, 420, 900, 1280): at each width every part that goes by its own
    /// width has its <c>tight</c> class exactly when it is narrower than its threshold, so the class goes again as the
    /// window widens, and Home takes its narrow and small sizes by the same rule (QA P0 Q2).
    /// </summary>
    [Fact]
    public void Parts_take_tight_and_give_it_back_as_one_window_narrows_and_widens() => LocBindingTests.Headless.Run(() =>
    {
        var (window, view, model, theme) = Open(1280, "ru");
        try
        {
            view.ShowPage("Standard");
            Settle(view);
            Open(view, "CtMore");
            foreach (var width in new double[] { 1280, 900, 420, 900, 1280 })
            {
                window.Width = width;
                view.ShowPage("Overview");
                Settle(view);
                HomeSizesFollowThePage(view);

                view.ShowPage("Standard");
                Settle(view);
                PairsStackWhenNarrow(view);
                GroupRowsKeepTheirText(view, model.CtClasses.Count + model.CtOpponents.Count + model.CtArchetypes.Count + model.CtLengths.Count);
            }

            // Back at full width nothing shown is tight any more, on either page.
            Assert.DoesNotContain(view.GetVisualDescendants().OfType<Control>(), c => c.IsEffectivelyVisible && c.Classes.Contains("tight"));
            view.ShowPage("Overview");
            Settle(view);
            Assert.DoesNotContain(view.GetVisualDescendants().OfType<Control>(), c => c.IsEffectivelyVisible && c.Classes.Contains("tight"));
        }
        finally
        {
            Close(window, theme);
        }
    });

    /// <summary>
    /// Lays out <paramref name="page"/> of a main view of the test history at <paramref name="width"/> in
    /// <paramref name="language"/>, then runs <paramref name="check"/> (view, model, compact).
    /// </summary>
    private static void OnPage(double width, string language, string page, Action<MainView, MainViewModel, bool> check, bool rated = true) => LocBindingTests.Headless.Run(() =>
    {
        var (window, view, model, theme) = Open(width, language, rated);
        try
        {
            view.ShowPage(page);
            Settle(view);
            var compact = width < 900;
            Assert.Equal(compact, view.Classes.Contains("compact"));
            check(view, model, compact);
        }
        finally
        {
            Close(window, theme);
        }
    });

    [Fact]
    public void Switching_during_the_first_read_keeps_decks_and_skips_superseded_SQL() => LocBindingTests.Headless.Run(() =>
    {
        var held = new HeldWork(typeof(IReadOnlyList<GameRecord>).Name);
        var cards = Cards();
        var history = History(cards);
        var model = new MainViewModel(history, new AppSettings(), TestDataFolder.App)
        {
            Background = held,
            DeferStatsUntilShown = true,
        };
        model.SetCards(cards);
        Assert.Equal(1, held.Count);

        model.PageShown("Battlegrounds");
        model.PageShown("Standard");
        Assert.Equal(3, held.Count);
        held.Release(2);
        Assert.NotEmpty(model.CtClasses);
        Assert.Empty(model.BgRatingChart);
        held.Release(0);
        Assert.Single(model.Decks);
        var reads = 0;
        history.ReadingGames = query =>
        {
            if (query == nameof(HistoryStore.ForStats))
            {
                reads++;
            }
        };
        held.Release(1);
        Assert.Equal(0, reads);
        Assert.Empty(model.BgRatingChart);
        model.PageShown("Battlegrounds");
        held.Release(3);
        Assert.Equal(1, reads);
        Assert.NotEmpty(model.BgRatingChart);
    });

    [Fact]
    public void Live_dashboard_builds_each_mode_when_opened_and_keeps_the_home_decks() => LocBindingTests.Headless.Run(() =>
    {
        var cards = Cards();
        var model = new MainViewModel(History(cards), new AppSettings(), TestDataFolder.App)
        {
            Background = BackgroundWork.Inline,
            DeferStatsUntilShown = true,
        };
        model.SetCards(cards);
        Assert.True(model.RefreshAsync().IsCompletedSuccessfully);
        Assert.Single(model.HomeDecks);
        Assert.Empty(model.ArenaClasses);
        Assert.Empty(model.CtClasses);
        Assert.Empty(model.BrawlMine);

        model.PageShown("Arena");
        Assert.NotEmpty(model.ArenaClasses);
        Assert.Empty(model.CtClasses);
        Assert.Empty(model.BrawlMine);
        model.PageShown("Brawl");
        Assert.NotEmpty(model.BrawlMine);
        model.PageShown("Wild");
        Assert.Empty(model.Decks);
        model.PageShown("Standard");
        Assert.NotEmpty(model.CtClasses);
        Assert.Single(model.Decks);
        Assert.Empty(model.BgRatingChart);
        model.PageShown("Battlegrounds");
        Assert.NotEmpty(model.BgRatingChart);
    });

    /// <summary>
    /// A main view of the test history in a window <paramref name="width"/> wide, in <paramref name="language"/>. The
    /// history and My stats are read on the caller (<see cref="BackgroundWork.Inline"/>); the deck list is built off the
    /// UI thread (no seam), and its change is the signal it is in.
    /// </summary>
    private static (Window Window, MainView View, MainViewModel Model, Avalonia.Styling.Styles Theme) Open(double width, string language, bool rated = true)
    {
        var theme = PageRowsPanelAvaloniaTests.Theme();
        Loc.Instance.SetLanguage(language == "ru" ? Loc.Russian : Loc.English);
        var cards = Cards();
        var model = new MainViewModel(History(cards, rated), new AppSettings(), TestDataFolder.App) { Background = BackgroundWork.Inline, GameMemorySupported = true };
        model.SetCards(cards);
        var view = new MainView { DataContext = model };
        var window = new Window { Width = width, Height = 1600 };
        window.Resources["UiFont"] = FontFamily.Default;
        window.Resources["DisplayFont"] = FontFamily.Default;
        window.Content = view;
        window.Show();
        var refresh = model.RefreshAsync();
        Assert.True(refresh.IsCompletedSuccessfully, "the refresh ran on the caller");
        Until(model, () => model.HomeDecks.Count > 0 && model.Decks.Count > 0, "the deck list");
        return (window, view, model, theme);
    }

    private static void Close(Window window, Avalonia.Styling.Styles theme)
    {
        window.Close();
        Application.Current!.Styles.Remove(theme);
        Dispatcher.UIThread.RunJobs();
        Loc.Instance.SetLanguage(Loc.English);
    }

    /// <summary>
    /// Runs the UI thread until <paramref name="done"/> holds, checked on every property change of the view model (work
    /// it does off the UI thread reports back through them); the timer only bounds a hang.
    /// </summary>
    private static void Until(MainViewModel model, Func<bool> done, string what)
    {
        if (!done())
        {
            using var stop = new CancellationTokenSource();
            void Changed(object? sender, PropertyChangedEventArgs e)
            {
                if (done())
                {
                    stop.Cancel();
                }
            }

            model.PropertyChanged += Changed;
            try
            {
                using var backstop = DispatcherTimer.RunOnce(stop.Cancel, TimeSpan.FromSeconds(10));
                Dispatcher.UIThread.MainLoop(stop.Token);
            }
            finally
            {
                model.PropertyChanged -= Changed;
            }
        }

        Assert.True(done(), what + " did not come");
    }

    private static void Settle(MainView view) => PageRowsPanelAvaloniaTests.Settle((Window)TopLevel.GetTopLevel(view)!);

    /// <summary>Opens a "More" part (a ToggleButton.more) of the shown page.</summary>
    private static void Open(MainView view, string toggle)
    {
        view.GetVisualDescendants().OfType<ToggleButton>().First(t => t.Name == toggle && t.IsEffectivelyVisible).IsChecked = true;
        Settle(view);
    }

    /// <summary>The text laid out whole: no ellipsis, and each line (at the app's glyph widths) within the block.</summary>
    private static void Whole(TextBlock block)
    {
        var layout = block.TextLayout;
        Assert.All(layout.TextLines, line => Assert.False(line.HasCollapsed, $"\"{block.Text}\" is cut"));
        Assert.All(layout.TextLines, line => Assert.True(line.Width * GlyphScale <= block.Bounds.Width + 0.5, $"\"{block.Text}\": a line of {line.Width * GlyphScale} in {block.Bounds.Width}"));
    }

    /// <summary>The width a one-line text needs at the app's glyph widths.</summary>
    private static double Needs(TextBlock block) => string.IsNullOrEmpty(block.Text) ? 0 : new FormattedText(block.Text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
        new Typeface(block.FontFamily, block.FontStyle, block.FontWeight), block.FontSize, Brushes.Black).Width * GlyphScale;

    private static List<T> Shown<T>(Visual root, string cls) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Where(c => c.Classes.Contains(cls) && c.IsEffectivelyVisible).ToList();

    private static T Named<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static T Child<T>(Panel parent, string cls) where T : Control => parent.Children.OfType<T>().Single(c => c.Classes.Contains(cls));

    private static string Name(Control control) => string.Join('.', control.Classes);

    private static double Right(Visual child, Visual ancestor) => child.TranslatePoint(new Point(child.Bounds.Width, 0), ancestor)!.Value.X;

    private static Rect Box(Visual child, Visual ancestor) => new(child.TranslatePoint(default, ancestor)!.Value, child.Bounds.Size);

    private static CardDb Cards()
    {
        const string json = """
            [
              {"id": "HERO_10", "dbfId": 56550, "name": "Illidan Stormrage", "type": "HERO", "cardClass": "DEMONHUNTER", "set": "HERO_SKINS"},
              {"id": "TB_BaconShop_HERO_56", "dbfId": 59201, "name": "Nozdormu on vacation at the Gilded Cove", "type": "HERO", "set": "BATTLEGROUNDS"},
              {"id": "T_LONG", "dbfId": 1001, "name": "Nightmare Lord Xavius", "cost": 4, "type": "MINION", "cardClass": "NEUTRAL", "set": "EMERALD_DREAM", "collectible": true},
              {"id": "T_FILL", "dbfId": 1002, "name": "Filler", "cost": 1, "type": "MINION", "cardClass": "NEUTRAL", "set": "CORE", "collectible": true}
            ]
            """;
        return CardDb.Parse("enUS", new MemoryStream(Encoding.UTF8.GetBytes(json)));
    }

    /// <summary>
    /// Three Ranked games with one deck under a long name, two Battlegrounds games with a rating, an Arena run and a
    /// Tavern Brawl, the classes with the longest names (Demon Hunter, Death Knight) on both sides.
    /// </summary>
    /// <param name="rated">The Battlegrounds games carry a rating; without one My stats has three tiles.</param>
    private static HistoryStore History(CardDb cards, bool rated = true)
    {
        var history = HistoryStore.InMemory();
        var code = DeckString.Encode(new Dictionary<string, int>(StringComparer.Ordinal) { ["T_LONG"] = 2, ["T_FILL"] = 2 }, "DEMONHUNTER", "FT_STANDARD", cards)!;
        var at = DateTime.Now.AddDays(-1);
        for (var i = 0; i < 3; i++)
        {
            Assert.True(history.Add(new GameRecord
            {
                Key = "main-compact-" + i, StartedAt = at.AddMinutes(i * 10), EndedAt = at.AddMinutes((i * 10) + 8), Mode = "Ranked", GameType = "GT_RANKED",
                Format = "FT_STANDARD", Result = i == 1 ? "Loss" : "Win", Turns = 9, PlayerClass = "DEMONHUNTER", OpponentClass = "DEATHKNIGHT",
                DeckName = "Охотник на демонов на К'Туне с порождениями Бездны", DeckCode = code, Rank = i == 0 ? "Platinum 5" : null,
            }));
        }

        for (var i = 0; i < 2; i++)
        {
            Assert.True(history.Add(new GameRecord
            {
                Key = "main-compact-bg-" + i, StartedAt = at.AddHours(1 + i), EndedAt = at.AddHours(1 + i).AddMinutes(20), Mode = "Battlegrounds",
                GameType = "GT_BATTLEGROUNDS", Result = "Win", Placement = 2 + i, HeroCardId = "TB_BaconShop_HERO_56",
                FinalBoard = "[" + string.Join(',', Enumerable.Repeat("""{"id":"T_LONG","atk":1204,"hp":987,"gold":false}""", 7)) + "]",
                RatingBefore = rated ? 6000 + (i * 50) : null, RatingAfter = rated ? 6050 + (i * 50) : null,
            }));
        }

        var older = at.AddDays(-3);
        for (var i = 0; i < 3; i++)
        {
            Assert.True(history.Add(new GameRecord
            {
                Key = "main-compact-arena-" + i, StartedAt = older.AddMinutes(i * 12), EndedAt = older.AddMinutes((i * 12) + 10), Mode = "Arena",
                GameType = "GT_ARENA", Format = "FT_WILD", Result = i == 2 ? "Loss" : "Win", Turns = 9, PlayerClass = "DEATHKNIGHT",
                OpponentClass = "DEMONHUNTER", DeckId = 770_001,
            }));
            Assert.True(history.Add(new GameRecord
            {
                Key = "main-compact-brawl-" + i, StartedAt = older.AddHours(2).AddMinutes(i * 12), EndedAt = older.AddHours(2).AddMinutes((i * 12) + 10),
                Mode = "Brawl", GameType = "GT_TAVERNBRAWL", Format = "FT_WILD", Result = i == 0 ? "Loss" : "Win", Turns = 7, PlayerClass = "DEATHKNIGHT",
                OpponentClass = "DEMONHUNTER", ScenarioId = 4242,
            }));
        }

        return history;
    }
}
