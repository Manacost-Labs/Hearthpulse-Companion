using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using Hearthpulse.Core;
using Hearthpulse.Core.Api;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Stats;
using Hearthpulse.UI.Main;
using Hearthpulse.UI.Main.Stats;

namespace Hearthpulse.Tests;

/// <summary>
/// The Brawl page's week overview, hs-manacost.ru article card, and copyable Brawl decks (<c>docs/brawl.md</c>):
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
            Assert.Equal("Скопировать код колоды", vm.BrawlDeckRows[0].ButtonText);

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
    public void Layout_places_week_overview_above_article_and_decks_above_player_results(double width) => LocBindingTests.Headless.Run(() =>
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
            var weekY = brawl.WeekCard.TranslatePoint(default, brawl)!.Value.Y;
            var decksY = brawl.ArticleDecksCard.TranslatePoint(default, brawl)!.Value.Y;
            var mineY = brawl.MineCard.TranslatePoint(default, brawl)!.Value.Y;
            Assert.True(weekY < decksY, $"WeekCard ({weekY}) should appear above ArticleDecksCard ({decksY})");
            Assert.True(decksY < mineY, $"ArticleDecksCard ({decksY}) should appear above MineCard ({mineY})");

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

    [Fact]
    public void Links_off_the_site_are_never_opened()
    {
        Assert.False(MainViewModel.OpenOnSite(null));
        Assert.False(MainViewModel.OpenOnSite(new Uri("https://evil.example/hs-manacost.ru")));
        Assert.False(MainViewModel.OpenOnSite(new Uri("http://hs-manacost.ru/")));
    }
}
