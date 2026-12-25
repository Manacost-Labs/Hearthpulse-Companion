using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using Hearthpulse.Core;
using Hearthpulse.Core.Api;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Stats;
using Hearthpulse.UI.Main;
using Hearthpulse.UI.Main.Stats;

namespace Hearthpulse.Tests;

/// <summary>
/// The Brawl page's week overview, hs-manacost.ru article, and copyable Brawl decks (<c>docs/brawl.md</c>):
/// week name, rules and end countdown, article metadata, embedded and community fallback deck rows with "Copy deck code",
/// preset-deck empty state, Avalonia wide/compact layout order, and links opened only on hs-manacost.ru.
/// </summary>
[Collection(nameof(GlobalLanguage))]
public sealed class BrawlArticleTests
{
    private static readonly ManacostArticle Week = new(
        "Потасовка недели: Битва зомбозверей", "Коротко о главном.", new DateTime(2026, 10, 28, 17, 0, 0, DateTimeKind.Utc),
        new Uri("https://hs-manacost.ru/potasovka-nedeli/"), null)
    {
        BrawlName = "Битва зомбозверей",
        RulesSummary = "Соберите стаю зомбозверей и победите соперника.",
        RulePoints = ["Колоду собирать не нужно", "За первую победу дают комплект карт"],
    };

    [Fact]
    public void The_card_shows_the_weeks_article_rules_end_time_and_deck_collection()
    {
        Loc.Instance.SetLanguage(Loc.English);
        var vm = new MainViewModel(HistoryStore.InMemory(), new AppSettings(), TestDataFolder.App)
        {
            BrawlClock = () => new DateTime(2026, 11, 2, 12, 0, 0, DateTimeKind.Utc),
        };
        Assert.False(vm.BrawlArticleShown);
        Assert.False(vm.BrawlDecksCardShown);

        var raised = new List<string?>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        var decks = Week with { Title = "12 колод для Потасовки", Link = new Uri("https://hs-manacost.ru/decks/") };
        vm.SetBrawlArticles(new BrawlArticles(Week, decks));

        Assert.Contains(nameof(MainViewModel.BrawlArticleShown), raised);
        Assert.True(vm.BrawlArticleShown);
        Assert.Equal(Week.Title, vm.BrawlArticleTitle);
        Assert.Equal(Loc.F("Brawl.Article.Meta", Week.Date.ToLocalTime(), ManacostArticles.Host), vm.BrawlArticleMeta);
        Assert.True(vm.BrawlArticleHasExcerpt);
        Assert.True(vm.BrawlArticleShowExcerpt);
        Assert.False(vm.BrawlArticleHasCover);
        Assert.True(vm.BrawlArticleInRussianNote);
        Assert.Equal(Loc.T("Brawl.Week.Title"), vm.BrawlWeekTitle);
        Assert.True(vm.BrawlHasEnds);
        Assert.Contains("left", vm.BrawlEndsText, StringComparison.Ordinal);

        Loc.Instance.SetLanguage(Loc.Russian);
        try
        {
            Assert.False(vm.BrawlArticleInRussianNote);
            Assert.True(vm.BrawlHasNamedTitle);
            Assert.Equal("Битва зомбозверей", vm.BrawlWeekTitle);
            Assert.Equal(Week.RulesSummary, vm.BrawlRulesSummary);
            Assert.Equal(2, vm.BrawlRuleBullets.Count);
            Assert.False(vm.BrawlArticleShowExcerpt);
            Assert.Contains("До ", vm.BrawlEndsText, StringComparison.Ordinal);
        }
        finally
        {
            Loc.Instance.SetLanguage(Loc.English);
        }

        Assert.True(vm.BrawlDecksShown);
        Assert.Equal(Loc.F("Brawl.Article.Decks", decks.Title), vm.BrawlDecksTitle);

        vm.SetBrawlArticles(BrawlArticles.Empty);
        Assert.False(vm.BrawlArticleShown);
        Assert.False(vm.BrawlDecksShown);
    }

    [Fact]
    public void Deck_rows_prefer_article_codes_fall_back_to_community_decks_and_mark_copied_code()
    {
        Loc.Instance.SetLanguage(Loc.Russian);
        try
        {
            var rogueCode = ManacostArticlesTests.SampleDeckCode(heroDbf: 930, cardDbf: 71);
            var priestCode = ManacostArticlesTests.SampleDeckCode(heroDbf: 813, cardDbf: 72);
            var warriorCode = ManacostArticlesTests.SampleDeckCode(heroDbf: 7, cardDbf: 73);

            var vm = new MainViewModel(HistoryStore.InMemory(), new AppSettings(), TestDataFolder.App);
            vm.SetBrawlDecks(
            [
                new BrawlDeckStat("Ayaya Rogue", "ROGUE", rogueCode, 0.64, 240, 30),
                new BrawlDeckStat("Control Priest", "PRIEST", priestCode, 0.61, 180, 30),
            ]);

            Assert.True(vm.BrawlDecksCardShown);
            Assert.Equal(2, vm.BrawlDeckRows.Count);
            Assert.Equal("Скопировать код", vm.BrawlDeckRows[0].ButtonText);

            vm.MarkBrawlDeckCopied(vm.BrawlDeckRows[0]);
            Assert.True(vm.BrawlDeckRows[0].Copied);
            Assert.Equal("Код скопирован", vm.BrawlDeckRows[0].ButtonText);
            Assert.False(vm.BrawlDeckRows[1].Copied);

            var withEmbedded = Week with
            {
                Decks = [new ManacostDeck("Контроль Воин", "WARRIOR", "Wild", 30, warriorCode)],
            };
            vm.SetBrawlArticles(new BrawlArticles(withEmbedded, null));
            var single = Assert.Single(vm.BrawlDeckRows);
            Assert.Equal(("Контроль Воин", warriorCode), (single.Title, single.Code));

            var presetOnly = Week with { NoDeckNeeded = true, Decks = [] };
            vm.SetBrawlDecks([]);
            vm.SetBrawlArticles(new BrawlArticles(presetOnly, null));
            Assert.True(vm.BrawlDecksEmpty);
            Assert.Equal(Loc.T("Brawl.Decks.PresetEmpty"), vm.BrawlDecksEmptyText);
        }
        finally
        {
            Loc.Instance.SetLanguage(Loc.English);
        }
    }

    [Theory]
    [InlineData(1280)]
    [InlineData(420)]
    public void The_week_stands_over_the_decks_and_the_decks_over_the_players_results(double width) => LocBindingTests.Headless.Run(() =>
    {
        Loc.Instance.SetLanguage(Loc.Russian);
        var theme = PageRowsPanelAvaloniaTests.Theme();
        var model = new MainViewModel(HistoryStore.InMemory(), new AppSettings(), TestDataFolder.App)
        {
            BrawlClock = () => new DateTime(2026, 11, 2, 12, 0, 0, DateTimeKind.Utc),
        };
        var rogueCode = ManacostArticlesTests.SampleDeckCode(heroDbf: 930, cardDbf: 81);
        var priestCode = ManacostArticlesTests.SampleDeckCode(heroDbf: 813, cardDbf: 82);
        model.SetBrawlArticles(new BrawlArticles(Week, null));
        model.SetBrawlDecks(
        [
            new BrawlDeckStat("Ayaya Rogue", "ROGUE", rogueCode, 0.64, 240, 30),
            new BrawlDeckStat("Control Priest", "PRIEST", priestCode, 0.61, 180, 30),
        ]);

        var view = new MainView { DataContext = model };
        var window = new Window { Width = width, Height = 1800 };
        window.Resources["UiFont"] = FontFamily.Default;
        window.Content = view;
        window.Show();
        try
        {
            view.ShowPage("Brawl");
            PageRowsPanelAvaloniaTests.Settle(window);

            var brawl = view.GetVisualDescendants().OfType<BrawlView>().Single();
            double Top(Control part) => part.TranslatePoint(default, view)!.Value.Y;
            Assert.Equal(Week.BrawlName, view.PageBrawl.BrawlTitle.Text);
            Assert.True(Top(view.PageBrawl.BrawlArticle) < Top(brawl.BrawlDecks));
            Assert.True(Top(brawl.BrawlDecks) < Top(brawl.BrawlMinePanel));
            Assert.True(Top(brawl.BrawlMinePanel) < Top(brawl.BrawlClassesPanel));
            // The stage's light ends where the stage does.
            Assert.Equal(Top(view.PageBrawl.Stage) + view.PageBrawl.Stage.Bounds.Height + view.PageBrawl.Stage.Margin.Bottom,
                Top(view.PageBrawl.StageLight) + view.PageBrawl.StageLight.Bounds.Height, 1);

            var copyButtons = brawl.DeckRows.GetVisualDescendants().OfType<Button>()
                .Where(b => b.Classes.Contains("copyDeckButton") && b.IsEffectivelyVisible)
                .ToList();
            Assert.Equal(2, copyButtons.Count);
            var names = copyButtons.Select(AutomationProperties.GetName).ToList();
            Assert.All(names, n => Assert.StartsWith("Скопировать код колоды: ", n, StringComparison.Ordinal));
            Assert.Equal(2, names.Distinct(StringComparer.Ordinal).Count());
        }
        finally
        {
            window.Close();
            Avalonia.Application.Current!.Styles.Remove(theme);
            Loc.Instance.SetLanguage(Loc.English);
        }
    });

    /// <summary>A row shows the cards its deck is known by; a code of cards this client does not know leaves their place empty.</summary>
    [Fact]
    public void A_deck_row_shows_the_cards_the_deck_is_known_by()
    {
        Loc.Instance.SetLanguage(Loc.English);
        var cards = CardDb.Parse("enUS", new MemoryStream("""[{"id":"A","dbfId":71,"name":"A","cost":5,"type":"MINION","rarity":"LEGENDARY","collectible":true}]"""u8.ToArray()));
        var vm = new MainViewModel(HistoryStore.InMemory(), new AppSettings(), TestDataFolder.App);
        vm.SetCards(cards);
        vm.SetBrawlDecks(
        [
            new BrawlDeckStat("Known", "ROGUE", ManacostArticlesTests.SampleDeckCode(heroDbf: 930, cardDbf: 71), 0.64, 240, 30),
            new BrawlDeckStat("Unknown", "PRIEST", ManacostArticlesTests.SampleDeckCode(heroDbf: 813, cardDbf: 72), 0.61, 180, 30),
        ]);

        Assert.Equal(["A"], vm.BrawlDeckRows.Single(r => r.Title == "Known").Cards.Select(c => c.CardId));
        Assert.False(vm.BrawlDeckRows.Single(r => r.Title == "Unknown").HasCards);
    }

    [Fact]
    public void Links_off_the_site_are_never_opened()
    {
        Assert.False(MainViewModel.OpenOnSite(null));
        Assert.False(MainViewModel.OpenOnSite(new Uri("https://evil.example/hs-manacost.ru")));
        Assert.False(MainViewModel.OpenOnSite(new Uri("http://hs-manacost.ru/")));
    }
}
